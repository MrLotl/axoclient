<script lang="ts">
  import { onMount } from 'svelte';
  import { app } from '../../lib/stores/app.svelte';
  import { call, on } from '../../lib/bridge/bridge';
  import { t } from '../../lib/i18n';
  import Icon from '../../lib/components/Icon.svelte';
  import BackdropPicker from '../../lib/components/BackdropPicker.svelte';
  import PlayButton from '../../lib/components/PlayButton.svelte';
  import { versionLabel } from '../../lib/util/format';
  import ImageBox from '../../lib/components/ImageBox.svelte';
  import Overview from './Overview.svelte';
  import ContentTab from './ContentTab.svelte';
  import WorldsTab from './WorldsTab.svelte';
  import ServersTab from './ServersTab.svelte';
  import SettingsTab from './SettingsTab.svelte';
  import ConfigTab from './ConfigTab.svelte';
  import type { InstanceDetails } from '../../lib/types';
  import { fadeOnly, DUR } from '../../lib/util/motion';

  let { id }: { id: string } = $props();

  let details = $state<InstanceDetails | null>(null);
  const s = $derived(details?.summary ?? app.instances.find((i) => i.id === id));
  let counts = $state<Record<string, number | null>>({ mods: null, packs: null, shaders: null, servers: null, shots: null });
  let tab = $state(app.route.tab ?? 'overview');
  let dir = $state(0);
  function selectTab(next: string) {
    if (next === tab) {
      return;
    }
    const ids = tabs.map((x) => x.id);
    dir = Math.sign(ids.indexOf(next) - ids.indexOf(tab));
    tab = next;
  }

  let slow = $state(false);
  let settingsVersion = $state(0);

  async function countOf(type: string, data: object): Promise<number | null> {
    try {
      const list = await call<{ source?: string }[]>(type, data);
      return list.filter((x) => x.source !== 'axoclient').length;
    } catch {
      return null;
    }
  }

  function applyCounts([mods, packs, shaders, servers]: (number | null)[]) {
    counts = { ...counts, mods, packs, shaders, servers };
  }

  async function load() {
    const timer = details ? undefined : setTimeout(() => (slow = true), 15000);
    const countsTask = Promise.all([
      countOf('content.list', { id, type: 'mod' }),
      countOf('content.list', { id, type: 'resourcePack' }),
      countOf('content.list', { id, type: 'shaderPack' }),
      countOf('serverlist.list', { id })
    ]);
    let next: InstanceDetails;
    try {
      next = await call<InstanceDetails>('instances.get', { id });
    } catch (e) {
      app.error(e);
      app.navigate({ page: 'instances' });
      return;
    } finally {
      clearTimeout(timer);
    }
    const early = await Promise.race([countsTask, new Promise<null>((resolve) => setTimeout(() => resolve(null), 250))]);
    details = next;
    slow = false;
    if (early) {
      applyCounts(early);
    } else {
      void countsTask.then(applyCounts);
    }
  }

  let imageVersion = $state(0);
  let backdropOpen = $state(false);

  async function backdropChanged() {
    imageVersion++;
    backdropOpen = false;
    await app.refreshInstances();
    await load();
    app.toast(t('backdrop.saved'), 'success');
  }

  async function saveImage(banner: boolean, base64: string | null) {
    try {
      await call('instances.setImage', { id, banner, base64, fileRef: null });
      imageVersion++;
      await load();
    } catch (e) {
      app.error(e);
    }
  }

  onMount(() => {
    load();
    const offs = [
      on('instances.changed', load),
      on<{ instanceId: string }>('content.changed', (d) => d.instanceId === id && load())
    ];
    return () => offs.forEach((o) => o());
  });

  const tabs = $derived([
    { id: 'overview', label: t('instance.tabs.overview'), count: null },
    { id: 'mods', label: t('instance.tabs.mods'), count: counts.mods ?? null, hidden: (details?.instance.loader.type ?? s?.loader) === 'vanilla' },
    { id: 'packs', label: t('instance.tabs.packs'), count: counts.packs ?? null },
    { id: 'shaders', label: t('instance.tabs.shaders'), count: counts.shaders ?? null },
    { id: 'worlds', label: t('instance.tabs.worlds'), count: details?.worlds ?? null },
    { id: 'servers', label: t('instance.tabs.servers'), count: counts.servers ?? null },
    { id: 'configs', label: t('instance.tabs.configs'), count: null, hidden: (details?.instance.loader.type ?? s?.loader) === 'vanilla' },
    { id: 'settings', label: t('instance.tabs.settings'), count: null }
  ].filter((x) => !x.hidden));

  let tabsNav: HTMLElement | undefined = $state();
  let indicator = $state<{ left: number; width: number } | null>(null);
  let indicatorReady = $state(false);
  function measureIndicator() {
    const active = tabsNav?.querySelector<HTMLElement>('[aria-current="page"]');
    indicator = active ? { left: active.offsetLeft + 10, width: active.offsetWidth - 20 } : null;
  }
  $effect(() => {
    void tab;
    void tabs;
    if (!tabsNav) {
      return;
    }
    measureIndicator();
    requestAnimationFrame(() => (indicatorReady = true));
    const ro = new ResizeObserver(measureIndicator);
    ro.observe(tabsNav);
    for (const el of tabsNav.children) ro.observe(el);
    return () => ro.disconnect();
  });

  const shared = $derived(app.packs.find((p) => p.instanceId === id));
</script>

<div class="page">
  {#if s}
    <header class="ihead">
      <div class="irow">
        <span class="icon">
          <ImageBox
            url={s.hasIcon ? `${s.iconUrl}&r=${imageVersion}` : null}
            name={s.name}
            width={92}
            radius={12}
            editable
            removable={s.hasIcon}
            cropTitle={t('instance.settings.icon')}
            editLabel={t('instance.editIcon')}
            removeLabel={t('instance.removeIcon')}
            onchange={(b64) => saveImage(false, b64)} />
        </span>
        <div class="titles">
          <h1 class="truncate">{s.name}</h1>
          <div class="chips">
            <span class="glass">{versionLabel(s.minecraftVersion, s.loader)}</span>
            {#if s.modCount > 0}<span class="glass">{t('instances.mods', { count: s.modCount })}</span>{/if}
            {#if details?.instance.origin.type === 'modpack' && details.instance.origin.versionName}
              <span class="glass">{t('instance.modpackVersion', { version: details.instance.origin.versionName })}</span>
            {/if}
            {#if shared}
              <button class="glass shared" onclick={() => (app.dialog = { kind: 'packs' })} title={t('packs.title')}>
                <Icon name="refresh" size={11} />{shared.pack.role === 'owner' ? t('packs.chipOwner', { revision: shared.pack.revision }) : t('packs.chipFrom', { name: shared.pack.owner.name, revision: shared.installed })}
              </button>
            {/if}
            {#if s.modLock && s.modLock !== 'off'}
              <span class="glass lock" title={t(`modLock.levels.${s.modLock}.text`)}>
                <Icon name="lock" size={11} />{t(`modLock.levels.${s.modLock}.name`)}
              </span>
            {/if}
          </div>
        </div>
        <button class="hero-btn" aria-label={t('instance.share')} title={t('instance.share')} onclick={() => (app.dialog = { kind: 'share', data: { mode: 'instance', instanceId: id } })}>
          <Icon name="send" size={18} stroke={1.6} />
        </button>
        <div class="backdrop-area">
          <button
            class="hero-btn"
            class:open={backdropOpen}
            aria-label={t('backdrop.change')}
            title={t('backdrop.change')}
            aria-haspopup="dialog"
            aria-expanded={backdropOpen}
            onclick={() => (backdropOpen = !backdropOpen)}>
            <Icon name="image" size={18} stroke={1.6} />
          </button>
          {#if backdropOpen}
            <BackdropPicker instance={s} onclose={() => (backdropOpen = false)} onchanged={backdropChanged} />
          {/if}
        </div>
        <button class="hero-btn" aria-label={t('instance.openFolder')} title={t('instance.openFolder')} onclick={() => call('shell.openFolder', { kind: 'instance', id })}>
          <Icon name="folder" size={18} stroke={1.6} />
        </button>
        <div style="width: 200px"><PlayButton instanceId={id} height={50} /></div>
      </div>
    </header>

    <nav class="tabs" aria-label={t('instance.areas')} bind:this={tabsNav}>
      {#if indicator}
        <span class="indicator" class:ready={indicatorReady} style="transform: translateX({indicator.left}px); width: {indicator.width}px"></span>
      {/if}
      {#each tabs as tb (tb.id)}
        <button class="tab" aria-current={tab === tb.id ? 'page' : undefined} onclick={() => selectTab(tb.id)}>
          {tb.label}
          {#if tb.count !== null}<span class="count" in:fadeOnly={{ duration: DUR.slow }}>{tb.count}</span>{/if}
        </button>
      {/each}
    </nav>

    {#if details}
    {#key tab}
    <div class="tab-body" in:fadeOnly={{ duration: 150 }}>
      {#if tab === 'overview'}
        <Overview {details} />
      {:else if tab === 'mods'}
        <ContentTab instance={details.instance} type="mod" bind:count={counts.mods} />
      {:else if tab === 'packs'}
        <ContentTab instance={details.instance} type="resourcePack" bind:count={counts.packs} />
      {:else if tab === 'shaders'}
        <ContentTab instance={details.instance} type="shaderPack" bind:count={counts.shaders} />
      {:else if tab === 'worlds'}
        <WorldsTab instanceId={id} instance={details.instance} />
      {:else if tab === 'servers'}
        <ServersTab instanceId={id} bind:count={counts.servers} />
      {:else if tab === 'configs'}
        <ConfigTab instanceId={id} />
      {:else if tab === 'settings'}
        {#key details.instance.id + ':' + settingsVersion}<SettingsTab {details} onsaved={async () => { await load(); settingsVersion++; }} onrefresh={load} />{/key}
      {/if}
    </div>
    {/key}
    {:else if slow}
      <div class="loading">
        <p class="slow">{t('instance.loadingSlow')}</p>
        <div class="row" style="gap: 8px">
          <button class="btn btn-ghost" onclick={() => app.back()}>{t('common.back')}</button>
          <button class="btn btn-second" onclick={() => { slow = false; load(); }}>{t('pipeline.action.retry')}</button>
        </div>
      </div>
    {/if}
  {:else if slow}
    <div class="loading">
      <p class="slow">{t('instance.loadingSlow')}</p>
      <div class="row" style="gap: 8px">
        <button class="btn btn-ghost" onclick={() => app.back()}>{t('common.back')}</button>
        <button class="btn btn-second" onclick={() => { slow = false; load(); }}>{t('pipeline.action.retry')}</button>
      </div>
    </div>
  {:else}
    <div class="skel" aria-busy="true" aria-label={t('common.loading')}>
      <div class="skel-head">
        <span class="skeleton" style="width: 92px; height: 92px; border-radius: 12px"></span>
        <div class="skel-titles">
          <span class="skeleton" style="width: 320px; height: 44px; border-radius: 8px"></span>
          <span class="skeleton" style="width: 150px; height: 24px; border-radius: var(--radius-s)"></span>
        </div>
      </div>
      <div class="skel-tabs">
        {#each [96, 50, 106, 70, 64, 62, 118] as w, i (i)}<div class="skeleton" style="width: {w}px; height: 14px; border-radius: 5px"></div>{/each}
      </div>
    </div>
  {/if}
</div>

<style>
  .page {
    height: 100%;
    padding: 8px 32px 20px;
    display: flex;
    flex-direction: column;
    gap: 16px;
    min-height: 0;
  }
  .ihead {
    position: relative;
    z-index: 2;
    flex-shrink: 0;
    padding-top: 12px;
  }
  .irow {
    display: flex;
    align-items: flex-end;
    gap: 14px;
  }
  .icon {
    flex-shrink: 0;
    border-radius: 12px;
    box-shadow: 0 10px 30px rgba(0, 0, 0, 0.5);
  }
  .backdrop-area {
    position: relative;
  }
  .hero-btn.open {
    background: rgba(255, 255, 255, 0.22);
  }
  h1 {
    text-shadow: 0 2px 24px rgba(0, 0, 0, 0.55);
  }
  .titles {
    flex-grow: 1;
    min-width: 0;
    display: flex;
    flex-direction: column;
    gap: 8px;
  }
  h1 {
    font-family: var(--display);
    font-size: 52px;
    font-weight: 700;
    line-height: 0.95;
    letter-spacing: 0em;
    text-transform: uppercase;
    color: var(--text-strong);
  }
  .chips {
    display: flex;
    gap: 8px;
  }
  .glass.shared {
    border: 0;
    display: flex;
    align-items: center;
    gap: 5px;
    cursor: pointer;
  }
  .glass.shared:hover {
    background: rgba(10, 11, 13, 0.8);
  }
  .glass.lock {
    display: flex;
    align-items: center;
    gap: 5px;
    cursor: help;
  }
  .hero-btn {
    width: 44px;
    height: 44px;
    padding: 0;
    border: 0;
    border-radius: var(--radius-m);
    background: rgba(255, 255, 255, 0.12);
    color: var(--text-strong);
    display: flex;
    align-items: center;
    justify-content: center;
    cursor: pointer;
    flex-shrink: 0;
  }
  .hero-btn:hover {
    background: rgba(255, 255, 255, 0.16);
  }
  .tabs {
    position: relative;
    flex-shrink: 0;
    height: 40px;
    display: flex;
    gap: 22px;
    border-bottom: 1px solid var(--line);
  }
  .tab {
    position: relative;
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
    display: flex;
    align-items: center;
    gap: 7px;
    color: var(--muted-2);
  }
  .tab:hover {
    color: var(--text-2);
  }
  .tab[aria-current='page'] {
    color: var(--text-strong);
  }
  .tab {
    transition: color 0.2s ease;
  }
  .indicator {
    position: absolute;
    left: 0;
    bottom: -1px;
    height: 2px;
    border-radius: 2px;
    background: var(--text-strong);
    pointer-events: none;
  }
  .indicator.ready {
    transition: transform 0.28s cubic-bezier(0.22, 1, 0.36, 1), width 0.28s cubic-bezier(0.22, 1, 0.36, 1);
  }
  .count {
    min-width: 18px;
    height: 18px;
    padding: 0 5px;
    border-radius: var(--radius-s);
    font-family: var(--mono);
    font-size: 10.5px;
    font-weight: 500;
    letter-spacing: 0;
    line-height: 18px;
    text-align: center;
    background: rgba(255, 255, 255, 0.07);
    color: var(--muted-2);
  }
  .tab[aria-current='page'] .count {
    background: rgba(255, 255, 255, 0.14);
    color: var(--text-strong);
  }
  .tab-body {
    flex-grow: 1;
    min-height: 0;
    display: flex;
    flex-direction: column;
  }
  .loading {
    flex-grow: 1;
    display: flex;
    flex-direction: column;
    align-items: center;
    justify-content: center;
    gap: 14px;
  }
  .skel {
    flex-grow: 1;
    min-height: 0;
    display: flex;
    flex-direction: column;
    gap: 16px;
  }
  .skel-head {
    padding-top: 12px;
    display: flex;
    align-items: flex-end;
    gap: 14px;
  }
  .skel-titles {
    display: flex;
    flex-direction: column;
    gap: 8px;
  }
  .skel-tabs {
    height: 40px;
    padding: 0;
    display: flex;
    align-items: center;
    gap: 22px;
    border-bottom: 1px solid var(--panel-3);
  }
  .slow {
    max-width: 360px;
    text-align: center;
    font-size: 13px;
    color: var(--muted);
  }
</style>
