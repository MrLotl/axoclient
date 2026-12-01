<script lang="ts">
  import { onMount } from 'svelte';
  import Icon from './Icon.svelte';
  import Head from './Head.svelte';
  import Segmented from './Segmented.svelte';
  import { app } from '../stores/app.svelte';
  import { call } from '../bridge/bridge';
  import { t } from '../i18n';
  import { ago } from '../util/format';
  import type { AdminLogEntry, BanEntry, CapeSubmission, PlayerReport } from '../types';

  // Rollen prüft immer der Dienst; hier wird nur ausgeblendet, was nicht geht
  const isOwner = $derived(app.social.me?.role === 'owner');
  let tab = $state('capes');
  let submissions = $state<CapeSubmission[] | null>(null);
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
    ...(isOwner ? [{ value: 'admins', label: t('admin.admins') }, { value: 'log', label: t('admin.log') }] : [])
  ]);

  onMount(() => load('capes'));

  async function run(work: () => Promise<unknown>) {
    busy = true;
    try {
      await work();
    } catch (e) {
      app.error(e);
    } finally {
      busy = false;
    }
  }

  function load(which: string) {
    tab = which;
    run(async () => {
      if (which === 'capes') submissions = await call('admin.submissions');
      else if (which === 'reports') reports = await call('moderation.reports');
      else if (which === 'bans') bans = await call('moderation.bans');
      else if (which === 'log') log = await call('moderation.log');
      else admins = await call('admin.admins');
    });
  }

  const review = (id: string, approve: boolean) =>
    run(async () => (submissions = await call('admin.review', { id, approve, reason: approve ? null : reasons[id]?.trim() || null })));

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

<Segmented value={tab} label={t('admin.title')} options={tabs} onchange={load} />

<div class="card">
  {#if tab === 'capes'}
    {#each submissions ?? [] as item (item.id)}
      <div class="item">
        <img class="cape" src={item.url} alt={item.name} />
        <div class="text"><span class="name truncate">{item.name}</span><span class="desc">{item.ownerName} · {ago(item.created)}</span></div>
        <span class="field reason"><input bind:value={reasons[item.id]} placeholder={t('admin.rejectReason')} aria-label={t('admin.rejectReason')} maxlength="200" /></span>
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

<style>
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
  .cape {
    width: 72px;
    height: 36px;
    border-radius: 5px;
    object-fit: cover;
    object-position: left top;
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
