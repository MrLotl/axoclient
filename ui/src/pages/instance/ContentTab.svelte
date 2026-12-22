<script lang="ts">
  import { onMount, tick, untrack } from 'svelte';
  import { SvelteSet } from 'svelte/reactivity';
  import Select from '../../lib/components/Select.svelte';
  import { app } from '../../lib/stores/app.svelte';
  import { call, on } from '../../lib/bridge/bridge';
  import { t } from '../../lib/i18n';
  import DropOverlay from '../../lib/components/DropOverlay.svelte';
  import Icon from '../../lib/components/Icon.svelte';
  import { cardSize } from '../../lib/stores/cardSize.svelte';
  import Toggle from '../../lib/components/Toggle.svelte';
  import { bytes } from '../../lib/util/format';
  import { upload } from '../../lib/util/files';
  import ContentBrowser from './ContentBrowser.svelte';
  import Segmented from '../../lib/components/Segmented.svelte';
  import VersionDialog from './VersionDialog.svelte';
  import UpdatesDialog from './UpdatesDialog.svelte';
  import { PageSearch, usePageSearch, type PageSearchItem } from '../../lib/stores/pageSearch.svelte';
  import ConfigTab from './ConfigTab.svelte';
  import ShaderSettings from './ShaderSettings.svelte';
  import ProjectProfile from '../../lib/components/ProjectProfile.svelte';
  import type { ContentItem, ContentProject, ContentType, ContentUpdate, Instance, IssueView, SearchPage } from '../../lib/types';
  import ContentItems, { type ItemInfo } from '../../lib/components/ContentItems.svelte';
  import { fadeSlide, fadeOut, pop, bounce, DUR } from '../../lib/util/motion';


  let { instance, type, count = $bindable(null) }: { instance: Instance; type: ContentType; count?: number | null } = $props();

  let items = $state<ContentItem[]>([]);
  let loaded = $state(false);
  const search = usePageSearch({
    label: () => t(`instance.tabs.${key}`),
    items: (q) =>
      matching(q).map((i) => ({
        label: i.name,
        sub: [i.version, i.author].filter(Boolean).join(' · ') || i.file,
        img: i.iconUrl,
        icon: 'puzzle',
        act: 'palette.acts.show',
        run: () => (search.query = i.name)
      })),
    remote: {
      label: () => t('palette.groups.installFor', { name: instance.name }),
      load: findInstallable
    }
  });
  const query = $derived(search.query);

  function matching(text: string) {
    const q = text.trim().toLowerCase();
    return items.filter((i) => i.source !== 'axoclient' && (!q || i.name.toLowerCase().includes(q) || i.file.toLowerCase().includes(q)));
  }

  async function findInstallable(text: string): Promise<PageSearchItem[]> {
    if (addBlocked || (type === 'mod' && instance.loader.type === 'vanilla')) {
      return [];
    }
    const source = app.ui?.contentSource.addMods ?? 'modrinth';
    const page = await call<SearchPage>('content.search', {
      source,
      kind: type,
      text,
      minecraft: instance.minecraft.version,
      loader: type === 'mod' ? instance.loader.type : null,
      categories: [],
      sort: 'relevance',
      page: 0,
      pageSize: 8
    });
    const have = new Set(items.map((i) => i.projectId).filter(Boolean));
    return page.items
      .filter((p) => !have.has(p.id))
      .slice(0, 5)
      .map((p) => ({
        label: p.title,
        sub: p.author ? `${p.author} · ${p.description}` : p.description,
        img: p.iconUrl,
        icon: 'download',
        act: 'palette.acts.install',
        run: () => installFound(source, p)
      }));
  }

  async function installFound(source: string, project: ContentProject) {
    try {
      await call('content.install', { instanceId: instance.id, type, source, projectId: project.id, versionId: null });
      app.toast(t('content.installStarted', { name: project.title }), 'info');
    } catch (e) {
      app.error(e);
    }
  }
  let view = $state<'grid' | 'list'>(app.ui?.views.content ?? 'grid');
  let updates = $state<ContentUpdate[]>([]);
  let issues = $state<IssueView[]>([]);
  type Mode = 'installed' | 'discover' | 'configs';
  let mode = $state<Mode>('installed');
  let discovered = $state(false);
  let configured = $state(false);
  $effect.pre(() => {
    if (mode === 'discover') {
      discovered = true;
    }
    if (mode === 'configs') {
      configured = true;
    }
  });
  const configSearch = new PageSearch({ label: () => (type === 'shaderPack' ? t('shaderOptions.title') : t('modConfig.title')) });
  $effect(() => {
    if (mode === 'configs') {
      app.pageSearch = configSearch;
      return () => {
        if (app.pageSearch === configSearch) {
          app.pageSearch = search;
        }
      };
    }
  });
  onMount(() => () => {
    if (app.pageSearch === configSearch) {
      app.pageSearch = null;
    }
  });
  let toolbarSlot = $state<HTMLElement>();
  let toolbar = $state<HTMLElement>();

  const MORPH_MS = 260;
  const MORPH_EASE = 'cubic-bezier(0.3, 0.7, 0.2, 1)';
  $effect.pre(() => {
    void mode;
    untrack(() => {
      void morphToolbar();
    });
  });

  async function morphToolbar() {
    if (!toolbar || matchMedia('(prefers-reduced-motion: reduce)').matches) {
      return;
    }
    const toolbarEl = toolbar;
    const fieldWidthBefore = visibleSearchField(toolbarEl)?.getBoundingClientRect().width;
    const heightBefore = toolbarEl.getBoundingClientRect().height;
    await tick();
    const field = visibleSearchField(toolbarEl);
    if (field && fieldWidthBefore) {
      const fieldWidthAfter = field.getBoundingClientRect().width;
      if (Math.abs(fieldWidthAfter - fieldWidthBefore) > 1) {
        field.animate(
          [
            { minWidth: `${fieldWidthBefore}px`, maxWidth: `${fieldWidthBefore}px` },
            { minWidth: `${fieldWidthAfter}px`, maxWidth: `${fieldWidthAfter}px` }
          ],
          { duration: MORPH_MS, easing: MORPH_EASE }
        );
      }
    }
    const heightAfter = toolbarEl.getBoundingClientRect().height;
    if (Math.abs(heightAfter - heightBefore) > 1) {
      toolbarEl.animate([{ height: `${heightBefore}px` }, { height: `${heightAfter}px` }], { duration: MORPH_MS, easing: MORPH_EASE });
    }
  }

  function visibleSearchField(toolbarEl: HTMLElement): HTMLElement | undefined {
    return [...toolbarEl.querySelectorAll<HTMLElement>('label.field')].find((field) => field.offsetParent !== null);
  }
  let dialog = $state<null | 'updates' | { version: ContentItem } | { profile: ContentItem }>(null);
  const hasProfile = (item: ContentItem) => (item.source === 'modrinth' || item.source === 'curseforge') && !!item.projectId;

  const size = $derived(cardSize.value);

  const folder = $derived(type === 'mod' ? 'mods' : type === 'resourcePack' ? 'resourcepacks' : 'shaderpacks');
  const key = $derived(type === 'mod' ? 'mods' : type === 'resourcePack' ? 'packs' : 'shaders');
  const updateFiles = $derived(new Set(updates.map((u) => u.file)));
  const modLock = $derived(type === 'mod' ? (instance.modLock?.level ?? 'off') : 'off');
  const addBlocked = $derived(modLock === 'full');
  const modeOptions = $derived([
    { value: 'installed' as Mode, label: t('content.installed'), count: loaded ? items.filter((i) => i.source !== 'axoclient').length : null },
    { value: 'discover' as Mode, label: t('content.discover') },
    ...((type === 'mod' && instance.loader.type !== 'vanilla') || type === 'shaderPack' ? [{ value: 'configs' as Mode, label: t('modConfig.tab') }] : [])
  ]);

  function changeMode(next: Mode) {
    if (next === 'discover' && addBlocked) {
      mode = 'installed';
      app.toast(t('content.modLock.full'), 'error');
    }
  }
  const updateLabel = $derived(
    issues.length
      ? t('content.repairCount', { count: issues.length })
      : updates.length
        ? t('content.updatesCount', { count: updates.length })
        : type === 'mod'
          ? t('content.updatesAndRepair')
          : t('content.checkUpdates')
  );

  async function load() {
    try {
      items = await call<ContentItem[]>('content.list', { id: instance.id, type });
      count = items.filter((i) => i.source !== 'axoclient').length;
      loaded = true;
    } catch (e) {
      app.error(e);
      loaded = true;
    }
  }

  async function scan() {
    try {
      updates = (await call<ContentUpdate[]>('content.updates', { id: instance.id })).filter((u) => u.type === type);
    } catch {
      updates = [];
    }
    if (type === 'mod') {
      try {
        issues = await call<IssueView[]>('instances.diagnose', { id: instance.id });
      } catch {
        issues = [];
      }
    }
  }

  onMount(() => {
    load();
    scan();
    const off = on<{ instanceId: string }>('content.changed', (d) => {
      if (d.instanceId === instance.id) {
        load();
        scan();
      }
    });
    return off;
  });

  type InstalledSort = 'name' | 'added' | 'size' | 'disabled' | 'updates';
  const SORTS: InstalledSort[] = ['name', 'added', 'size', 'disabled', 'updates'];
  const SORT_KEY = 'axo.content.sort';
  let sort = $state<InstalledSort>(readSort());
  const collator = new Intl.Collator('de', { sensitivity: 'base', numeric: true });

  function readSort(): InstalledSort {
    try {
      const stored = localStorage.getItem(SORT_KEY) as InstalledSort | null;
      if (stored && SORTS.includes(stored)) {
        return stored;
      }
    } catch {
      return 'name';
    }
    return 'name';
  }

  function saveSort(value: InstalledSort) {
    try {
      localStorage.setItem(SORT_KEY, value);
    } catch {
      return;
    }
  }

  function compare(a: ContentItem, b: ContentItem): number {
    const byName = collator.compare(a.name, b.name);
    if (sort === 'added') {
      return Date.parse(b.addedAt) - Date.parse(a.addedAt) || byName;
    }
    if (sort === 'size') {
      return b.size - a.size || byName;
    }
    if (sort === 'disabled') {
      return Number(a.enabled) - Number(b.enabled) || byName;
    }
    if (sort === 'updates') {
      return Number(updateFiles.has(b.file)) - Number(updateFiles.has(a.file)) || byName;
    }
    return byName;
  }

  const shown = $derived(
    items
      .filter((i) => !query.trim() || i.name.toLowerCase().includes(query.trim().toLowerCase()) || i.file.toLowerCase().includes(query.trim().toLowerCase()))
      .sort(compare)
  );

  const selected = new SvelteSet<string>();
  const selecting = $derived(selected.size > 0);
  let anchor: string | null = null;
  let bulkBusy = $state(false);
  const selectable = (item: ContentItem) => !item.locked && !item.modLocked;

  $effect(() => {
    const files = new Set(items.map((i) => i.file));
    untrack(() => {
      for (const file of [...selected]) {
        if (!files.has(file)) {
          selected.delete(file);
        }
      }
    });
  });

  function toggleSelect(item: ContentItem, event?: MouseEvent) {
    if (!selectable(item)) {
      return;
    }
    if (event?.shiftKey && anchor && anchor !== item.file) {
      const from = shown.findIndex((i) => i.file === anchor);
      const to = shown.findIndex((i) => i.file === item.file);
      if (from >= 0 && to >= 0) {
        for (const i of shown.slice(Math.min(from, to), Math.max(from, to) + 1)) {
          if (selectable(i)) {
            selected.add(i.file);
          }
        }
        anchor = item.file;
        return;
      }
    }
    if (selected.has(item.file)) {
      selected.delete(item.file);
    } else {
      selected.add(item.file);
    }
    anchor = item.file;
  }

  function clickItem(event: MouseEvent, item: ContentItem) {
    if ((event.target as HTMLElement).closest('button, input, label, a')) {
      return;
    }
    if (selecting) {
      toggleSelect(item, event);
      return;
    }
    if (hasProfile(item)) {
      dialog = { profile: item };
    }
  }

  function selectAll() {
    for (const item of shown) {
      if (selectable(item)) {
        selected.add(item.file);
      }
    }
  }

  function clearSelection() {
    selected.clear();
    anchor = null;
  }

  const allSelected = $derived(shown.some(selectable) && shown.every((i) => !selectable(i) || selected.has(i.file)));

  function toggleAll() {
    if (allSelected) {
      clearSelection();
    } else {
      selectAll();
    }
  }

  function onKey(event: KeyboardEvent) {
    if (mode !== 'installed' || dialog || app.dialog) {
      return;
    }
    const target = event.target as HTMLElement | null;
    const typing = !!target?.closest('input, textarea, [contenteditable="true"]');
    if (event.key === 'Escape' && selecting) {
      event.preventDefault();
      clearSelection();
    } else if ((event.ctrlKey || event.metaKey) && event.key.toLowerCase() === 'a' && !typing) {
      event.preventDefault();
      toggleAll();
    }
  }

  const selectedItems = () => items.filter((i) => selected.has(i.file) && selectable(i));

  async function setSelectedEnabled(enabled: boolean) {
    const files = selectedItems()
      .filter((i) => i.enabled !== enabled)
      .map((i) => i.file);
    if (files.length === 0) {
      clearSelection();
      return;
    }
    bulkBusy = true;
    try {
      items = await call<ContentItem[]>('content.setEnabledMany', { id: instance.id, type, files, enabled });
      app.toast(t(enabled ? 'content.selection.enabled' : 'content.selection.disabled', { count: files.length }), 'success');
      clearSelection();
    } catch (e) {
      app.error(e);
    } finally {
      bulkBusy = false;
    }
  }

  function removeSelected() {
    const files = selectedItems().map((i) => i.file);
    if (files.length === 0) {
      clearSelection();
      return;
    }
    app.dialog = {
      kind: 'confirm',
      data: {
        title: t('content.removeManyTitle', { count: files.length }),
        text: t('content.removeManyText'),
        confirm: t('common.remove'),
        danger: true,
        icon: 'trash',
        onconfirm: async () => {
          bulkBusy = true;
          try {
            items = await call<ContentItem[]>('content.remove', { id: instance.id, type, files });
            count = items.filter((i) => i.source !== 'axoclient').length;
            app.toast(t('content.selection.removed', { count: files.length }), 'success');
            clearSelection();
          } catch (e) {
            app.error(e);
          } finally {
            bulkBusy = false;
          }
        }
      }
    };
  }
  const disabledCount = $derived(items.filter((i) => !i.enabled).length);
  const anyRollback = $derived(items.some((i) => i.previousVersion));

  async function toggle(item: ContentItem) {
    try {
      items = await call<ContentItem[]>('content.setEnabled', { id: instance.id, type, file: item.file, enabled: !item.enabled });
    } catch (e) {
      app.error(e);
    }
  }

  async function rollback(item: ContentItem) {
    try {
      items = await call<ContentItem[]>('content.rollback', { id: instance.id, type, file: item.file });
      app.toast(t('content.rolledBack', { name: item.name, version: item.previousVersion ?? '' }), 'success');
      scan();
    } catch (e) {
      app.error(e);
    }
  }

  function remove(item: ContentItem) {
    app.dialog = {
      kind: 'confirm',
      data: {
        title: t('content.removeTitle', { name: item.name }),
        text: t('content.removeText'),
        confirm: t('common.remove'),
        danger: true,
        icon: 'trash',
        onconfirm: async () => {
          try {
            items = await call<ContentItem[]>('content.remove', { id: instance.id, type, files: [item.file] });
            count = items.filter((i) => i.source !== 'axoclient').length;
          } catch (e) {
            app.error(e);
          }
        }
      }
    };
  }

  function share(item: ContentItem) {
    if (!item.projectId || !item.versionId || (item.source !== 'modrinth' && item.source !== 'curseforge')) {
      app.toast(t('content.cannotShareLocal'), 'error');
      return;
    }
    app.dialog = {
      kind: 'share',
      data: {
        mode: 'mod',
        mod: { title: item.name, type: type === 'mod' ? 'mod' : type === 'resourcePack' ? 'resourcepack' : 'shaderpack', source: item.source, projectId: item.projectId, versionId: item.versionId }
      }
    };
  }

  async function ondrop(files: File[]) {
    if (addBlocked) {
      app.toast(t('content.modLock.full'), 'error');
      return;
    }
    try {
      const refs = [];
      for (const f of files) refs.push((await upload(f)).id);
      items = await call<ContentItem[]>('content.addFiles', { id: instance.id, type, fileRefs: refs });
      app.toast(t('content.added', { count: files.length }), 'success');
    } catch (err) {
      app.error(err);
    }
  }

  function itemInfo(m: ContentItem): ItemInfo {
    return {
      name: m.name,
      version: m.version,
      iconUrl: m.iconUrl,
      fallbackIcon: m.locked ? 'sparkle' : type === 'mod' ? 'puzzle' : 'image',
      cardSub: `${m.version ?? ''}${m.version ? ' · ' : ''}${sourceLabel(m)}`,
      rowSub: `${sourceLabel(m)} · ${m.file} · ${bytes(m.size)}`,
      off: !m.enabled,
      picked: selected.has(m.file),
      opens: hasProfile(m),
      removable: selectable(m)
    };
  }

  const sourceLabel = (i: ContentItem) =>
    i.source === 'axoclient' ? 'AxoClient' : i.source === 'local' ? t('content.localOwn') : i.source === 'modrinth' ? 'Modrinth' : i.source === 'curseforge' ? 'CurseForge' : t('content.fromFriend');
</script>

<svelte:window onkeydown={onKey} />

<div class="tab">
  <div class="toolbar" bind:this={toolbar}>
    <Segmented bind:value={mode} label={t(`instance.tabs.${key}`)} options={modeOptions} onchange={changeMode} />
    <div class="toolbar-slot" class:hidden={mode !== 'discover'} bind:this={toolbarSlot}></div>
    <div class="tools" class:hidden={mode !== 'configs'}>
      <label class="field filter">
        <span style="color: var(--muted-2); display: flex"><Icon name="search" /></span>
        <input bind:value={configSearch.query} placeholder={type === 'shaderPack' ? t('shaderOptions.filter') : t('modConfig.filter')} aria-label={type === 'shaderPack' ? t('shaderOptions.filter') : t('modConfig.filter')} />
        {#if configSearch.query}
          <button class="icon-btn flat small" aria-label={t('common.clearSearch')} title={t('common.clearSearch')} onclick={() => configSearch.clear()}><Icon name="x" size={12} /></button>
        {/if}
      </label>
    </div>
    <div class="tools" class:hidden={mode !== 'installed'}>
    <label class="field filter">
      <span style="color: var(--muted-2); display: flex"><Icon name="search" /></span>
      <input bind:value={search.query} placeholder={t(`content.${key}.filterInstalled`)} aria-label={t(`content.${key}.filterInstalled`)} />
      {#if search.query}
        <button class="icon-btn flat small" aria-label={t('common.clearSearch')} title={t('common.clearSearch')} onclick={() => (search.query = '')}><Icon name="x" size={12} /></button>
      {/if}
    </label>
    {#if disabledCount}
      <span class="stat-pill">{t('content.disabledCount', { count: disabledCount })}</span>
    {/if}
    <Select
      bind:value={sort}
      label={t('content.sort')}
      size="sm"
      width="200px"
      options={SORTS.map((s) => ({ value: s, label: t(`content.installedSorts.${s}`) }))}
      onchange={saveSort} />
    <button class="btn btn-secondary square" aria-label={t('content.openFolder')} title={t('content.openFolder')} onclick={() => call('shell.openFolder', { kind: 'instanceSub', id: instance.id, sub: folder })}>
      <Icon name="folder" />
    </button>
    <button
      class="btn btn-secondary square badge-host"
      aria-label={updateLabel}
      title={updateLabel}
      onclick={() => (dialog = 'updates')}>
      <Icon name="refresh" />
      {#if issues.length}
        <span class="corner warn" in:bounce>{issues.length}</span>
      {:else if updates.length}
        <span class="corner" in:bounce>{updates.length}</span>
      {/if}
    </button>
    <Segmented bind:value={view} label={t('common.view')} onchange={(v) => app.updateUiState({ content: v })}
      options={[{ value: 'grid', icon: 'grid', aria: t('common.gridView') }, { value: 'list', icon: 'list', aria: t('common.listView') }]} />
    </div>
  </div>

  {#if configured}
    <div class="pane" class:hidden={mode !== 'configs'}>
      {#if type === 'shaderPack'}
        <ShaderSettings instanceId={instance.id} search={configSearch} active={mode === 'configs'} />
      {:else}
        <ConfigTab id={instance.id} running={app.running.includes(instance.id)} search={configSearch} active={mode === 'configs'} />
      {/if}
    </div>
  {/if}
  {#if discovered}
    <div class="pane" class:hidden={mode !== 'discover'}>
      <ContentBrowser {instance} {type} installed={items} toolbarTarget={toolbarSlot} />
    </div>
  {/if}
  <div class="pane" class:hidden={mode !== 'installed'}>
  {#if loaded && items.length === 0}
    <div class="empty" in:fadeSlide={{ y: 10, duration: DUR.slow }}>
      <span class="empty-icon"><Icon name={type === 'mod' ? 'puzzle' : type === 'resourcePack' ? 'image' : 'sun'} size={22} /></span>
      <h2>{t(`content.${key}.emptyTitle`)}</h2>
      <p>{t(`content.${key}.emptyText`)}</p>
      <div class="empty-actions">
        <button class="btn btn-secondary" disabled={addBlocked} onclick={() => (mode = 'discover')}><Icon name="plus" />{t(`content.${key}.add`)}</button>
      </div>
    </div>
  {:else}
    <ContentItems
      items={shown}
      key={(m) => m.file}
      info={itemInfo}
      {view}
      {size}
      loading={!loaded}
      {selecting}
      onopen={(m) => (dialog = { profile: m })}
      onclick={clickItem}
      onpick={(m, e) => toggleSelect(m, e)}
      onremove={remove}
      removeLabel={(m) => t('content.removeNamed', { name: m.name })}>
      {#snippet badge(m, v)}
        {#if updateFiles.has(m.file)}
          {#if v === 'grid'}<span class="badge green" in:pop={{ scale: 0.8 }}>{t('content.updateAvailable')}</span>{:else}<span class="badge green static">{t('content.update')}</span>{/if}
        {/if}
      {/snippet}
      {#snippet actions(m, v)}
        {#if m.modLocked}
          {#if v === 'grid'}
            <button class="icon-btn small" aria-label={t('content.shareNamed', { name: m.name })} title={t('common.send')} onclick={() => share(m)}><Icon name="send" size={14} /></button>
            <div class="grow"></div>
          {/if}
          <span class="locked" title={t('modLock.rowHint')}><Icon name="lock" size={12} />{t('modLock.locked')}</span>
        {:else if !m.locked}
          {#if v === 'grid'}
            <button class="icon-btn small" aria-label={t('content.shareNamed', { name: m.name })} title={t('common.send')} onclick={() => share(m)}><Icon name="send" size={14} /></button>
          {/if}
          {#if m.source === 'modrinth' || m.source === 'curseforge'}
            <button class="icon-btn small" aria-label={t('content.changeVersion')} title={t('content.changeVersion')} onclick={() => (dialog = { version: m })}><Icon name="swap" size={14} /></button>
          {:else if v === 'list'}
            <span class="slot"></span>
          {/if}
          {#if m.previousVersion}
            <button class="icon-btn small" aria-label={t('content.rollbackNamed', { name: m.name, version: m.previousVersion })} title={t('content.rollback', { version: m.previousVersion })} onclick={() => rollback(m)}><Icon name="restore" size={14} /></button>
          {:else if v === 'list' && anyRollback}
            <span class="slot"></span>
          {/if}
          {#if v === 'grid'}<div class="grow"></div>{/if}
          <Toggle checked={m.enabled} label={t('content.enabledNamed', { name: m.name })} onchange={() => toggle(m)} />
        {:else}
          <span class="locked"><Icon name="lock" size={12} />{t('content.axoLocked')}</span>
        {/if}
      {/snippet}
    </ContentItems>
  {/if}
  </div>

  {#if selecting && mode === 'installed'}
    <div class="select-bar" role="toolbar" aria-label={t('content.selection.count', { count: selected.size })} in:fadeSlide={{ y: 12 }} out:fadeOut>
      <span class="sel-count">{t('content.selection.count', { count: selected.size })}</span>
      <button class="btn btn-secondary sm" disabled={bulkBusy} aria-pressed={allSelected} onclick={toggleAll}>{allSelected ? t('content.selection.none') : t('content.selection.all')}</button>
      <span class="sel-sep"></span>
      <button class="btn btn-secondary sm" disabled={bulkBusy} onclick={() => setSelectedEnabled(true)}><Icon name="play" size={13} />{t('content.selection.enable')}</button>
      <button class="btn btn-secondary sm" disabled={bulkBusy} onclick={() => setSelectedEnabled(false)}><Icon name="stop" size={13} />{t('content.selection.disable')}</button>
      <button class="btn btn-secondary sm danger" disabled={bulkBusy} onclick={removeSelected}><Icon name="trash" size={13} />{t('content.selection.remove')}</button>
      <button class="icon-btn flat" aria-label={t('content.selection.clear')} title={t('content.selection.clear')} onclick={clearSelection}><Icon name="x" size={14} /></button>
    </div>
  {/if}

  <DropOverlay hint={t(`content.${key}.dropHint`)} inset={0} accept={(f) => (type === 'mod' ? /\.jar$/i : /\.zip$/i).test(f.name)} {ondrop} />
</div>

{#if dialog === 'updates'}
  <UpdatesDialog
    instanceId={instance.id}
    {updates}
    issues={type === 'mod' ? issues : null}
    initialArea={issues.length && !updates.length ? 'repair' : 'updates'}
    onclose={() => (dialog = null)}
    onrescan={scan} />
{:else if dialog && typeof dialog === 'object' && 'profile' in dialog}
  <ProjectProfile
    source={dialog.profile.source}
    projectId={dialog.profile.projectId!}
    kind={type}
    instanceId={instance.id}
    onclose={() => (dialog = null)} />
{:else if dialog && typeof dialog === 'object'}
  <VersionDialog {instance} {type} item={dialog.version} onclose={() => (dialog = null)} />
{/if}

<style>
  .empty-actions {
    display: flex;
    gap: 8px;
  }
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
  .badge {
    position: absolute;
    bottom: 8px;
    left: 8px;
    height: 22px;
    padding: 0 8px;
    border-radius: 11px;
    backdrop-filter: blur(6px);
    font-size: 11px;
    font-weight: 600;
    line-height: 22px;
  }
  .badge.static {
    position: static;
  }
  .badge.green {
    background: rgba(63, 185, 80, 0.2);
    color: #6fdc80;
  }
  .icon-btn.small {
    width: 30px;
    height: 30px;
    color: var(--muted);
  }
  .locked {
    display: flex;
    align-items: center;
    gap: 6px;
    font-size: 11.5px;
    color: var(--muted-2);
  }
  .btn-secondary.square {
    width: 36px;
    padding: 0;
    justify-content: center;
  }
  .badge-host {
    position: relative;
  }
  .corner {
    position: absolute;
    top: -5px;
    right: -5px;
    min-width: 17px;
    height: 17px;
    padding: 0 4px;
    border-radius: 9px;
    background: var(--green);
    color: #0d0d0f;
    font-size: 10.5px;
    font-weight: 700;
    line-height: 17px;
    text-align: center;
  }
  .corner.warn {
    background: var(--yellow);
  }
  .slot {
    width: 30px;
  }
  .select-bar {
    position: absolute;
    z-index: 5;
    left: 50%;
    bottom: 12px;
    translate: -50% 0;
    padding: 6px 6px 6px 14px;
    border-radius: var(--radius-xl);
    background: var(--glass-strong);
    backdrop-filter: blur(14px);
    box-shadow: 0 18px 44px rgba(0, 0, 0, 0.5), inset 0 0 0 1px var(--line-2);
    display: flex;
    align-items: center;
    gap: 6px;
    white-space: nowrap;
  }
  .sel-count {
    margin-right: 6px;
    font-size: 13px;
    font-weight: 600;
    color: var(--text-strong);
    font-variant-numeric: tabular-nums;
  }
  .sel-sep {
    width: 1px;
    height: 20px;
    margin: 0 4px;
    background: var(--line-2);
  }
  .select-bar .btn-secondary.sm {
    height: 32px;
    padding: 0 12px;
    gap: 6px;
    font-size: 12.5px;
  }
  .select-bar .danger {
    color: var(--red);
  }
  .select-bar .danger:not(:disabled):hover {
    background: var(--red-soft);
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
