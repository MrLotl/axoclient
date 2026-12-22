<script lang="ts">
  import { onMount } from 'svelte';
  import { app } from '../../lib/stores/app.svelte';
  import { call } from '../../lib/bridge/bridge';
  import { t } from '../../lib/i18n';
  import Icon from '../../lib/components/Icon.svelte';
  import Segmented from '../../lib/components/Segmented.svelte';
  import Select from '../../lib/components/Select.svelte';
  import Toggle from '../../lib/components/Toggle.svelte';
  import ProjectProfile from '../../lib/components/ProjectProfile.svelte';
  import ContentBrowser from '../instance/ContentBrowser.svelte';
  import ContentItems, { type ItemInfo } from '../../lib/components/ContentItems.svelte';
  import { cardSize } from '../../lib/stores/cardSize.svelte';
  import { bytes } from '../../lib/util/format';
  import { fadeSlide, DUR } from '../../lib/util/motion';
  import ConfigTab from '../instance/ConfigTab.svelte';
  import { PageSearch } from '../../lib/stores/pageSearch.svelte';
  import { pop } from '../../lib/util/motion';
  import type { ServerAddon, ServerAddonUpdate, ServerView } from '../../lib/types';

  // Gleicher Aufbau wie der Mods-Reiter einer Instanz: Installiert als Karten oder Liste, Entdecken mit dem ContentBrowser, Einstellungen im Editor.
  let {
    server,
    count = $bindable(null),
    dirty = $bindable(false),
    onchanged
  }: { server: ServerView; count?: number | null; dirty?: boolean; onchanged: () => void } = $props();

  const mods = $derived(server.software === 'fabric');
  const kind = $derived(mods ? 'mods' : 'plugins');
  const folder = $derived(mods ? 'mods' : 'plugins');

  type Mode = 'installed' | 'discover' | 'configs';
  type Sort = 'name' | 'size' | 'disabled' | 'updates';
  const SORTS: Sort[] = ['name', 'size', 'disabled', 'updates'];

  let mode = $state<Mode>('installed');
  let discovered = $state(false);
  let configured = $state(false);
  let updates = $state<ServerAddonUpdate[]>([]);
  let checking = $state(false);
  let updating = $state<string | null>(null);
  let installed = $state<ServerAddon[]>([]);
  let loaded = $state(false);
  let filter = $state('');
  let sort = $state<Sort>('name');
  let view = $state<'grid' | 'list'>(app.ui?.views.content ?? 'grid');
  let profile = $state<ServerAddon | null>(null);
  let toolbarSlot = $state<HTMLElement>();

  $effect.pre(() => {
    if (mode === 'discover') {
      discovered = true;
    } else if (mode === 'configs') {
      configured = true;
    }
  });

  const configSearch = new PageSearch({ label: () => t(`localServers.configs.title.${kind}`) });
  $effect(() => {
    if (mode === 'configs') {
      app.pageSearch = configSearch;
      return () => {
        if (app.pageSearch === configSearch) {
          app.pageSearch = null;
        }
      };
    }
  });

  const updateOf = $derived(new Map(updates.map((u) => [u.file, u])));
  // Ein Server ohne laufenden Prozess kann sofort aktualisiert werden, sonst hält er seine Dateien offen.
  const updateBusy = $derived(!!updating || server.stopping || !!app.jobFor('server.start', server.id));

  const size = $derived(cardSize.value);
  const collator = new Intl.Collator('de', { sensitivity: 'base', numeric: true });
  const disabledCount = $derived(installed.filter((a) => !a.enabled).length);
  const shown = $derived(
    installed
      .filter((a) => {
        const q = filter.trim().toLowerCase();
        return !q || a.name.toLowerCase().includes(q) || a.file.toLowerCase().includes(q);
      })
      .sort((a, b) => {
        const byName = collator.compare(a.name, b.name);
        if (sort === 'size') {
          return b.size - a.size || byName;
        }
        if (sort === 'disabled') {
          return Number(a.enabled) - Number(b.enabled) || byName;
        }
        if (sort === 'updates') {
          return Number(updateOf.has(b.file)) - Number(updateOf.has(a.file)) || byName;
        }
        return byName;
      })
  );
  const origin = (a: ServerAddon) => (a.projectId ? 'Modrinth' : t('localServers.addons.local'));
  const itemInfo = (a: ServerAddon): ItemInfo => ({
    name: a.name,
    version: a.version,
    iconUrl: a.iconUrl,
    cardSub: `${a.version ?? ''}${a.version ? ' · ' : ''}${origin(a)}`,
    rowSub: `${origin(a)} · ${a.file} · ${bytes(a.size)}`,
    off: !a.enabled,
    opens: !!a.projectId,
    removable: true
  });

  function apply(list: ServerAddon[]) {
    installed = list;
    count = list.length;
  }

  async function load() {
    try {
      apply(await call<ServerAddon[]>('localServers.addons', { id: server.id }));
    } catch (e) {
      app.error(e);
    } finally {
      loaded = true;
    }
  }

  // Erkennt nebenbei auch von Hand hinzugefügte Dateien, deshalb danach die Liste neu laden.
  async function check(quiet: boolean) {
    checking = true;
    try {
      updates = await call<ServerAddonUpdate[]>('localServers.addonUpdates', { id: server.id });
      apply(await call<ServerAddon[]>('localServers.addons', { id: server.id }));
      if (!quiet && updates.length === 0) {
        app.toast(t('localServers.addons.upToDate'), 'success');
      }
    } catch (e) {
      if (!quiet) {
        app.error(e);
      }
    } finally {
      checking = false;
    }
  }

  onMount(async () => {
    await load();
    if (installed.length) {
      await check(true);
    }
  });

  async function run(list: ServerAddonUpdate[], restart: boolean) {
    updating = list.length === 1 ? list[0]!.file : 'all';
    try {
      if (restart) {
        await call('localServers.stop', { id: server.id });
      }
      try {
        apply(await call<ServerAddon[]>('localServers.updateAddons', { id: server.id, updates: list }));
        app.toast(list.length === 1 ? t('localServers.addons.updated', { name: list[0]!.name, version: list[0]!.newVersion }) : t('localServers.addons.updatedAll', { count: list.length }), 'success');
      } finally {
        if (restart) {
          await call('localServers.start', { id: server.id });
        }
      }
    } catch (e) {
      app.error(e);
    } finally {
      updating = null;
      await check(true);
    }
  }

  function update(list: ServerAddonUpdate[]) {
    if (!server.running) {
      run(list, false);
      return;
    }
    app.dialog = {
      kind: 'confirm',
      data: {
        title: t('localServers.addons.restartTitle'),
        text: server.onlinePlayers ? t('localServers.addons.restartTextPlayers', { count: server.onlinePlayers }) : t('localServers.addons.restartText'),
        confirm: t('localServers.addons.restartConfirm'),
        icon: 'refresh',
        onconfirm: () => void run(list, true)
      }
    };
  }

  function installedNew(list: ServerAddon[]) {
    apply(list);
    onchanged();
  }

  async function toggle(addon: ServerAddon) {
    try {
      apply(await call<ServerAddon[]>('localServers.setAddonEnabled', { id: server.id, file: addon.file, enabled: !addon.enabled }));
      onchanged();
    } catch (e) {
      app.error(e);
    }
  }

  function remove(addon: ServerAddon) {
    app.dialog = {
      kind: 'confirm',
      data: {
        title: t('localServers.addons.removeTitle', { name: addon.name }),
        text: t('localServers.addons.removeText'),
        confirm: t('common.remove'),
        danger: true,
        icon: 'trash',
        onconfirm: async () => {
          try {
            apply(await call<ServerAddon[]>('localServers.removeAddon', { id: server.id, file: addon.file }));
            onchanged();
          } catch (e) {
            app.error(e);
          }
        }
      }
    };
  }

</script>

<div class="tab">
  <div class="toolbar">
    <Segmented bind:value={mode} label={t(`localServers.tabs.${kind}`)}
      options={[{ value: 'installed', label: t('localServers.addons.installedTab'), count: loaded ? installed.length : null }, { value: 'discover', label: t('localServers.addons.discover') }, { value: 'configs', label: t('modConfig.tab') }]} />
    <div class="toolbar-slot" class:hidden={mode !== 'discover'} bind:this={toolbarSlot}></div>
    <div class="tools" class:hidden={mode !== 'configs'}>
      <label class="field filter">
        <span style="color: var(--muted-2); display: flex"><Icon name="search" /></span>
        <input bind:value={configSearch.query} placeholder={t('modConfig.filter')} aria-label={t('modConfig.filter')} />
        {#if configSearch.query}
          <button class="icon-btn flat small" aria-label={t('common.clearSearch')} title={t('common.clearSearch')} onclick={() => configSearch.clear()}><Icon name="x" size={12} /></button>
        {/if}
      </label>
    </div>
    <div class="tools" class:hidden={mode !== 'installed'}>
      <label class="field filter">
        <span style="color: var(--muted-2); display: flex"><Icon name="search" /></span>
        <input bind:value={filter} placeholder={t(`localServers.addons.filter.${kind}`)} aria-label={t(`localServers.addons.filter.${kind}`)} />
        {#if filter}
          <button class="icon-btn flat small" aria-label={t('common.clearSearch')} title={t('common.clearSearch')} onclick={() => (filter = '')}><Icon name="x" size={12} /></button>
        {/if}
      </label>
      {#if disabledCount}
        <span class="stat-pill">{t('content.disabledCount', { count: disabledCount })}</span>
      {/if}
      <Select bind:value={sort} label={t('content.sort')} size="sm" width="200px" options={SORTS.map((s) => ({ value: s, label: t(`content.installedSorts.${s}`) }))} />
      {#if !server.host}
        <button class="btn btn-secondary square" aria-label={t('content.openFolder')} title={t('content.openFolder')} onclick={() => call('shell.openFolder', { kind: 'serverSub', id: server.id, sub: folder })}>
          <Icon name="folder" />
        </button>
      {/if}
      {#if updates.length}
        <button class="btn btn-secondary update-all" disabled={updateBusy} onclick={() => update(updates)}>
          {#if updating}<span class="spinner"></span>{:else}<Icon name="download" size={14} />{/if}{t('content.updateAll')}<span class="count-pill">{updates.length}</span>
        </button>
      {:else if installed.length}
        <button class="btn btn-secondary square" disabled={checking} aria-label={t('content.checkUpdates')} title={t('content.checkUpdates')} onclick={() => check(false)}>
          {#if checking}<span class="spinner"></span>{:else}<Icon name="refresh" />{/if}
        </button>
      {/if}
      <Segmented bind:value={view} label={t('common.view')} onchange={(v) => app.updateUiState({ content: v })}
        options={[{ value: 'grid', icon: 'grid', aria: t('common.gridView') }, { value: 'list', icon: 'list', aria: t('common.listView') }]} />
    </div>
  </div>

  {#if discovered}
    <div class="pane" class:hidden={mode !== 'discover'}>
      <ContentBrowser {server} type="mod" {installed} toolbarTarget={toolbarSlot} oninstalled={installedNew} />
    </div>
  {/if}

  {#if configured}
    <div class="pane" class:hidden={mode !== 'configs'}>
      <ConfigTab
        id={server.id}
        api="serverConfig"
        search={configSearch}
        active={mode === 'configs'}
        running={server.running}
        runningText={t(`localServers.configs.running.${kind}`)}
        emptyText={t(`localServers.configs.empty.${kind}`)}
        bind:dirty
        onsaved={onchanged} />
    </div>
  {/if}

  <div class="pane" class:hidden={mode !== 'installed'}>
    {#if loaded && installed.length === 0}
      <div class="empty" in:fadeSlide={{ y: 10, duration: DUR.slow }}>
        <span class="empty-icon"><Icon name="puzzle" size={22} /></span>
        <h2>{t(`localServers.addons.empty.${kind}`)}</h2>
        <p>{t(`localServers.addons.emptyText.${kind}`)}</p>
        <button class="btn btn-secondary" onclick={() => (mode = 'discover')}><Icon name="plus" />{t(`localServers.addons.add.${kind}`)}</button>
      </div>
    {:else}
      <ContentItems
        items={shown}
        key={(a) => a.file}
        info={itemInfo}
        {view}
        {size}
        loading={!loaded}
        onopen={(a) => (profile = a)}
        onremove={remove}
        removeLabel={(a) => t('localServers.addons.remove', { name: a.name })}>
        {#snippet badge(a, v)}
          {#if updateOf.has(a.file)}
            <span class="badge" class:static={v === 'list'} in:pop={{ scale: 0.8 }}>{v === 'grid' ? t('content.updateAvailable') : t('content.update')}</span>
          {/if}
        {/snippet}
        {#snippet actions(a, v)}
          {@const next = updateOf.get(a.file)}
          {#if next}
            <button class="btn btn-secondary sm next truncate" disabled={updateBusy} title={t('localServers.addons.updateTo', { name: a.name, old: next.oldVersion, version: next.newVersion })} aria-label={t('localServers.addons.updateTo', { name: a.name, old: next.oldVersion, version: next.newVersion })} onclick={() => update([next])}>
              {#if updating === a.file || updating === 'all'}<span class="spinner"></span>{:else}<Icon name="download" size={13} />{/if}<span class="truncate">{next.newVersion}</span>
            </button>
          {:else if v === 'grid'}<span class="size">{bytes(a.size)}</span>{/if}
          {#if v === 'grid'}<div class="grow"></div>{/if}
          <Toggle checked={a.enabled} label={t('localServers.addons.enable', { name: a.name })} onchange={() => toggle(a)} />
        {/snippet}
      </ContentItems>
    {/if}
  </div>
</div>

{#if profile?.projectId}
  <ProjectProfile source="modrinth" projectId={profile.projectId} kind="mod" installed onclose={() => (profile = null)} />
{/if}

<style>
  .tab {
    position: relative;
    flex-grow: 1;
    min-height: 0;
    display: flex;
    flex-direction: column;
    gap: 16px;
  }
  .toolbar {
    flex-shrink: 0;
    display: flex;
    flex-wrap: wrap;
    align-items: center;
    gap: 10px;
  }
  .toolbar-slot,
  .tools {
    display: contents;
  }
  .hidden {
    display: none !important;
  }
  .pane {
    flex-grow: 1;
    min-height: 0;
    display: flex;
    flex-direction: column;
    gap: 16px;
    animation: pane-in var(--dur-med) var(--ease-out);
  }
  .tools > :global(:not(.filter)) {
    animation: tools-in var(--dur-med) var(--ease-out);
  }
  @keyframes pane-in {
    from {
      opacity: 0;
      transform: translateY(6px);
    }
  }
  @keyframes tools-in {
    from {
      opacity: 0;
    }
  }
  @media (prefers-reduced-motion: reduce) {
    .pane,
    .tools > :global(:not(.filter)) {
      animation: none;
    }
  }
  .filter {
    flex: 1 1 240px;
    min-width: 160px;
    height: 36px;
  }
  .btn-secondary.square {
    width: 36px;
    padding: 0;
    justify-content: center;
  }
  .update-all {
    height: 36px;
  }
  .next {
    max-width: 130px;
    min-width: 0;
  }
  .badge {
    position: absolute;
    bottom: 8px;
    left: 8px;
    height: 22px;
    padding: 0 8px;
    border-radius: 11px;
    background: rgba(63, 185, 80, 0.2);
    backdrop-filter: blur(6px);
    color: #6fdc80;
    font-size: 11px;
    font-weight: 600;
    line-height: 22px;
  }
  .badge.static {
    position: static;
  }
  .size {
    font-size: 12px;
    color: var(--muted-2);
  }
  .empty {
    flex-grow: 1;
    display: flex;
    flex-direction: column;
    align-items: center;
    justify-content: center;
    gap: 10px;
    text-align: center;
    border-radius: 12px;
    box-shadow: inset 0 0 0 1.5px var(--panel-3);
  }
  .empty-icon {
    width: 48px;
    height: 48px;
    border-radius: 12px;
    background: var(--accent-soft-strong);
    color: var(--accent-text);
    display: flex;
    align-items: center;
    justify-content: center;
  }
  .empty h2 {
    font-size: 16px;
  }
  .empty p {
    max-width: 420px;
    font-size: 13px;
    color: var(--muted);
    line-height: 1.5;
  }
</style>
