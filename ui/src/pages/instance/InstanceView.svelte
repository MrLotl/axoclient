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
  import PageHeader from '../../lib/components/PageHeader.svelte';
  import Tabs from '../../lib/components/Tabs.svelte';
  import Overview from './Overview.svelte';
  import ContentTab from './ContentTab.svelte';
  import WorldsTab from './WorldsTab.svelte';
  import ServersTab from './ServersTab.svelte';
  import SettingsTab from './SettingsTab.svelte';
  import type { InstanceDetails } from '../../lib/types';
  import { fadeOnly, DUR } from '../../lib/util/motion';

  let { id }: { id: string } = $props();

  let details = $state<InstanceDetails | null>(null);
  const s = $derived(details?.summary ?? app.instances.find((i) => i.id === id));
  let counts = $state<Record<string, number | null>>({ mods: null, packs: null, shaders: null, servers: null, shots: null });
  let tab = $state(app.route.tab ?? 'overview');
  function selectTab(next: string) {
    if (next === tab) {
      return;
    }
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
    { id: 'settings', label: t('instance.tabs.settings'), count: null }
  ].filter((x) => !x.hidden));


  const shared = $derived(app.packs.find((p) => p.instanceId === id));
</script>

<div class="page">
  {#if s}
    <PageHeader title={s.name} large crumb={t('app.nav.instances')} oncrumb={() => app.navigate({ page: 'instances' })}>
      {#snippet tile()}
        <ImageBox
          url={s!.hasIcon ? `${s!.iconUrl}&r=${imageVersion}` : null}
          name={s!.name}
          width={72}
          radius={10}
          editable
          removable={s!.hasIcon}
          cropTitle={t('instance.settings.icon')}
          editLabel={t('instance.editIcon')}
          removeLabel={t('instance.removeIcon')}
          onchange={(b64) => saveImage(false, b64)} />
      {/snippet}
      {#snippet sub()}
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
      {/snippet}
      {#snippet actions()}
        <button class="icon-btn md" aria-label={t('instance.share')} title={t('instance.share')} onclick={() => (app.dialog = { kind: 'share', data: { mode: 'instance', instanceId: id } })}>
          <Icon name="send" size={16} />
        </button>
        <div class="backdrop-area">
          <button
            class="icon-btn md"
            class:open={backdropOpen}
            aria-label={t('backdrop.change')}
            title={t('backdrop.change')}
            aria-haspopup="dialog"
            aria-expanded={backdropOpen}
            onclick={() => (backdropOpen = !backdropOpen)}>
            <Icon name="image" size={16} />
          </button>
          {#if backdropOpen}
            <BackdropPicker
              source={s!}
              onclose={() => (backdropOpen = false)}
              onpick={async (gradientOnly, panoramaView) => {
                await call('instances.setBackdrop', { id, gradientOnly, panoramaView });
                await backdropChanged();
              }}
              onimage={async (base64) => {
                await call('instances.setImage', { id, banner: true, base64, fileRef: null });
                await backdropChanged();
              }} />
          {/if}
        </div>
        <button class="icon-btn md" aria-label={t('instance.openFolder')} title={t('instance.openFolder')} onclick={() => call('shell.openFolder', { kind: 'instance', id })}>
          <Icon name="folder" size={16} />
        </button>
        <div style="width: 190px"><PlayButton instanceId={id} height={44} /></div>
      {/snippet}
    </PageHeader>

    <Tabs value={tab} label={t('instance.areas')} tabs={tabs.map((x) => ({ value: x.id, label: x.label, count: x.count }))} onchange={selectTab} />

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
      {:else if tab === 'settings'}
        {#key details.instance.id + ':' + settingsVersion}<SettingsTab {details} onsaved={async () => { await load(); settingsVersion++; }} onrefresh={load} />{/key}
      {/if}
    </div>
    {/key}
    {:else if slow}
      <div class="loading">
        <p class="slow">{t('instance.loadingSlow')}</p>
        <div class="row" style="gap: 8px">
          <button class="btn btn-secondary" onclick={() => app.back()}>{t('common.back')}</button>
          <button class="btn btn-secondary" onclick={() => { slow = false; load(); }}>{t('pipeline.action.retry')}</button>
        </div>
      </div>
    {/if}
  {:else if slow}
    <div class="loading">
      <p class="slow">{t('instance.loadingSlow')}</p>
      <div class="row" style="gap: 8px">
        <button class="btn btn-secondary" onclick={() => app.back()}>{t('common.back')}</button>
        <button class="btn btn-secondary" onclick={() => { slow = false; load(); }}>{t('pipeline.action.retry')}</button>
      </div>
    </div>
  {:else}
    <div class="skel" aria-busy="true" aria-label={t('common.loading')}>
      <div class="skel-head">
        <span class="skeleton" style="width: 72px; height: 72px; border-radius: 10px"></span>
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
  .backdrop-area {
    position: relative;
  }
  .backdrop-area .icon-btn.open {
    background: rgba(255, 255, 255, 0.22);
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
