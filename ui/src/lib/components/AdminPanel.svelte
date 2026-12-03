<script lang="ts">
  import { onMount } from 'svelte';
  import Icon from './Icon.svelte';
  import Head from './Head.svelte';
  import Segmented from './Segmented.svelte';
  import CapeReviewDialog from './CapeReviewDialog.svelte';
  import { app } from '../stores/app.svelte';
  import { BridgeError, call } from '../bridge/bridge';
  import { t } from '../i18n';
  import { ago } from '../util/format';
  import { copyText } from '../util/clipboard';
  import type { AdminLogEntry, BanEntry, CapeSubmission, PlayerReport, ReleaseState, TotpSetup, TotpStatus } from '../types';

  // Rollen prüft immer der Dienst; hier wird nur ausgeblendet, was nicht geht
  const isOwner = $derived(app.social.me?.role === 'owner');
  let tab = $state('capes');
  let submissions = $state<CapeSubmission[] | null>(null);
  let reviewing = $state<CapeSubmission | null>(null);
  let reports = $state<PlayerReport[] | null>(null);
  let bans = $state<BanEntry[] | null>(null);
  let log = $state<AdminLogEntry[] | null>(null);
  let admins = $state<{ uuid: string; name: string }[] | null>(null);
  let reasons = $state<Record<string, string>>({});
  let days = $state<Record<string, string>>({});
  let busy = $state(false);

  const tabs = $derived([
    { value: 'capes', label: t('admin.capes') },
    { value: 'reports', label: t('admin.reports') },
    { value: 'bans', label: t('admin.bans') },
    ...(isOwner
      ? [{ value: 'admins', label: t('admin.admins') }, { value: 'log', label: t('admin.log') }, { value: 'releases', label: t('admin.release.tab') }]
      : [])
  ]);

  // Zwei-Faktor: ohne gültigen Code sperrt der Dienst alle Admin-Aktionen
  let totp = $state<TotpStatus | null>(null);
  let setup = $state<TotpSetup | null>(null);
  let code = $state('');
  let now = $state(Date.now());
  const unlocked = $derived(!!totp?.elevatedUntil && totp.elevatedUntil > now);
  const minutesLeft = $derived(totp?.elevatedUntil ? Math.max(1, Math.ceil((totp.elevatedUntil - now) / 60_000)) : 0);

  onMount(() => {
    loadTotp();
    const timer = setInterval(() => (now = Date.now()), 15_000);
    return () => clearInterval(timer);
  });

  async function loadTotp() {
    try {
      totp = await call<TotpStatus>('admin.totp.status');
      if (unlocked) load(tab);
    } catch (e) {
      app.error(e);
    }
  }

  const isTotpError = (e: unknown) => e instanceof BridgeError && ['service.totp_required', 'service.totp_setup_required'].includes(e.text.code);

  async function run(work: () => Promise<unknown>) {
    busy = true;
    try {
      await work();
    } catch (e) {
      // Freigabe abgelaufen: zurück zur Code-Eingabe
      if (isTotpError(e) && totp) totp = { ...totp, elevatedUntil: null };
      else app.error(e);
    } finally {
      busy = false;
    }
  }

  const startSetup = () => run(async () => (setup = await call<TotpSetup>('admin.totp.setup')));

  // Sechs Ziffernfelder über einem unsichtbaren Eingabefeld: Einfügen und Autofill funktionieren wie gewohnt
  let codeInput: HTMLInputElement | undefined = $state();
  let codeFocused = $state(false);
  const digits = $derived(code.split(''));

  function onCodeInput(e: Event) {
    const input = e.currentTarget as HTMLInputElement;
    code = input.value.replace(/\D/g, '').slice(0, 6);
    input.value = code;
    if (code.length === 6) verify();
  }

  function verify() {
    if (busy || code.length !== 6) return;
    run(async () => {
      try {
        totp = await call<TotpStatus>('admin.totp.verify', { code });
      } catch (e) {
        // Falscher Code: Felder leeren, damit man direkt neu tippen kann
        code = '';
        codeInput?.focus();
        throw e;
      }
      code = '';
      setup = null;
      load(tab);
    });
  }

  const lock = () => run(async () => (totp = await call<TotpStatus>('admin.totp.end')));

  function copySecret() {
    if (!setup) return;
    copyText(setup.secret).then(() => app.toast(t('admin.totp.copied'), 'success'), (e) => app.error(e));
  }

  const resetTotp = (uuid: string, name: string) =>
    run(async () => {
      await call('admin.totp.reset', { uuid });
      app.toast(t('admin.totp.resetDone', { name }), 'success');
    });

  // ---- Releases: Workflow auf GitHub starten, Beta übernehmen ----
  let release = $state<ReleaseState | null>(null);
  let step = $state<'patch' | 'minor' | 'major'>('patch');
  let customVersion = $state('');
  // Zweiter Klick bestätigt (Kanal bzw. "promote"), nach 4 Sekunden verfällt die Rückfrage
  let confirming = $state<string | null>(null);
  let confirmTimer: ReturnType<typeof setTimeout> | undefined;
  const version = $derived(customVersion.trim() || release?.next?.[step] || '');
  const running = $derived(release?.runs?.some((r) => r.status !== 'completed') ?? false);

  function confirmFirst(what: string, action: () => Promise<unknown>) {
    if (confirming !== what) {
      confirming = what;
      clearTimeout(confirmTimer);
      confirmTimer = setTimeout(() => (confirming = null), 4000);
      return;
    }
    confirming = null;
    run(action);
  }

  const publish = (channel: 'stable' | 'beta') =>
    confirmFirst(channel, async () => {
      release = await call<ReleaseState>('admin.release.publish', { version, channel });
      customVersion = '';
      app.toast(t('admin.release.started', { version, channel: t(`admin.release.channels.${channel}`) }), 'success');
    });

  const promote = () =>
    confirmFirst('promote', async () => {
      const promoted = release!.promotable!.version;
      release = await call<ReleaseState>('admin.release.promote', { version: promoted });
      app.toast(t('admin.release.promoted', { version: promoted }), 'success');
    });

  // Solange ein Lauf noch baut, den Stand alle 15 Sekunden auffrischen
  $effect(() => {
    if (tab !== 'releases' || !running) return;
    const timer = setInterval(() => call<ReleaseState>('admin.release.state').then((r) => (release = r)).catch(() => {}), 15_000);
    return () => clearInterval(timer);
  });

  /** Geheimnis in Vierergruppen, damit man es leichter abtippt */
  const grouped = (secret: string) => secret.match(/.{1,4}/g)?.join(' ') ?? secret;

  function load(which: string) {
    tab = which;
    run(async () => {
      if (which === 'capes') submissions = await call('admin.submissions');
      else if (which === 'reports') reports = await call('moderation.reports');
      else if (which === 'bans') bans = await call('moderation.bans');
      else if (which === 'log') log = await call('moderation.log');
      else if (which === 'releases') release = await call<ReleaseState>('admin.release.state');
      else admins = await call('admin.admins');
    });
  }

  const review = (id: string, approve: boolean) =>
    run(async () => {
      submissions = await call('admin.review', { id, approve, reason: approve ? null : reasons[id]?.trim() || null });
      if (reviewing?.id === id) reviewing = null;
    });

  // Der Dialog bindet den Ablehnungsgrund: Svelte verbietet bind auf einen undefinierten Wert, wenn die Prop einen Standard hat
  function openReview(item: CapeSubmission) {
    reasons[item.id] ??= '';
    reviewing = item;
  }

  const closeReport = (id: string) => run(async () => (reports = await call('moderation.closeReport', { id })));

  function ban(report: PlayerReport) {
    const length = days[report.id] ?? '7';
    run(async () => {
      await call('moderation.ban', { uuid: report.target.uuid, reason: reasons[report.id]?.trim() || null, days: length === '0' ? null : Number(length) });
      reports = await call('moderation.reports');
      app.toast(t('admin.banned', { name: report.target.name }), 'success');
    });
  }

  const unban = (uuid: string) => run(async () => (bans = await call('moderation.unban', { uuid })));
  const removeAdmin = (uuid: string) => run(async () => (admins = await call('admin.setAdmin', { uuid, admin: false })));
  const addAdmin = (uuid: string) => run(async () => (admins = await call('admin.setAdmin', { uuid, admin: true })));
  const candidates = $derived(app.social.friends.filter((f) => f.relation === 'friends' && !admins?.some((a) => a.uuid === f.uuid)));
</script>

{#if !totp}
  <div class="card"><p class="desc">{t('admin.loading')}</p></div>
{:else if !unlocked}
  <div class="gate">
    <div class="gate-card">
      <span class="gate-icon"><Icon name="shield" size={26} /></span>
      {#if !totp.configured && !setup}
        <h3>{t('admin.totp.setupTitle')}</h3>
        <p class="desc">{t('admin.totp.setupText')}</p>
        <button class="btn btn-grad" disabled={busy} onclick={startSetup}>{t('admin.totp.setupStart')}</button>
      {:else}
        {#if setup}
          <h3>{t('admin.totp.setupTitle')}</h3>
          <p class="desc">{t('admin.totp.setupStep')}</p>
          {#if setup.qr}
            <div class="qr" role="img" aria-label={t('admin.totp.qr')}>{@html setup.qr}</div>
          {/if}
          <div class="secret">
            <code>{grouped(setup.secret)}</code>
            <button class="icon-btn flat" aria-label={t('admin.totp.copy')} title={t('admin.totp.copy')} onclick={copySecret}><Icon name="copy" size={14} /></button>
          </div>
          <p class="desc small">{t('admin.totp.setupDetails')}</p>
        {:else}
          <h3>{t('admin.totp.title')}</h3>
          <p class="desc">{t('admin.totp.text')}</p>
        {/if}
        {#if totp.lockedUntil && totp.lockedUntil > now}
          <p class="desc warn"><Icon name="warning" size={13} />{t('admin.totp.locked', { when: new Date(totp.lockedUntil).toLocaleTimeString('de-DE', { hour: '2-digit', minute: '2-digit' }) })}</p>
        {/if}
        <form class="code" onsubmit={(e) => { e.preventDefault(); verify(); }}>
          <label class="otp" class:focused={codeFocused} class:busy>
            <input
              bind:this={codeInput}
              value={code}
              oninput={onCodeInput}
              onfocus={() => (codeFocused = true)}
              onblur={() => (codeFocused = false)}
              inputmode="numeric"
              autocomplete="one-time-code"
              maxlength="6"
              disabled={busy}
              aria-label={t('admin.totp.code')} />
            {#each [0, 1, 2, 3, 4, 5] as i (i)}
              <span class="cell" class:filled={digits[i] !== undefined} class:active={codeFocused && i === Math.min(code.length, 5)} class:gap={i === 3} aria-hidden="true">{digits[i] ?? ''}</span>
            {/each}
          </label>
          <button class="btn btn-grad confirm" disabled={busy || code.length !== 6}>
            {#if busy}<span class="spinner dark"></span>{/if}{t('admin.totp.confirm')}
          </button>
        </form>
      {/if}
    </div>
  </div>
{:else}
<div class="unlocked">
  <span class="desc"><Icon name="shield" size={12} />{t('admin.totp.unlocked', { minutes: minutesLeft })}</span>
  <button class="btn btn-flat sm" disabled={busy} onclick={lock}><Icon name="lock" size={12} />{t('admin.totp.lock')}</button>
</div>

<Segmented value={tab} label={t('admin.title')} options={tabs} onchange={load} />

<div class="card">
  {#if tab === 'capes'}
    {#each submissions ?? [] as item (item.id)}
      <div class="item">
        <button class="thumbs" title={t('admin.capeReview.open')} aria-label={t('admin.capeReview.openNamed', { name: item.name })} onclick={() => openReview(item)}>
          <span class="cape-back" style="background-image: url('{item.url}')"></span>
          <img class="cape" src={item.url} alt="" />
          <span class="zoom"><Icon name="search" size={16} /></span>
        </button>
        <div class="text"><span class="name truncate">{item.name}</span><span class="desc">{item.ownerName} · {ago(item.created)}</span></div>
        <span class="field reason"><input bind:value={reasons[item.id]} placeholder={t('admin.rejectReason')} aria-label={t('admin.rejectReason')} maxlength="200" /></span>
        <button class="btn btn-ghost sm" onclick={() => openReview(item)}>{t('admin.capeReview.preview')}</button>
        <button class="btn btn-danger sm" disabled={busy} onclick={() => review(item.id, false)}>{t('admin.reject')}</button>
        <button class="btn btn-second sm" disabled={busy} onclick={() => review(item.id, true)}><Icon name="check" size={13} />{t('admin.approve')}</button>
      </div>
    {:else}<p class="desc">{submissions === null ? t('admin.loading') : t('admin.noCapes')}</p>{/each}
  {:else if tab === 'reports'}
    {#each reports ?? [] as report (report.id)}
      <div class="item column">
        <div class="line">
          <Head uuid={report.target.uuid} size={34} radius={6} />
          <div class="text">
            <span class="name">{report.target.name} <span class="chip">{t(`report.kinds.${report.kind}`)}</span></span>
            <span class="desc">{t('admin.reportedBy', { name: report.reporter.name, when: ago(report.created) })}</span>
          </div>
          <button class="btn btn-flat sm" disabled={busy} onclick={() => closeReport(report.id)}>{t('admin.closeReport')}</button>
        </div>
        {#if report.text}<p class="quote">{report.text}</p>{/if}
        {#if report.messages.length > 0}
          <div class="messages">
            {#each report.messages as message, index (index)}
              <span><b>{message.fromTarget ? report.target.name : report.reporter.name}:</b> {message.text}</span>
            {/each}
          </div>
        {/if}
        <div class="line">
          <span class="field reason"><input bind:value={reasons[report.id]} placeholder={t('admin.banReason')} aria-label={t('admin.banReason')} maxlength="200" /></span>
          <Segmented
            value={days[report.id] ?? '7'}
            label={t('admin.banDays')}
            options={[{ value: '1', label: t('admin.day') }, { value: '7', label: t('admin.week') }, { value: '30', label: t('admin.month') }, { value: '0', label: t('admin.forever') }]}
            onchange={(value) => (days[report.id] = value)} />
          <button class="btn btn-danger sm" style="background: var(--red-soft)" disabled={busy} onclick={() => ban(report)}>{t('admin.ban')}</button>
        </div>
      </div>
    {:else}<p class="desc">{reports === null ? t('admin.loading') : t('admin.noReports')}</p>{/each}
  {:else if tab === 'bans'}
    {#each bans ?? [] as entry (entry.uuid)}
      <div class="item">
        <Head uuid={entry.uuid} size={34} radius={6} dim />
        <div class="text">
          <span class="name truncate">{entry.name}</span>
          <span class="desc">{entry.until ? t('admin.until', { when: new Date(entry.until).toLocaleDateString('de-DE') }) : t('admin.forever')}{entry.reason ? ` · ${entry.reason}` : ''}</span>
        </div>
        <button class="btn btn-second sm" disabled={busy} onclick={() => unban(entry.uuid)}>{t('admin.unban')}</button>
      </div>
    {:else}<p class="desc">{bans === null ? t('admin.loading') : t('admin.noBans')}</p>{/each}
  {:else if tab === 'admins'}
    {#each admins ?? [] as entry (entry.uuid)}
      <div class="item">
        <Head uuid={entry.uuid} size={34} radius={6} />
        <div class="text"><span class="name truncate">{entry.name}</span></div>
        <button class="btn btn-flat sm" disabled={busy} title={t('admin.totp.resetHint')} onclick={() => resetTotp(entry.uuid, entry.name)}>{t('admin.totp.reset')}</button>
        <button class="btn btn-danger sm" disabled={busy} onclick={() => removeAdmin(entry.uuid)}>{t('admin.removeAdmin')}</button>
      </div>
    {:else}<p class="desc">{admins === null ? t('admin.loading') : t('admin.noAdmins')}</p>{/each}
    {#each candidates as friend (friend.uuid)}
      <div class="item">
        <Head uuid={friend.uuid} size={34} radius={6} dim />
        <div class="text"><span class="name truncate">{friend.name}</span><span class="desc">{t('admin.friend')}</span></div>
        <button class="btn btn-flat sm" disabled={busy} onclick={() => addAdmin(friend.uuid)}>{t('admin.addAdmin')}</button>
      </div>
    {/each}
  {:else if tab === 'releases'}
    {#if release === null}
      <p class="desc">{t('admin.loading')}</p>
    {:else if !release.configured}
      <div class="item column">
        <span class="name">{t('admin.release.setupTitle')}</span>
        <p class="desc multiline">{t('admin.release.setupText')}</p>
      </div>
    {:else}
      <div class="item">
        <div class="text">
          <span class="name">{t('admin.release.current')}</span>
          <span class="desc">
            {t('admin.release.stableIs', { version: release.stable?.version ?? '–' })} · {t('admin.release.betaIs', { version: release.beta?.version ?? '–' })} ·
            {release.repo} ({release.branch})
          </span>
        </div>
      </div>
      <div class="item column">
        <span class="name">{t('admin.release.nextTitle')}</span>
        <div class="line wrap">
          <Segmented
            value={step}
            label={t('admin.release.step')}
            options={[
              { value: 'patch', label: `${t('admin.release.patch')} ${release.next?.patch ?? ''}` },
              { value: 'minor', label: `${t('admin.release.minor')} ${release.next?.minor ?? ''}` },
              { value: 'major', label: `${t('admin.release.major')} ${release.next?.major ?? ''}` }
            ]}
            onchange={(value) => { step = value as typeof step; customVersion = ''; }} />
          <span class="field version"><input bind:value={customVersion} placeholder={release.next?.[step] ?? ''} aria-label={t('admin.release.version')} maxlength="14" /></span>
        </div>
        <div class="line wrap">
          <button class="btn btn-second sm" disabled={busy || running || !version} onclick={() => publish('beta')}>
            <Icon name="upload" size={13} />{confirming === 'beta' ? t('admin.release.confirm', { version }) : t('admin.release.publishBeta', { version })}
          </button>
          <button class="btn btn-grad sm" disabled={busy || running || !version} onclick={() => publish('stable')}>
            <Icon name="upload" size={13} />{confirming === 'stable' ? t('admin.release.confirm', { version }) : t('admin.release.publishStable', { version })}
          </button>
          {#if release.promotable}
            <button class="btn btn-flat sm" disabled={busy || running} onclick={promote}>
              <Icon name="arrowRight" size={13} />{confirming === 'promote' ? t('admin.release.confirm', { version: release.promotable.version }) : t('admin.release.promote', { version: release.promotable.version })}
            </button>
          {/if}
        </div>
        <p class="desc multiline">{t('admin.release.hint')}</p>
      </div>
      {#each release.runs ?? [] as runEntry (runEntry.id)}
        {@const state = runEntry.status !== 'completed' ? 'running' : runEntry.conclusion === 'success' ? 'ok' : 'failed'}
        <div class="item">
          <span class="run-dot {state}"></span>
          <div class="text">
            <span class="name truncate">{runEntry.title}</span>
            <span class="desc">{t(`admin.release.runStates.${state}`)} · {ago(runEntry.created)}</span>
          </div>
          <button class="btn btn-flat sm" onclick={() => call('shell.openUrl', { url: runEntry.url })}><Icon name="external" size={12} />{t('admin.release.openRun')}</button>
        </div>
      {/each}
    {/if}
  {:else}
    {#each log ?? [] as entry (entry.id)}
      <div class="item">
        <div class="text">
          <span class="name">{t('admin.logLine', { actor: entry.actor, action: t(`admin.actions.${entry.action.replace('.', '_')}`), target: entry.target ?? '' })}</span>
          <span class="desc">{ago(entry.created)}{entry.detail ? ` · ${entry.detail}` : ''}</span>
        </div>
      </div>
    {:else}<p class="desc">{log === null ? t('admin.loading') : t('admin.noLog')}</p>{/each}
  {/if}
</div>
{/if}

{#if reviewing}
  {@const item = reviewing}
  <CapeReviewDialog submission={item} {busy} bind:reason={reasons[item.id]} onreview={(approve) => review(item.id, approve)} onclose={() => (reviewing = null)} />
{/if}

<style>
  /* Zwei-Faktor: zentrierte Glasfläche wie die Bereiche der Einstellungen */
  .gate {
    padding: 24px 0 40px;
    display: flex;
    justify-content: center;
  }
  .gate-card {
    width: min(460px, 100%);
    padding: 32px 32px 28px;
    border-radius: var(--radius-l);
    background: var(--glass);
    border: 1px solid var(--line);
    display: flex;
    flex-direction: column;
    align-items: center;
    gap: 12px;
    text-align: center;
  }
  .gate-icon {
    width: 56px;
    height: 56px;
    margin-bottom: 4px;
    border-radius: 28px;
    background: var(--accent-soft-strong);
    color: var(--accent-text);
    box-shadow: 0 0 0 8px color-mix(in srgb, var(--accent-from) 8%, transparent);
    display: flex;
    align-items: center;
    justify-content: center;
  }
  h3 {
    font-family: var(--display);
    font-size: 22px;
    font-weight: 700;
    line-height: 1.05;
    letter-spacing: 0.04em;
    text-transform: uppercase;
    color: var(--text-strong);
  }
  .gate .desc {
    max-width: 380px;
    font-size: 13px;
    line-height: 1.55;
  }
  .gate .small {
    font-size: 11.5px;
  }
  .gate .warn {
    display: flex;
    align-items: center;
    gap: 6px;
    color: var(--yellow);
  }
  .qr {
    width: 176px;
    height: 176px;
    margin-top: 4px;
    padding: 8px;
    border-radius: var(--radius-m);
    background: #fff;
    overflow: hidden;
  }
  .qr :global(svg) {
    display: block;
    width: 100%;
    height: 100%;
  }
  .secret {
    display: flex;
    align-items: center;
    gap: 8px;
    padding: 8px 10px 8px 14px;
    border-radius: var(--radius-m);
    background: var(--field);
    user-select: all;
  }
  .secret code {
    font-family: 'IBM Plex Mono', monospace;
    font-size: 14px;
    letter-spacing: 0.06em;
    color: var(--text-strong);
  }
  .code {
    width: 100%;
    margin-top: 10px;
    display: flex;
    flex-direction: column;
    align-items: center;
    gap: 16px;
  }
  .otp {
    position: relative;
    display: flex;
    gap: 8px;
    cursor: text;
  }
  .otp.busy {
    opacity: 0.6;
  }
  .otp input {
    position: absolute;
    inset: 0;
    width: 100%;
    height: 100%;
    opacity: 0;
    border: 0;
    caret-color: transparent;
  }
  .cell {
    width: 46px;
    height: 56px;
    border-radius: var(--radius-m);
    background: var(--field);
    box-shadow: inset 0 0 0 1px var(--line);
    display: flex;
    align-items: center;
    justify-content: center;
    font-family: 'IBM Plex Mono', monospace;
    font-size: 24px;
    font-weight: 600;
    color: var(--text-strong);
    transition: box-shadow 0.15s ease, background 0.15s ease;
  }
  .cell.gap {
    margin-left: 10px;
  }
  .cell.filled {
    background: rgba(255, 255, 255, 0.08);
  }
  .cell.active {
    box-shadow: inset 0 0 0 2px var(--text-strong);
  }
  .cell.active:not(.filled)::after {
    content: '';
    width: 2px;
    height: 24px;
    background: var(--text-strong);
    animation: blink 1s steps(1) infinite;
  }
  @keyframes blink {
    50% {
      opacity: 0;
    }
  }
  .confirm {
    width: 100%;
    max-width: 316px;
    justify-content: center;
  }
  .unlocked {
    display: flex;
    align-items: center;
    justify-content: space-between;
    gap: 12px;
    margin-bottom: 10px;
  }
  .unlocked .desc {
    display: flex;
    align-items: center;
    gap: 6px;
  }
  .wrap {
    flex-wrap: wrap;
  }
  .version {
    width: 120px;
    height: 34px;
  }
  .multiline {
    line-height: 1.5;
    white-space: pre-line;
  }
  .run-dot {
    width: 9px;
    height: 9px;
    border-radius: 5px;
    flex-shrink: 0;
    background: var(--muted-2);
  }
  .run-dot.ok {
    background: #5fd38a;
  }
  .run-dot.failed {
    background: var(--red);
  }
  .run-dot.running {
    background: var(--yellow);
    animation: pulse 1.2s ease-in-out infinite;
  }
  @keyframes pulse {
    50% {
      opacity: 0.35;
    }
  }
  .card {
    margin-top: 14px;
    padding: 4px 18px;
    border-radius: var(--radius-l);
    background: var(--glass);
    border: 1px solid var(--line);
  }
  .item {
    padding: 12px 0;
    display: flex;
    align-items: center;
    gap: 12px;
  }
  .item.column {
    flex-direction: column;
    align-items: stretch;
  }
  .item + .item {
    border-top: 1px solid var(--line);
  }
  .line {
    display: flex;
    align-items: center;
    gap: 12px;
  }
  .thumbs {
    position: relative;
    display: flex;
    gap: 8px;
    flex-shrink: 0;
    padding: 0;
    border: 0;
    background: transparent;
    cursor: zoom-in;
  }
  .thumbs .zoom {
    position: absolute;
    inset: 0;
    display: flex;
    align-items: center;
    justify-content: center;
    border-radius: 4px;
    color: #fff;
    background: rgb(0 0 0 / 45%);
    opacity: 0;
    transition: opacity 0.15s;
  }
  .thumbs:hover .zoom,
  .thumbs:focus-visible .zoom {
    opacity: 1;
  }
  /* Rückseite des Capes wie in der Cape-Auswahl: Ausschnitt 10×16 bei (1,1) der 64×32-Textur */
  .cape-back {
    display: block;
    flex-shrink: 0;
    width: 35px;
    height: 56px;
    border-radius: 4px;
    background-color: var(--field);
    background-size: 640% 200%;
    background-position: 1.85% 6.25%;
    image-rendering: pixelated;
  }
  /* Ganze Textur, damit auch Innenseite und Elytra geprüft werden können */
  .cape {
    flex-shrink: 0;
    width: 112px;
    height: 56px;
    border-radius: 4px;
    image-rendering: pixelated;
    background: var(--field);
  }
  .text {
    flex-grow: 1;
    min-width: 0;
    display: flex;
    flex-direction: column;
    gap: 3px;
  }
  .name {
    font-size: 13.5px;
    font-weight: 600;
    color: var(--text-strong);
  }
  .desc {
    font-size: 12px;
    color: var(--muted-2);
  }
  p.desc {
    padding: 16px 0;
  }
  .reason {
    flex: 0 1 220px;
    height: 34px;
  }
  .line .reason {
    flex-grow: 1;
  }
  .quote {
    font-size: 13px;
    line-height: 1.45;
    color: var(--text);
    user-select: text;
  }
  .messages {
    max-height: 160px;
    overflow-y: auto;
    padding: 10px;
    border-radius: 8px;
    background: rgba(0, 0, 0, 0.25);
    display: flex;
    flex-direction: column;
    gap: 4px;
    font-size: 12.5px;
    user-select: text;
  }
</style>
