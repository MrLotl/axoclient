<script lang="ts">
  import { onMount, untrack } from 'svelte';
  import { app } from '../lib/stores/app.svelte';
  import { call } from '../lib/bridge/bridge';
  import { t, tr } from '../lib/i18n';
  import Icon from '../lib/components/Icon.svelte';
  import ColorPicker from '../lib/components/ColorPicker.svelte';
  import Toggle from '../lib/components/Toggle.svelte';
  import Checkbox from '../lib/components/Checkbox.svelte';
  import Select from '../lib/components/Select.svelte';
  import Segmented from '../lib/components/Segmented.svelte';
  import MemorySlider from '../lib/components/MemorySlider.svelte';
  import Head from '../lib/components/Head.svelte';
  import DevicesCard from '../lib/components/DevicesCard.svelte';
  import AdminPanel from '../lib/components/AdminPanel.svelte';
  import NotificationTypeTable from '../lib/components/NotificationTypeTable.svelte';
  import { ago, bytes } from '../lib/util/format';
  import { copyText } from '../lib/util/clipboard';
  import { fadeSlide, expand, bounce, DUR } from '../lib/util/motion';
  import { cardSize } from '../lib/stores/cardSize.svelte';
  import type { BlockedPlayer, DiagnosticItem, CustomGradient, FileRef, LauncherSettings, StorageOverview } from '../lib/types';

  const s = $derived(app.settings!);
  let section = $state('general');
  // Direkt zu einem Bereich springen, z. B. { page: 'settings', tab: 'privacy' }
  $effect(() => {
    const tab = app.route.tab;
    if (tab && sections.some((x) => x.id === tab)) section = tab;
  });
  let storage = $state<StorageOverview | null>(null);
  let diagnostics = $state<DiagnosticItem[] | null>(null);
  let diagnosing = $state(false);
  let contrast = $state<{ ratio: number; ok: boolean } | null>(null);
  let memory = $state(app.settings?.defaults.memoryMb ?? 6144);
  let javaInfo = $state<string>('');

  const sections = $derived([
    { id: 'general', label: 'settings.sections.general' },
    { id: 'game', label: 'settings.sections.game' },
    { id: 'appearance', label: 'settings.sections.appearance' },
    { id: 'notifications', label: 'settings.sections.notifications' },
    { id: 'privacy', label: 'settings.sections.privacy' },
    { id: 'system', label: 'settings.sections.system' },
    ...(app.social.me && app.social.me.role !== 'user' ? [{ id: 'admin', label: 'settings.sections.admin' }] : [])
  ]);

  // ---- Geteilte Einstellungen ----
  const syncAreas = ['keybinds', 'video', 'sound', 'controls', 'interface', 'servers', 'resourcePacks'] as const;
  let syncProfile = $state(true);
  let seedFrom = $state<string | null>(null);
  let seeding = $state(false);
  $effect(() => {
    if (section === 'game') call<{ hasProfile: boolean }>('sync.state').then((r) => (syncProfile = r.hasProfile)).catch(() => {});
  });

  async function seed() {
    if (!seedFrom) return;
    seeding = true;
    try {
      syncProfile = (await call<{ hasProfile: boolean }>('sync.seed', { id: seedFrom })).hasProfile;
      app.toast(t('settings.sync.seeded', { name: app.instances.find((i) => i.id === seedFrom)?.name ?? '' }), 'success');
    } catch (e) {
      app.error(e);
    } finally {
      seeding = false;
    }
  }

  function set(change: (x: LauncherSettings) => void) {
    app.saveSettings(change);
  }

  let memoryTimer: ReturnType<typeof setTimeout> | undefined;
  $effect(() => {
    const value = memory;
    clearTimeout(memoryTimer);
    if (value !== app.settings?.defaults.memoryMb) memoryTimer = setTimeout(() => set((x) => (x.defaults.memoryMb = value)), 500);
  });

  async function checkContrast(from: string, to: string, angle: number) {
    try {
      contrast = await call('appearance.contrast', { from, to, angle });
    } catch {
      contrast = null;
    }
  }

  function setPreset(id: string) {
    const p = app.presets[id];
    if (!p) return;
    set((x) => {
      x.appearance.preset = id;
      x.appearance.accent = { ...p };
    });
    contrast = null;
  }

  // Eigene Verläufe: Vorlage heißt "custom:<id>", der Verlauf selbst liegt in customGradients
  const MAX_CUSTOM = 12;
  const customs = $derived(s.appearance.customGradients ?? []);
  const selectedCustom = $derived(customs.find((c) => `custom:${c.id}` === s.appearance.preset) ?? null);

  function selectCustom(c: CustomGradient) {
    checkContrast(c.from, c.to, c.angle);
    set((x) => {
      x.appearance.preset = `custom:${c.id}`;
      x.appearance.accent = { from: c.from, to: c.to, angle: c.angle };
    });
  }

  function addCustom() {
    if (customs.length >= MAX_CUSTOM) return;
    const c: CustomGradient = { id: Math.random().toString(36).slice(2, 10), ...s.appearance.accent };
    checkContrast(c.from, c.to, c.angle);
    set((x) => {
      x.appearance.customGradients = [...(x.appearance.customGradients ?? []), c];
      x.appearance.preset = `custom:${c.id}`;
      x.appearance.accent = { from: c.from, to: c.to, angle: c.angle };
    });
  }

  function setCustom(field: 'from' | 'to' | 'angle', value: string | number) {
    if (!selectedCustom) return;
    const c = { ...selectedCustom, [field]: value };
    checkContrast(c.from, c.to, c.angle);
    set((x) => {
      x.appearance.customGradients = x.appearance.customGradients.map((g) => (g.id === c.id ? c : g));
      x.appearance.accent = { from: c.from, to: c.to, angle: c.angle };
    });
  }

  function removeCustom(c: CustomGradient) {
    const wasSelected = selectedCustom?.id === c.id;
    set((x) => {
      x.appearance.customGradients = x.appearance.customGradients.filter((g) => g.id !== c.id);
      if (wasSelected) {
        x.appearance.preset = 'axo';
        x.appearance.accent = { ...app.presets.axo! };
      }
    });
    if (wasSelected) contrast = null;
  }

  async function chooseJava() {
    try {
      const files = await call<FileRef[]>('dialog.openFile', { purpose: 'java' });
      if (!files[0]) return;
      const r = await call<{ path: string; major: number | null }>('settings.checkJava', { fileRef: files[0].id });
      if (r.major === null) {
        app.toast(t('settings.javaBroken'), 'error');
        return;
      }
      javaInfo = `Java ${r.major}`;
      set((x) => (x.defaults.java = r.path));
    } catch (e) {
      app.error(e);
    }
  }

  async function loadStorage() {
    storage = null;
    try {
      storage = await call<StorageOverview>('storage.scan');
    } catch (e) {
      app.error(e);
    }
  }

  async function clean(area: string) {
    try {
      const r = await call<{ freed: number; overview: StorageOverview }>('storage.clean', { area });
      storage = r.overview;
      app.toast(t('settings.storage.freed', { size: bytes(r.freed) }), 'success');
    } catch (e) {
      app.error(e);
    }
  }

  async function runDiagnostics() {
    diagnosing = true;
    try {
      diagnostics = await call<DiagnosticItem[]>('diagnostics.run');
    } catch (e) {
      app.error(e);
    } finally {
      diagnosing = false;
    }
  }

  async function copyReport() {
    if (!diagnostics) return;
    const text = [
      `AxoClient ${app.version} · ${new Date().toLocaleString('de-DE')}`,
      ...diagnostics.map((d) => `${d.status === 'ok' ? 'OK     ' : d.status === 'warning' ? 'WARNUNG' : 'FEHLER '} [${t(`diagnostics.areas.${d.area}`)}] ${tr(d.title)}${d.detail ? ' – ' + tr(d.detail) : ''}`)
    ].join('\n');
    try {
      await copyText(await call<string>('text.redact', { text }));
      app.toast(t('settings.diagnostics.copied'), 'success');
    } catch (e) {
      app.error(e);
    }
  }

  async function checkUpdate() {
    try {
      const u = await call('update.check');
      if (!u) app.toast(t('settings.updates.upToDate'), 'success');
      else app.dialog = { kind: 'update' };
    } catch (e) {
      app.error(e);
    }
  }

  // ---- Vorige Launcher-Version ----
  let previousVersion = $state<string | null>(null);
  $effect(() => {
    if (section === 'general') call<{ previous: string | null }>('update.state').then((state) => (previousVersion = state.previous)).catch(() => {});
  });

  function rollBack() {
    app.dialog = {
      kind: 'confirm',
      data: {
        title: t('settings.updates.rollBackTitle', { version: previousVersion ?? '' }),
        text: t('settings.updates.rollBackText'),
        confirm: t('settings.updates.rollBack'),
        onconfirm: () => call('update.rollBack').catch((e) => app.error(e))
      }
    };
  }

  // ---- Blockierte Spieler ----
  let unblocking = $state<string[]>([]);

  $effect(() => {
    if (section === 'privacy' && app.social.available && app.blocked === null) app.refreshBlocked();
  });

  async function setBlocked(player: BlockedPlayer, block: boolean) {
    unblocking = [...unblocking, player.uuid];
    try {
      await call('social.block', { uuid: player.uuid, block });
      if (!block)
        app.toast(t('settings.privacy.unblocked', { name: player.name }), 'success', {
          label: t('common.undo'),
          run: () => setBlocked(player, true)
        });
    } catch (e) {
      app.error(e);
    } finally {
      unblocking = unblocking.filter((u) => u !== player.uuid);
    }
  }

  function deleteOnline() {
    app.dialog = {
      kind: 'confirm',
      data: {
        title: t('settings.privacy.deleteTitle'),
        text: t('settings.privacy.deleteText'),
        confirm: t('settings.privacy.deleteConfirm'),
        danger: true,
        icon: 'trash',
        onconfirm: async () => {
          try {
            await call('social.deleteAccount');
            app.toast(t('settings.privacy.deleted'), 'success');
          } catch (e) {
            app.error(e);
          }
        }
      }
    };
  }

  onMount(() => {
    if (selectedCustom) checkContrast(selectedCustom.from, selectedCustom.to, selectedCustom.angle);
  });

  $effect(() => {
    if (section === 'system' && !storage) loadStorage();
  });

  const storageParts = $derived(
    storage
      ? [
          // Alte Spiel-Logs stecken in den Instanzen: dort abziehen, damit nichts doppelt zählt
          { id: null, label: t('settings.storage.instances'), size: storage.instances.reduce((a, i) => a + i.worlds + i.mods + i.rest, 0) - (storage.gameLogs ?? 0) },
          { id: 'gameLogs', label: t('settings.storage.gameLogs'), size: storage.gameLogs ?? 0, action: 'settings.storage.cleanGameLogs' },
          { id: 'backups', label: t('settings.storage.backups'), size: storage.backups, action: 'settings.storage.cleanBackups' },
          { id: 'game', label: t('settings.storage.game'), size: storage.game, action: 'settings.storage.cleanGame' },
          { id: 'java', label: t('settings.storage.java'), size: storage.java, action: 'settings.storage.cleanJava' },
          { id: 'cache', label: t('settings.storage.cache'), size: storage.cache, action: 'settings.storage.cleanCache' },
          { id: 'logs', label: t('settings.storage.logs'), size: storage.logs, action: 'settings.storage.cleanLogs' },
          { id: null, label: t('settings.storage.servers'), size: storage.servers }
        ]
      : []
  );

  const diagnosticAreas = ['system', 'paths', 'java', 'network', 'launcher', 'account', 'instances'];
  const storageColors = ['var(--accent-from)', '#c084fc', 'var(--accent-to)', '#4c8dff', '#3fb950', '#e3b341', '#6b6b6b', '#a3a3a3'];

  // Lange nicht gespielte Instanzen: löschen landet im Papierkorb
  function removeInactive(id: string, name: string) {
    app.dialog = {
      kind: 'confirm',
      data: {
        title: t('instance.settings.deleteTitle', { name }),
        text: t('instance.settings.deleteText'),
        confirm: t('instance.settings.delete'),
        danger: true,
        icon: 'trash',
        onconfirm: async () => {
          try {
            await call('instances.delete', { id });
            await app.refreshInstances();
            await loadStorage();
          } catch (e) {
            app.error(e);
          }
        }
      }
    };
  }

  const inactiveSince = (i: { lastPlayed: string | null; createdAt: string }) =>
    i.lastPlayed ? t('settings.storage.lastPlayed', { when: ago(i.lastPlayed) }) : t('settings.storage.neverPlayed', { when: ago(i.createdAt) });

  // Gleitender Unterstrich unter dem aktiven Tab, wie bei den Instanzen
  let tabsNav: HTMLElement | undefined = $state();
  let indicator = $state<{ left: number; width: number } | null>(null);
  let indicatorReady = $state(false);

  function measureIndicator() {
    const active = tabsNav?.querySelector<HTMLElement>('[aria-current="page"]');
    indicator = active ? { left: active.offsetLeft, width: active.offsetWidth } : null;
  }

  // Bei schmalen Fenstern den gewählten Tab in den sichtbaren Bereich schieben
  function revealActiveTab(nav: HTMLElement, smooth: boolean) {
    const active = nav.querySelector<HTMLElement>('[aria-current="page"]');
    if (!active) return;
    const margin = 24;
    const left = active.offsetLeft;
    const right = left + active.offsetWidth;
    const behavior = smooth ? 'smooth' : 'auto';
    if (left < nav.scrollLeft) nav.scrollTo({ left: left - margin, behavior });
    else if (right > nav.scrollLeft + nav.clientWidth) nav.scrollTo({ left: right - nav.clientWidth + margin, behavior });
  }

  $effect(() => {
    void section;
    void sections;
    const nav = tabsNav;
    if (!nav) return;
    const smooth = untrack(() => indicatorReady);
    // Erst messen, wenn der neue aktive Tab im DOM markiert ist
    const frame = requestAnimationFrame(() => {
      measureIndicator();
      revealActiveTab(nav, smooth);
      // Beim ersten Anzeigen nicht von links hereinfahren
      requestAnimationFrame(() => (indicatorReady = true));
    });
    const observer = new ResizeObserver(measureIndicator);
    observer.observe(nav);
    for (const element of nav.children) observer.observe(element);
    return () => {
      cancelAnimationFrame(frame);
      observer.disconnect();
    };
  });
</script>

{#snippet groupHead(title: string, hint: string = '')}
  <header class="group-head">
    <h2>{title}</h2>
    {#if hint}<p>{hint}</p>{/if}
  </header>
{/snippet}

{#if s}
  <div class="page">
    <header class="head">
      <h1>{t('settings.title')}</h1>
      <span class="count-pill">AxoClient {app.version}</span>
    </header>

    <nav class="tabs" aria-label={t('settings.title')} bind:this={tabsNav}>
      {#if indicator}
        <span class="indicator" class:ready={indicatorReady} style="transform: translateX({indicator.left}px); width: {indicator.width}px" aria-hidden="true"></span>
      {/if}
      {#each sections as sec (sec.id)}
        <button class="tab" aria-current={section === sec.id ? 'page' : undefined} onclick={() => (section = sec.id)}>{t(sec.label)}</button>
      {/each}
    </nav>

    <div class="scroll">
      {#key section}
      <div class="body" in:fadeSlide={{ y: -6, duration: DUR.med + 20 }}>
      {#if section === 'general'}
        <div class="layout">
          <section class="group">
            {@render groupHead(t('settings.groups.launcher'), t('settings.groups.launcherHint'))}
            <div class="item">
              <div class="text"><span class="name">{t('settings.autostart')}</span><span class="desc">{t('settings.autostartHint')}</span></div>
              <Toggle checked={s.autostart} label={t('settings.autostart')} onchange={(v) => set((x) => (x.autostart = v))} />
            </div>
            <div class="item">
              <div class="text"><span class="name">{t('settings.runInBackground')}</span><span class="desc">{t('settings.runInBackgroundHint')}</span></div>
              <Toggle checked={s.runInBackground} label={t('settings.runInBackground')} onchange={(v) => set((x) => (x.runInBackground = v))} />
            </div>
            <div class="item">
              <div class="text"><span class="name">{t('settings.afterLaunch')}</span><span class="desc">{t('settings.afterLaunchHint')}</span></div>
              <Select
                value={s.afterLaunch}
                label={t('settings.afterLaunch')}
                width="180px"
                options={[
                  { value: 'open', label: t('settings.afterLaunchOptions.open') },
                  { value: 'minimize', label: t('settings.afterLaunchOptions.minimize') },
                  { value: 'hide', label: t('settings.afterLaunchOptions.hide') },
                  { value: 'close', label: t('settings.afterLaunchOptions.close') }
                ]}
                onchange={(v) => set((x) => (x.afterLaunch = v as LauncherSettings['afterLaunch']))} />
            </div>
          </section>
          <section class="group">
            {@render groupHead(t('settings.sections.updates'), t('settings.updates.hint'))}
            <div class="version">
              <span class="version-number">{app.version}</span>
              {#if app.update}
                <span class="chip accent">{t('settings.updates.available', { version: app.update.version })}</span>
              {/if}
              <span class="grow"></span>
              <button class="btn btn-second sm" onclick={checkUpdate}><Icon name="refresh" size={13} />{t('settings.updates.check')}</button>
            </div>
            <div class="item">
              <div class="text"><span class="name">{t('updates.auto')}</span><span class="desc">{t('settings.updates.autoHint')}</span></div>
              <Toggle checked={s.updates.auto} label={t('updates.auto')} onchange={(v) => set((x) => (x.updates.auto = v))} />
            </div>
            <div class="item">
              <div class="text"><span class="name">{t('settings.updates.channel')}</span><span class="desc">{t('settings.updates.channelHint')}</span></div>
              <Segmented value={s.updates.channel} label={t('settings.updates.channel')} options={[{ value: 'stable', label: t('settings.updates.stable') }, { value: 'beta', label: 'Beta' }]} onchange={(v) => set((x) => (x.updates.channel = v as 'stable' | 'beta'))} />
            </div>
            {#if previousVersion}
              <div class="item">
                <div class="text"><span class="name">{t('settings.updates.previous', { version: previousVersion })}</span><span class="desc">{t('settings.updates.previousHint')}</span></div>
                <button class="btn btn-second sm" onclick={rollBack}>{t('settings.updates.rollBack')}</button>
              </div>
            {/if}
          </section>
          <section class="group">
            {@render groupHead('Discord', t('settings.discordHint'))}
            <div class="item">
              <div class="text"><span class="name">{t('settings.discord')}</span></div>
              <Toggle checked={s.integrations.discordRpc} label={t('settings.discord')} onchange={(v) => set((x) => (x.integrations.discordRpc = v))} />
            </div>
            {#if s.integrations.discordRpc}
              <div class="item" transition:expand>
                <div class="text"><span class="name">{t('settings.discordShow')}</span><span class="desc">{t('settings.discordShowHint')}</span></div>
                <Segmented
                  value={s.integrations.discordShow}
                  label={t('settings.discordShow')}
                  options={[{ value: 'always', label: t('settings.discordShowAlways') }, { value: 'playing', label: t('settings.discordShowPlaying') }]}
                  onchange={(v) => set((x) => (x.integrations.discordShow = v as 'always' | 'playing'))} />
              </div>
            {/if}
          </section>
          <section class="group">
            {@render groupHead(t('settings.groups.ingame'), t('settings.groups.ingameHint'))}
            <div class="item">
              <div class="text"><span class="name">{t('settings.relay')}</span><span class="desc">{t('settings.relayHint')}</span></div>
              <Toggle checked={s.integrations.friendJoinRelay} label={t('settings.relay')} onchange={(v) => set((x) => (x.integrations.friendJoinRelay = v))} />
            </div>
            <div class="item">
              <div class="text"><span class="name">{t('settings.tablist')}</span><span class="desc">{t('settings.tablistHint')}</span></div>
              <Toggle checked={s.integrations.tablistIcon} label={t('settings.tablist')} onchange={(v) => set((x) => (x.integrations.tablistIcon = v))} />
            </div>
          </section>
        </div>
      {:else if section === 'game'}
        <div class="layout">
          <section class="group">
            {@render groupHead(t('settings.groups.window'), t('settings.windowModeHint'))}
            <div class="item">
              <div class="text"><span class="name">{t('settings.windowMode')}</span></div>
              <Segmented
                value={s.game.windowMode}
                label={t('settings.windowMode')}
                options={[
                  { value: 'window', label: t('settings.windowModes.window') },
                  { value: 'maximized', label: t('settings.windowModes.maximized') },
                  { value: 'fullscreen', label: t('settings.windowModes.fullscreen') }
                ]}
                onchange={(v) => set((x) => (x.game.windowMode = v as LauncherSettings['game']['windowMode']))} />
            </div>
            {#if s.game.windowMode === 'window'}
              <div class="item" transition:expand>
                <div class="text"><span class="name">{t('settings.windowSize')}</span></div>
                <div class="row">
                  <span class="field small"><input type="number" min="320" max="7680" value={s.game.windowSize.w} onchange={(e) => set((x) => (x.game.windowSize = { ...x.game.windowSize, w: +(e.currentTarget as HTMLInputElement).value }))} aria-label={t('settings.width')} /></span>
                  <span class="hint">×</span>
                  <span class="field small"><input type="number" min="240" max="4320" value={s.game.windowSize.h} onchange={(e) => set((x) => (x.game.windowSize = { ...x.game.windowSize, h: +(e.currentTarget as HTMLInputElement).value }))} aria-label={t('settings.height')} /></span>
                  <span class="hint">px</span>
                </div>
              </div>
            {/if}
            <div class="item">
              <div class="text"><span class="name">{t('settings.checkMods')}</span><span class="desc">{t('settings.checkModsHint')}</span></div>
              <Toggle checked={s.game.checkModsOnLaunch} label={t('settings.checkMods')} onchange={(v) => set((x) => (x.game.checkModsOnLaunch = v))} />
            </div>
          </section>
          <section class="group">
            {@render groupHead(t('settings.defaults'), t('settings.defaultMemoryHint'))}
            <div class="item column">
              <div class="text"><span class="name">{t('settings.defaultMemory')}</span></div>
              <MemorySlider bind:value={memory} />
            </div>
            <div class="item">
              <div class="text">
                <span class="name">Java</span>
                <span class="desc truncate">{s.defaults.java === 'auto' ? t('settings.javaAuto') : `${s.defaults.java}${javaInfo ? ` · ${javaInfo}` : ''}`}</span>
              </div>
              <div class="row">
                {#if s.defaults.java !== 'auto'}<button transition:fadeSlide={{ y: 0, x: 6 }} class="btn btn-flat sm" onclick={() => set((x) => (x.defaults.java = 'auto'))}>{t('settings.javaReset')}</button>{/if}
                <button class="btn btn-second sm" onclick={chooseJava}>{t('settings.javaChoose')}</button>
              </div>
            </div>
          </section>
          <section class="group wide">
            {@render groupHead(t('settings.sync.title'), t('settings.sync.hint'))}
            <div class="item">
              <div class="text"><span class="name">{t('settings.sync.enabled')}</span></div>
              <Toggle checked={s.sync.enabled} label={t('settings.sync.enabled')} onchange={(v) => set((x) => (x.sync.enabled = v))} />
            </div>
            {#if s.sync.enabled}
              <div class="item column" transition:expand>
                <div class="text"><span class="name">{t('settings.sync.what')}</span></div>
                <div class="sync-grid">
                  {#each syncAreas as area (area)}
                    <Checkbox checked={s.sync[area]} label={t(`settings.sync.areas.${area}`)} onchange={(v) => set((x) => (x.sync[area] = v))} />
                  {/each}
                </div>
              </div>
              <div class="item" transition:expand>
                <div class="text">
                  <span class="name">{t('settings.sync.seed')}</span>
                  <span class="desc">{syncProfile ? t('settings.sync.seedHint') : t('settings.sync.noProfile')}</span>
                </div>
                <div class="row">
                  <Select
                    value={seedFrom}
                    label={t('settings.sync.seedFrom')}
                    placeholder={t('settings.sync.seedFrom')}
                    width="200px"
                    options={app.instances.map((i) => ({ value: i.id, label: i.name }))}
                    onchange={(v) => (seedFrom = v)} />
                  <button class="btn btn-second sm" disabled={!seedFrom || seeding} onclick={seed}>{t('settings.sync.seedButton')}</button>
                </div>
              </div>
            {/if}
          </section>
        </div>
      {:else if section === 'appearance'}
        <div class="layout">
          <section class="group wide">
            {@render groupHead(t('settings.groups.accent'), t('settings.appearanceHint'))}
            <div class="presets">
              {#each Object.entries(app.presets) as [id, p] (id)}
                <button class="preset" class:on={s.appearance.preset === id} aria-pressed={s.appearance.preset === id} onclick={() => setPreset(id)}>
                  <span class="swatch" style="background: linear-gradient({p.angle}deg, {p.from}, {p.to})">{#if s.appearance.preset === id}<span class="tick" in:bounce><Icon name="check" size={12} /></span>{/if}</span>
                  <span class="preset-name">{t(`settings.presets.${id}`)}</span>
                </button>
              {/each}
              {#each customs as c, i (c.id)}
                <div class="preset-wrap">
                  <button class="preset" class:on={selectedCustom?.id === c.id} aria-pressed={selectedCustom?.id === c.id} onclick={() => selectCustom(c)}>
                    <span class="swatch" style="background: linear-gradient({c.angle}deg, {c.from}, {c.to})">{#if selectedCustom?.id === c.id}<span class="tick" in:bounce><Icon name="check" size={12} /></span>{/if}</span>
                    <span class="preset-name">{t('settings.customNamed', { n: i + 1 })}</span>
                  </button>
                  <button class="preset-remove" aria-label={t('settings.customRemove', { n: i + 1 })} title={t('common.remove')} onclick={() => removeCustom(c)}><Icon name="x" size={11} /></button>
                </div>
              {/each}
              {#if customs.length < MAX_CUSTOM}
                <button class="preset add" onclick={addCustom}>
                  <span class="swatch add-swatch"><Icon name="plus" size={18} /></span>
                  <span class="preset-name">{t('settings.customAdd')}</span>
                </button>
              {/if}
            </div>
            {#if selectedCustom}
              <div class="custom" transition:expand>
                <div class="item">
                  <div class="text"><span class="name">{t('settings.colors')}</span></div>
                  <div class="row">
                    <ColorPicker value={selectedCustom.from} label={t('settings.colorFrom')} onchange={(hex) => setCustom('from', hex)} />
                    <Icon name="arrowRight" />
                    <ColorPicker value={selectedCustom.to} label={t('settings.colorTo')} onchange={(hex) => setCustom('to', hex)} />
                  </div>
                </div>
                <div class="item">
                  <div class="text"><span class="name">{t('settings.angle')}</span></div>
                  <div class="row" style="width: 260px">
                    <input type="range" min="0" max="360" step="5" value={selectedCustom.angle} onchange={(e) => setCustom('angle', +(e.currentTarget as HTMLInputElement).value)} aria-label={t('settings.angle')} style="flex-grow: 1" />
                    <span class="hint" style="width: 40px">{selectedCustom.angle}°</span>
                  </div>
                </div>
                {#if contrast && !contrast.ok}
                  <p class="warn" transition:expand><Icon name="warning" size={14} />{t('settings.lowContrast', { ratio: contrast.ratio.toLocaleString('de-DE') })}</p>
                {/if}
              </div>
            {/if}
          </section>
          <section class="group">
            {@render groupHead(t('settings.groups.stage'), t('settings.groups.stageHint'))}
            <div class="item">
              <div class="text"><span class="name">{t('settings.versionPanorama')}</span><span class="desc">{t('settings.versionPanoramaHint')}</span></div>
              <Toggle checked={s.appearance.versionPanorama} label={t('settings.versionPanorama')} onchange={(v) => set((x) => (x.appearance.versionPanorama = v))} />
            </div>
            <div class="item">
              <div class="text"><span class="name">{t('settings.stageMotion')}</span><span class="desc">{t('settings.stageMotionHint')}</span></div>
              <Toggle checked={s.appearance.stageMotion} label={t('settings.stageMotion')} onchange={(v) => set((x) => (x.appearance.stageMotion = v))} />
            </div>
            <div class="item">
              <div class="text"><span class="name">{t('settings.waveOnStart')}</span><span class="desc">{t('settings.waveOnStartHint')}</span></div>
              <Toggle checked={s.appearance.waveOnStart} label={t('settings.waveOnStart')} onchange={(v) => set((x) => (x.appearance.waveOnStart = v))} />
            </div>
          </section>
          <section class="group">
            {@render groupHead(t('settings.groups.titlebar'), t('settings.groups.titlebarHint'))}
            <div class="item">
              <div class="text"><span class="name">{t('settings.logo')}</span><span class="desc">{t('settings.logoHint')}</span></div>
              <div class="logo-choice" role="radiogroup" aria-label={t('settings.logo')}>
                {#each ['color', 'white', 'tint'] as const as style (style)}
                  {@const current = s.appearance.whiteLogo ? 'white' : s.appearance.tintLogo ? 'tint' : 'color'}
                  <button
                    class="logo-option"
                    class:on={current === style}
                    role="radio"
                    aria-checked={current === style}
                    onclick={() => set((x) => { x.appearance.whiteLogo = style === 'white'; x.appearance.tintLogo = style === 'tint'; })}>
                    {#if style === 'tint'}
                      <span class="logo-mask" style:background-color={s.appearance.logoTint}></span>
                    {:else}
                      <img src="/img/logo.svg" alt="" class:white={style === 'white'} draggable="false" />
                    {/if}
                    {t(`settings.logoStyles.${style}`)}
                  </button>
                {/each}
                <!-- Eigene Farbe: Farbwähler direkt daneben, nur wenn diese Variante gewählt ist -->
                {#if s.appearance.tintLogo && !s.appearance.whiteLogo}
                  <ColorPicker value={s.appearance.logoTint} label={t('settings.logoTint')} onchange={(hex) => set((x) => (x.appearance.logoTint = hex))} />
                {/if}
              </div>
            </div>
            <div class="item">
              <div class="text"><span class="name">{t('settings.headerAccent')}</span><span class="desc">{t('settings.headerAccentHint')}</span></div>
              <Toggle checked={s.appearance.headerAccent} label={t('settings.headerAccent')} onchange={(v) => set((x) => (x.appearance.headerAccent = v))} />
            </div>
            <div class="item">
              <div class="text"><span class="name">{t('settings.headerGlow')}</span><span class="desc">{t('settings.headerGlowHint')}</span></div>
              <Toggle checked={s.appearance.headerGlow} label={t('settings.headerGlow')} onchange={(v) => set((x) => (x.appearance.headerGlow = v))} />
            </div>
          </section>
          <section class="group">
            {@render groupHead(t('settings.groups.cards'), t('settings.groups.cardsHint'))}
            <div class="item">
              <div class="text"><span class="name">{t('settings.cardSize')}</span><span class="desc">{t('settings.cardSizeHint')}</span></div>
              <!-- Zieht man, ändern sich die Karten überall sofort; gespeichert wird beim Loslassen -->
              <label class="card-sizer">
                <i class="a" aria-hidden="true"></i>
                <input type="range" min="0" max="1" step="0.05" value={cardSize.value} aria-label={t('settings.cardSize')}
                  oninput={(e) => (cardSize.preview = parseFloat(e.currentTarget.value))}
                  onchange={(e) => cardSize.save(parseFloat(e.currentTarget.value))} />
                <i class="b" aria-hidden="true"></i>
              </label>
            </div>
            <!-- Vorschau in echter Größe, wie die Karten im Mods-Tab: folgt dem Regler schon beim Ziehen -->
            <div class="card-preview" style="--k: {cardSize.value}" aria-hidden="true">
              {#each [{ name: 'Sodium', sub: '0.6.13 · Modrinth', on: true }, { name: 'Iris Shaders', sub: '1.8.12 · Modrinth', on: true }, { name: 'Lithium', sub: '0.15.1 · Modrinth', on: false }] as mock (mock.name)}
                <div class="mock-card" class:off={!mock.on}>
                  <div class="mock-thumb"><span class="mock-icon"><Icon name="puzzle" size={22} /></span></div>
                  <div class="mock-meta">
                    <span class="mock-name truncate">{mock.name}</span>
                    <span class="mock-sub truncate">{mock.sub}</span>
                  </div>
                  <div class="mock-actions">
                    <span class="mock-btn"><Icon name="send" size={13} /></span>
                    <span class="mock-btn"><Icon name="swap" size={13} /></span>
                    <span class="grow"></span>
                    <Toggle checked={mock.on} label={mock.name} />
                  </div>
                </div>
              {/each}
            </div>
            <div class="item">
              <div class="text"><span class="name">{t('settings.showRecent')}</span><span class="desc">{t('settings.showRecentHint')}</span></div>
              <Toggle checked={app.ui?.views.instancesRecent ?? true} label={t('settings.showRecent')} onchange={(v) => app.updateUiState({ instancesRecent: v ? 'true' : 'false' })} />
            </div>
          </section>
          <section class="group">
            {@render groupHead(t('settings.samplePreview'))}
            <!-- Vorschau: verkleinerter Launcher in der gewählten Akzentfarbe -->
            <div class="sample" aria-hidden="true">
              <div class="mock-bar">
                <span class="mock-logo"></span>
                <span class="mock-nav">
                  <span>{t('app.nav.home')}</span>
                  <span class="on">{t('app.nav.instances')}</span>
                  <span>{t('app.nav.localServers')}</span>
                </span>
                <span class="grow"></span>
                <span class="mock-dot"></span>
              </div>
              <div class="mock-stage">
                <span class="eyebrow">{t('settings.sampleChip')}</span>
                <span class="mock-title">Survival</span>
                <div class="mock-row">
                  <span class="btn btn-grad sm"><Icon name="play" size={12} />{t('common.play')}</span>
                  <span class="chip accent">{t('settings.sampleChip')}</span>
                  <Toggle checked={true} label={t('settings.sampleButton')} />
                </div>
                <div class="mock-progress"><span></span></div>
              </div>
            </div>
          </section>
        </div>
      {:else if section === 'notifications'}
        <div class="layout">
          <section class="group wide">
            {@render groupHead(t('settings.groups.delivery'), t('settings.groups.deliveryHint'))}
            <div class="item">
              <div class="text"><span class="name">{t('settings.toasts')}</span><span class="desc">{t('settings.toastsHint')}</span></div>
              <Toggle checked={s.notifications.windowsToasts} label={t('settings.toasts')} onchange={(v) => set((x) => (x.notifications.windowsToasts = v))} />
            </div>
            <div class="item">
              <div class="text"><span class="name">{t('settings.quietWhilePlaying')}</span><span class="desc">{t('settings.quietWhilePlayingHint')}</span></div>
              <Toggle checked={s.notifications.quietWhilePlaying} label={t('settings.quietWhilePlaying')} onchange={(v) => set((x) => (x.notifications.quietWhilePlaying = v))} />
            </div>
            {#if s.notifications.quietWhilePlaying}
              <div class="item sub" transition:expand>
                <div class="text"><span class="name">{t('settings.invitesWhilePlaying')}</span></div>
                <Toggle checked={s.notifications.invitesWhilePlaying} label={t('settings.invitesWhilePlaying')} onchange={(v) => set((x) => (x.notifications.invitesWhilePlaying = v))} />
              </div>
            {/if}
            <div class="item">
              <div class="text"><span class="name">{t('settings.friendOnServerScope')}</span><span class="desc">{t('settings.friendOnServerScopeHint')}</span></div>
              <Segmented
                value={s.notifications.friendOnServerScope}
                label={t('settings.friendOnServerScope')}
                options={[{ value: 'active', label: t('settings.scopeActive') }, { value: 'all', label: t('settings.scopeAll') }]}
                onchange={(v) => set((x) => (x.notifications.friendOnServerScope = v as 'active' | 'all'))} />
            </div>
          </section>
          <section class="group wide">
            {@render groupHead(t('settings.notificationTypes'))}
            <div class="table-wrap"><NotificationTypeTable /></div>
          </section>
        </div>
      {:else if section === 'privacy'}
        <div class="layout">
          <section class="group">
            {@render groupHead(t('settings.groups.visibility'), t('settings.groups.visibilityHint'))}
            <div class="item">
              <div class="text"><span class="name">{t('settings.showOnline')}</span><span class="desc">{t('settings.showOnlineHint')}</span></div>
              <Toggle checked={s.social.showOnline} label={t('settings.showOnline')} onchange={(v) => set((x) => (x.social.showOnline = v))} />
            </div>
            <div class="item">
              <div class="text"><span class="name">{t('settings.allowJoin')}</span><span class="desc">{t('settings.allowJoinHint')}</span></div>
              <Toggle checked={s.social.allowJoin} label={t('settings.allowJoin')} onchange={(v) => set((x) => (x.social.allowJoin = v))} />
            </div>
            <div class="item">
              <div class="text"><span class="name">{t('settings.streamerMode')}</span><span class="desc">{t('settings.streamerModeHint')}</span></div>
              <Toggle checked={s.integrations.streamerMode} label={t('settings.streamerMode')} onchange={(v) => set((x) => (x.integrations.streamerMode = v))} />
            </div>
          </section>
          <section class="group">
            {@render groupHead(t('settings.privacy.service'))}
            <p class="desc service-text">{t('settings.privacy.serviceText')}</p>
            <div class="item danger-zone">
              <div class="text"><span class="name">{t('settings.privacy.deleteTitle')}</span><span class="desc">{t('settings.privacy.deleteHint')}</span></div>
              <button class="btn btn-danger sm" onclick={deleteOnline}><Icon name="trash" size={13} />{t('settings.privacy.deleteConfirm')}</button>
            </div>
          </section>
          <section class="group">
            {@render groupHead(t('settings.privacy.blockedTitle'), t('settings.privacy.blockedHint'))}
            {#if !app.social.available}
              <p class="empty">{app.activeAccount?.type === 'microsoft' ? t('friends.unavailable') : t('service.notSignedIn')}</p>
            {:else if app.blocked === null}
              <p class="empty">{t('settings.privacy.blockedLoading')}</p>
            {:else if app.blocked.length === 0}
              <p class="empty">{t('settings.privacy.blockedEmpty')}</p>
            {:else}
              {#each app.blocked as player (player.uuid)}
                <div class="item" in:fadeSlide={{ y: -4 }}>
                  <Head uuid={player.uuid} size={34} radius={6} dim />
                  <div class="text">
                    <span class="name truncate">{player.name}</span>
                    <span class="desc">{t('settings.privacy.blockedSince', { when: ago(player.created) })}</span>
                  </div>
                  <button class="btn btn-second sm" disabled={unblocking.includes(player.uuid)} aria-label={t('settings.privacy.unblockLabel', { name: player.name })} onclick={() => setBlocked(player, false)}>
                    {t('settings.privacy.unblock')}
                  </button>
                </div>
              {/each}
            {/if}
          </section>
          <section class="group flush">
            {@render groupHead(t('settings.devices.title'), t('settings.devices.hint'))}
            <DevicesCard />
          </section>
        </div>
      {:else if section === 'system'}
        <div class="layout">
          <section class="group wide">
            {@render groupHead(t('settings.groups.storage'), t('settings.storage.hint'))}
            {#if !storage}
              <div class="row loading"><span class="spinner dark"></span><span class="hint">{t('settings.storage.scanning')}</span></div>
            {:else}
              <div class="total"><span class="big">{bytes(storage.total)}</span><span class="hint">{t('settings.storage.total')}</span></div>
              <div class="bar" aria-hidden="true">
                {#each storageParts as p, i (p.label)}
                  <span style="width: {storage.total ? (p.size / storage.total) * 100 : 0}%; background: {storageColors[i]}"></span>
                {/each}
              </div>
              <div class="parts">
              {#each storageParts as p, i (p.label)}
                <div class="item compact part">
                  <span class="dot" style="background: {storageColors[i]}"></span>
                  <span class="name small truncate">{p.label}</span>
                  <span class="size">{bytes(p.size)}</span>
                  {#if p.id && p.action}
                    <button class="btn btn-flat sm" disabled={p.size === 0} onclick={() => clean(p.id!)}>{t(p.action)}</button>
                  {:else}
                    <span></span>
                  {/if}
                </div>
              {/each}
              </div>
            {/if}
          </section>
          {#if storage?.inactive?.length}
            <section class="group wide" in:fadeSlide={{ y: -4 }}>
              {@render groupHead(t('settings.storage.inactive'), t('settings.storage.inactiveHint'))}
              {#each storage.inactive as i (i.id)}
                <div class="item compact">
                  <span class="name small grow truncate">{i.name}</span>
                  <span class="hint">{inactiveSince(i)}</span>
                  <span class="size">{bytes(i.size)}</span>
                  <button class="btn btn-flat sm" onclick={() => app.navigate({ page: 'instance', id: i.id })}>{t('common.open')}</button>
                  <button class="btn btn-danger sm" onclick={() => removeInactive(i.id, i.name)}><Icon name="trash" size={13} />{t('common.delete')}</button>
                </div>
              {/each}
            </section>
          {/if}
          {#if storage && storage.instances.length}
            <section class="group">
              {@render groupHead(t('settings.storage.perInstance'))}
              {#each storage.instances as i (i.id)}
                <div class="item compact">
                  <span class="name small grow truncate">{i.name}</span>
                  <span class="hint">{t('instance.overview.sizeParts', { worlds: bytes(i.worlds), mods: bytes(i.mods), rest: bytes(i.rest) })}</span>
                </div>
              {/each}
            </section>
          {/if}
          <section class="group" class:wide={!storage?.instances.length}>
            {@render groupHead(t('settings.groups.selfTest'), t('settings.diagnostics.hint'))}
            <div class="actions">
              <button class="btn btn-second" disabled={diagnosing} onclick={runDiagnostics}>
                {#if diagnosing}<span class="spinner"></span>{:else}<Icon name="wrench" size={14} />{/if}{t('settings.diagnostics.run')}
              </button>
              {#if diagnostics}<button class="btn btn-flat" onclick={copyReport}><Icon name="copy" size={14} />{t('settings.diagnostics.copy')}</button>{/if}
            </div>
            {#if diagnostics}
              {#each diagnosticAreas as area (area)}
                {@const items = diagnostics.filter((d) => d.area === area)}
                {#if items.length}
                  <h3 class="area" in:fadeSlide={{ y: -4 }}>{t(`diagnostics.areas.${area}`)}</h3>
                  {#each items as d, i (i)}
                    <div class="diag {d.status}" in:fadeSlide={{ y: -4 }}>
                      <span class="d-icon"><Icon name={d.status === 'ok' ? 'check' : 'warning'} size={13} /></span>
                      <span class="col-text">
                        <span class="name small">{tr(d.title)}</span>
                        {#if d.detail}<span class="desc">{tr(d.detail)}</span>{/if}
                        {#if d.solution}<span class="solution">{tr(d.solution)}</span>{/if}
                      </span>
                    </div>
                  {/each}
                {/if}
              {/each}
            {/if}
          </section>
        </div>
      {:else if section === 'admin'}
        <AdminPanel />
      {/if}
      </div>
      {/key}
    </div>
  </div>
{/if}

<style>
  .page {
    height: 100%;
    padding: 24px 32px 0;
    display: flex;
    flex-direction: column;
    gap: 14px;
    min-height: 0;
  }
  .head {
    display: flex;
    align-items: center;
    gap: 12px;
  }
  h1 {
    font-family: var(--display);
    font-size: 40px;
    font-weight: 700;
    line-height: 0.95;
    letter-spacing: 0.01em;
    text-transform: uppercase;
    color: var(--text-strong);
  }

  /* Tabs wie in der Instanz-Ansicht: schmale Großbuchstaben, gleitender Unterstrich */
  .tabs {
    position: relative;
    flex-shrink: 0;
    height: 40px;
    display: flex;
    gap: 22px;
    border-bottom: 1px solid var(--line);
    overflow-x: auto;
    overflow-y: hidden;
    scrollbar-width: none;
  }
  .tabs::-webkit-scrollbar {
    display: none;
  }
  .tab {
    position: relative;
    flex-shrink: 0;
    height: 40px;
    padding: 0;
    border: 0;
    background: transparent;
    cursor: pointer;
    font-family: var(--display);
    font-size: 15px;
    font-weight: 600;
    letter-spacing: 0.08em;
    text-transform: uppercase;
    white-space: nowrap;
    color: var(--muted-2);
    transition: color 0.2s ease;
  }
  .tab:hover {
    color: var(--text-2);
  }
  .tab[aria-current='page'] {
    color: var(--text-strong);
  }
  .indicator {
    position: absolute;
    left: 0;
    bottom: 0;
    height: 2px;
    border-radius: 2px;
    background: var(--text-strong);
    pointer-events: none;
  }
  .indicator.ready {
    transition: transform 0.28s var(--ease-out), width 0.28s var(--ease-out);
  }

  .scroll {
    flex-grow: 1;
    min-height: 0;
    overflow-y: auto;
    margin: 0 -12px;
    padding: 4px 12px 40px;
  }
  .body {
    display: flex;
    flex-direction: column;
    gap: 16px;
  }
  /* Feste Zeilen mit je zwei Bereichen: beide gleich hoch und auf einer Linie. Breite Bereiche gehen über beide Spalten. */
  .layout {
    display: grid;
    grid-template-columns: minmax(0, 1fr) minmax(0, 1fr);
    gap: 16px;
    align-items: stretch;
  }
  .wide {
    grid-column: 1 / -1;
  }
  @media (max-width: 1100px) {
    .layout {
      grid-template-columns: minmax(0, 1fr);
    }
  }

  /* Bereich: dunkle Glasfläche mit Überschrift */
  .group {
    padding: 16px 20px 6px;
    border-radius: var(--radius-l);
    background: var(--glass);
    border: 1px solid var(--line);
    display: flex;
    flex-direction: column;
    min-width: 0;
  }
  .group-head {
    padding-bottom: 6px;
    display: flex;
    flex-direction: column;
    gap: 4px;
  }
  .group-head h2 {
    font-family: var(--display);
    font-size: 16px;
    font-weight: 700;
    line-height: 1.1;
    letter-spacing: 0.08em;
    text-transform: uppercase;
    color: var(--text-strong);
  }
  .group-head p {
    font-size: 12.5px;
    line-height: 1.45;
    color: var(--muted-2);
  }
  /* Geräte bringen ihre eigene Liste mit: ohne zweiten Rahmen */
  .group.flush :global(.card) {
    padding: 0;
    border: 0;
    background: transparent;
  }

  .item {
    min-height: 58px;
    padding: 12px 0;
    border-top: 1px solid var(--line);
    display: flex;
    align-items: center;
    gap: 16px;
  }
  .group-head + .item {
    border-top: 0;
  }
  .item.column {
    flex-direction: column;
    align-items: stretch;
  }
  .item.compact {
    min-height: 44px;
    padding: 8px 0;
  }
  .item.sub {
    padding-left: 18px;
    box-shadow: inset 2px 0 0 var(--line-2);
  }
  .text {
    flex-grow: 1;
    min-width: 0;
    display: flex;
    flex-direction: column;
    gap: 3px;
  }
  .name {
    font-size: 14px;
    font-weight: 600;
    color: var(--text);
  }
  .name.small {
    font-size: 13px;
    font-weight: 500;
  }
  .desc {
    font-size: 12.5px;
    color: var(--muted-2);
    line-height: 1.45;
  }
  .empty {
    padding: 10px 0 16px;
    font-size: 12.5px;
    color: var(--muted-2);
  }
  .service-text {
    padding: 4px 0 14px;
    line-height: 1.55;
  }
  .danger-zone .name {
    color: var(--red);
  }
  .field.small {
    width: 90px;
    height: 36px;
  }
  .sync-grid {
    display: grid;
    grid-template-columns: repeat(auto-fill, minmax(190px, 1fr));
    gap: 8px 16px;
    margin-top: 6px;
  }
  .table-wrap {
    padding: 4px 0 12px;
  }
  .actions {
    display: flex;
    gap: 8px;
    padding: 6px 0 14px;
  }
  .loading {
    padding: 8px 0;
  }

  /* Akzentfarben */
  .presets {
    display: grid;
    grid-template-columns: repeat(auto-fill, minmax(150px, 1fr));
    gap: 12px;
    padding: 8px 0 16px;
  }
  .preset {
    padding: 0;
    border: 0;
    background: transparent;
    display: flex;
    flex-direction: column;
    gap: 8px;
    align-items: stretch;
    cursor: pointer;
    color: var(--muted);
    font-size: 13px;
    font-weight: 600;
    text-align: left;
  }
  .preset .swatch {
    position: relative;
    aspect-ratio: 16 / 8;
    border-radius: var(--radius-m);
    box-shadow: inset 0 0 0 1px var(--line);
    transition: box-shadow var(--dur-fast) ease, transform var(--dur-med) var(--ease-out);
  }
  .preset:hover .swatch {
    transform: translateY(-2px);
  }
  .preset.on .swatch {
    box-shadow: 0 0 0 2px var(--bg), 0 0 0 4px var(--text-strong);
  }
  .preset:hover,
  .preset.on {
    color: var(--text-strong);
  }
  .preset-name {
    padding: 0 2px;
  }
  .tick {
    position: absolute;
    left: 8px;
    bottom: 8px;
    width: 22px;
    height: 22px;
    border-radius: 11px;
    background: var(--text-strong);
    color: #0d0d0f;
    display: flex;
    align-items: center;
    justify-content: center;
  }
  .preset-wrap {
    position: relative;
    display: flex;
    flex-direction: column;
  }
  .preset-remove {
    position: absolute;
    top: 6px;
    right: 6px;
    width: 22px;
    height: 22px;
    padding: 0;
    border: 0;
    border-radius: 11px;
    background: rgba(0, 0, 0, 0.6);
    color: #fff;
    display: flex;
    align-items: center;
    justify-content: center;
    cursor: pointer;
    opacity: 0;
    transition: opacity 0.15s ease;
  }
  .preset-wrap:hover .preset-remove,
  .preset-remove:focus-visible {
    opacity: 1;
  }
  .add-swatch {
    display: flex;
    align-items: center;
    justify-content: center;
    background: transparent;
    color: var(--muted);
    box-shadow: none !important;
    outline: 1.5px dashed var(--line-2);
    outline-offset: -1.5px;
  }
  .preset.add:hover .add-swatch {
    color: var(--text-strong);
    outline-color: rgba(255, 255, 255, 0.3);
  }
  .custom {
    display: flex;
    flex-direction: column;
  }
  /* Kartenvorschau: dieselben Maße wie die Karten im Mods-Tab (150 bis 560 px breit), rechts weich abgeschnitten */
  .card-preview {
    margin-top: 6px;
    padding: 14px;
    border-radius: var(--radius-m);
    border: 1px solid var(--line);
    background: var(--bg);
    display: flex;
    gap: 14px;
    overflow: hidden;
    mask-image: linear-gradient(90deg, #000 85%, transparent);
    pointer-events: none;
  }
  .mock-card {
    flex: none;
    width: calc(150px + var(--k) * 410px);
    padding: 10px;
    border-radius: 12px;
    background: var(--panel);
    display: flex;
    flex-direction: column;
    gap: 10px;
    transition: width var(--dur-fast) ease;
  }
  .mock-card.off {
    opacity: 0.55;
  }
  .mock-thumb {
    aspect-ratio: 16 / 9;
    border-radius: 8px;
    background: var(--field);
    display: flex;
    align-items: center;
    justify-content: center;
  }
  .mock-icon {
    height: calc(100% - 36px);
    aspect-ratio: 1 / 1;
    border-radius: 18px;
    background: var(--accent-soft-strong);
    color: var(--accent-text);
    display: flex;
    align-items: center;
    justify-content: center;
  }
  .mock-meta {
    min-width: 0;
    display: flex;
    flex-direction: column;
    gap: 2px;
    padding: 0 2px;
  }
  .mock-name {
    font-size: calc(13px + var(--k) * 5px);
    font-weight: 600;
    color: var(--text-strong);
  }
  .mock-sub {
    font-size: 12px;
    color: var(--muted-2);
  }
  .mock-actions {
    min-height: 30px;
    padding: 0 2px;
    display: flex;
    align-items: center;
    gap: 6px;
  }
  .mock-btn {
    width: 28px;
    height: 28px;
    border-radius: var(--radius-s);
    color: var(--muted);
    display: flex;
    align-items: center;
    justify-content: center;
  }
  @media (prefers-reduced-motion: reduce) {
    .mock-card {
      transition: none;
    }
  }
  /* Kartengröße: klein und groß als Kästchen links und rechts vom Regler */
  .card-sizer {
    width: 220px;
    flex-shrink: 0;
    display: flex;
    align-items: center;
    gap: 10px;
    color: var(--muted);
  }
  .card-sizer i {
    display: block;
    flex-shrink: 0;
    border: 1.5px solid currentColor;
    border-radius: 2px;
  }
  .card-sizer i.a {
    width: 8px;
    height: 8px;
  }
  .card-sizer i.b {
    width: 14px;
    height: 14px;
  }
  .card-sizer input {
    flex: 1;
    min-width: 0;
    accent-color: var(--accent-light);
  }
  .logo-choice {
    display: flex;
    align-items: center;
    gap: 6px;
    flex-shrink: 0;
  }
  .logo-option {
    height: 38px;
    padding: 0 12px 0 8px;
    border: 0;
    border-radius: var(--radius-m);
    background: var(--panel-2);
    color: var(--text-2);
    font-size: 13px;
    font-weight: 600;
    display: flex;
    align-items: center;
    gap: 8px;
    cursor: pointer;
    transition:
      background var(--dur-fast) ease,
      box-shadow var(--dur-fast) ease;
  }
  .logo-option:hover {
    background: var(--panel-3);
  }
  .logo-option.on {
    color: var(--text-strong);
    box-shadow: inset 0 0 0 1.5px var(--accent-ring);
    background: var(--accent-soft);
  }
  .logo-option img {
    width: 22px;
    height: 22px;
  }
  .logo-option img.white {
    filter: brightness(0) invert(1);
  }
  /* Logo in eigener Farbe: die Form als Maske, gefüllt mit der gewählten Farbe (wie in der Titelleiste) */
  .logo-mask {
    width: 22px;
    height: 22px;
    flex-shrink: 0;
    -webkit-mask: url('/img/logo.svg') center / contain no-repeat;
    mask: url('/img/logo.svg') center / contain no-repeat;
  }
  .warn {
    display: flex;
    gap: 8px;
    padding: 0 0 14px;
    font-size: 12.5px;
    color: var(--yellow);
  }

  /* Vorschau: verkleinerter Launcher mit Titelleiste und Bühne in der gewählten Akzentfarbe */
  .sample {
    margin: 8px 0 16px;
    border-radius: var(--radius-m);
    overflow: hidden;
    border: 1px solid var(--line);
    background: var(--bg);
  }
  .mock-bar {
    height: 34px;
    padding: 0 12px;
    display: flex;
    align-items: center;
    gap: 14px;
    background: rgba(0, 0, 0, 0.35);
  }
  .mock-logo {
    width: 14px;
    height: 14px;
    border-radius: 4px;
    background: var(--accent);
  }
  .mock-nav {
    height: 100%;
    display: flex;
    gap: 14px;
    font-family: var(--display);
    font-size: 11.5px;
    font-weight: 600;
    letter-spacing: 0.07em;
    text-transform: uppercase;
    color: var(--muted);
  }
  .mock-nav span {
    display: flex;
    align-items: center;
  }
  .mock-nav span.on {
    color: var(--text-strong);
    box-shadow: inset 0 -2px 0 var(--text-strong);
  }
  .mock-dot {
    width: 18px;
    height: 18px;
    border-radius: 9px;
    background: var(--accent-soft-strong);
  }
  .mock-stage {
    padding: 22px 20px 20px;
    display: flex;
    flex-direction: column;
    gap: 10px;
    background:
      radial-gradient(120% 90% at 85% 0%, color-mix(in srgb, var(--accent-from) 28%, transparent), transparent 60%),
      linear-gradient(180deg, #15161a, var(--bg));
  }
  .eyebrow {
    font-size: 12px;
  }
  .mock-title {
    font-family: var(--display);
    font-size: 34px;
    font-weight: 700;
    line-height: 0.95;
    text-transform: uppercase;
    color: var(--text-strong);
  }
  .mock-row {
    margin-top: 6px;
    display: flex;
    align-items: center;
    gap: 12px;
  }
  .mock-row .btn {
    pointer-events: none;
  }
  .mock-progress {
    height: 6px;
    margin-top: 4px;
    border-radius: 3px;
    background: var(--line-2);
    overflow: hidden;
  }
  .mock-progress span {
    display: block;
    width: 62%;
    height: 100%;
    background: var(--accent);
  }

  /* Updates */
  .version {
    padding: 2px 0 12px;
    display: flex;
    align-items: center;
    gap: 12px;
  }
  .version-number {
    font-family: var(--display);
    font-size: 34px;
    font-weight: 700;
    line-height: 1;
    color: var(--text-strong);
  }

  /* Speicher */
  .total {
    display: flex;
    align-items: baseline;
    gap: 10px;
  }
  .big {
    font-family: var(--display);
    font-size: 34px;
    font-weight: 700;
    line-height: 1;
    color: var(--text-strong);
  }
  .bar {
    height: 8px;
    margin: 12px 0 10px;
    border-radius: 4px;
    overflow: hidden;
    display: flex;
    gap: 2px;
    background: var(--line);
  }
  .dot {
    width: 8px;
    height: 8px;
    border-radius: 2px;
    flex-shrink: 0;
  }
  .size {
    font-family: var(--mono);
    font-size: 12px;
    color: var(--muted);
  }
  /* Größe und Aufräumen stehen in festen Spalten untereinander */
  .part {
    display: grid;
    grid-template-columns: 8px minmax(0, 1fr) 72px 210px;
    gap: 12px;
  }
  .part .size {
    text-align: right;
  }
  /* Speicherbereiche in zwei Spalten, damit der breite Bereich nicht nur eine lange Liste ist */
  .parts {
    display: grid;
    grid-template-columns: minmax(0, 1fr) minmax(0, 1fr);
    column-gap: 40px;
  }
  @media (max-width: 1100px) {
    .parts {
      grid-template-columns: minmax(0, 1fr);
    }
  }
  .part .btn {
    justify-self: end;
  }

  /* Diagnose */
  .diag {
    padding: 10px 0;
    border-top: 1px solid var(--line);
    display: flex;
    gap: 10px;
  }
  .area {
    margin-top: 6px;
    padding: 10px 0 6px;
    border-top: 1px solid var(--line);
    font-family: var(--display);
    font-size: 12px;
    font-weight: 600;
    letter-spacing: 0.1em;
    text-transform: uppercase;
    color: var(--muted);
  }
  .area + .diag {
    border-top: 0;
  }
  .col-text {
    flex-grow: 1;
    min-width: 0;
    display: flex;
    flex-direction: column;
    gap: 2px;
  }
  .d-icon {
    width: 22px;
    height: 22px;
    border-radius: 11px;
    display: flex;
    align-items: center;
    justify-content: center;
    background: var(--green-bg);
    color: var(--green);
    flex-shrink: 0;
  }
  .warning .d-icon {
    background: rgba(242, 198, 107, 0.15);
    color: var(--yellow);
  }
  .error .d-icon {
    background: var(--red-soft);
    color: var(--red);
  }
  .solution {
    font-size: 12.5px;
    color: var(--accent-text);
  }
</style>
