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
  import { flip } from 'svelte/animate';
  import { fadeSlide, fadeOut, pop, bounce, fadeLoad, reducedMotion, DUR, fadeOnly } from '../../lib/util/motion';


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
  const flipMs = $derived(reducedMotion() || shown.length > 120 ? 0 : DUR.slow);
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

  const sourceLabel = (i: ContentItem) =>
    i.source === 'axoclient' ? 'AxoClient' : i.source === 'local' ? t('content.localOwn') : i.source === 'modrinth' ? 'Modrinth' : i.source === 'curseforge' ? 'CurseForge' : t('content.fromFriend');
</script>

{#snippet pick(m: ContentItem)}
  <button
    class="pick"
    role="checkbox"
    aria-checked={selected.has(m.file)}
    aria-label={t('content.selection.selectNamed', { name: m.name })}
    title={t('content.selection.selectNamed', { name: m.name })}
    onclick={(e) => toggleSelect(m, e)}>
    {#if selected.has(m.file)}<Icon name="check" size={12} stroke={2.6} />{/if}
  </button>
{/snippet}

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
    <button class="btn btn-tool square" aria-label={t('content.openFolder')} title={t('content.openFolder')} onclick={() => call('shell.openFolder', { kind: 'instanceSub', id: instance.id, sub: folder })}>
      <Icon name="folder" />
    </button>
    <button
      class="btn btn-tool square badge-host"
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
        <ConfigTab instanceId={instance.id} search={configSearch} active={mode === 'configs'} />
      {/if}
    </div>
  {/if}
  {#if discovered}
    <div class="pane" class:hidden={mode !== 'discover'}>
      <ContentBrowser {instance} {type} installed={items} toolbarTarget={toolbarSlot} />
    </div>
  {/if}
  <div class="pane" class:hidden={mode !== 'installed'}>
  {#if !loaded}
    {#if view === 'grid'}
      <div class="grid skel" aria-busy="true" aria-label={t('common.loading')} style="--k: {size}">
        {#each Array(8) as _, i (i)}
          <div class="card">
            <span class="skeleton skel-thumb" style="animation-delay: {i * 60}ms"></span>
            <span class="meta">
              <span class="skeleton skel-line" style="width: {[62, 48, 70, 54][i % 4]}%"></span>
              <span class="skeleton skel-line short"></span>
            </span>
          </div>
        {/each}
      </div>
    {:else}
      <div class="list skel" aria-busy="true" aria-label={t('common.loading')} style="--k: {size}">
        {#each Array(8) as _, i (i)}
          <div class="row">
            <span class="skeleton row-icon" style="animation-delay: {i * 60}ms"></span>
            <span class="meta grow">
              <span class="skeleton skel-line" style="width: {[34, 26, 40, 30][i % 4]}%"></span>
              <span class="skeleton skel-line short"></span>
            </span>
          </div>
        {/each}
      </div>
    {/if}
  {:else if items.length === 0}
    <div class="empty" in:fadeSlide={{ y: 10, duration: DUR.slow }}>
      <span class="empty-icon"><Icon name={type === 'mod' ? 'puzzle' : type === 'resourcePack' ? 'image' : 'sun'} size={22} /></span>
      <h2>{t(`content.${key}.emptyTitle`)}</h2>
      <p>{t(`content.${key}.emptyText`)}</p>
      <div class="empty-actions">
        <button class="btn btn-second" disabled={addBlocked} onclick={() => (mode = 'discover')}><Icon name="plus" />{t(`content.${key}.add`)}</button>
      </div>
    </div>
  {:else if view === 'grid'}
    <div class="grid" class:selecting style="--k: {size}">
      {#each shown as m, i (m.file)}
        <!-- svelte-ignore a11y_click_events_have_key_events, a11y_no_noninteractive_element_interactions -->
        <article class="card" class:opens={hasProfile(m)} class:off={!m.enabled} class:picked={selected.has(m.file)} onclick={(e) => clickItem(e, m)} animate:flip={{ duration: flipMs }} in:fadeOnly|global={{ duration: DUR.med }} out:pop={{ scale: 0.94, duration: DUR.med }}>
          {#if selectable(m)}
            {@render pick(m)}
            <button class="remove" aria-label={t('content.removeNamed', { name: m.name })} title={t('common.remove')} onclick={() => remove(m)}><Icon name="x" size={12} /></button>
          {/if}
          <div class="thumb">
            {#if m.iconUrl}
              <img class="blur" src={m.iconUrl} alt="" aria-hidden="true" use:fadeLoad={m.iconUrl} />
              <img class="icon" src={m.iconUrl} alt="" use:fadeLoad={m.iconUrl} />
            {:else}
              <span class="icon no-icon"><Icon name={m.locked ? 'sparkle' : type === 'mod' ? 'puzzle' : 'image'} size={26} /></span>
            {/if}
            {#if updateFiles.has(m.file)}<span class="badge green" in:pop={{ scale: 0.8 }}>{t('content.updateAvailable')}</span>{/if}
          </div>
          <div class="meta">
            {#if hasProfile(m)}
              <h3 class="truncate"><button class="name-link" title={t('profile.openNamed', { name: m.name })} onclick={() => (dialog = { profile: m })}>{m.name}</button></h3>
            {:else}
              <h3 class="truncate">{m.name}</h3>
            {/if}
            <span class="sub truncate">{m.version ?? ''}{m.version ? ' · ' : ''}{sourceLabel(m)}</span>
          </div>
          <div class="actions">
            {#if m.modLocked}
              <button class="icon-btn small" aria-label={t('content.shareNamed', { name: m.name })} title={t('common.send')} onclick={() => share(m)}><Icon name="send" size={14} /></button>
              <div class="grow"></div>
              <span class="locked" title={t('modLock.rowHint')}><Icon name="lock" size={12} />{t('modLock.locked')}</span>
            {:else if !m.locked}
              <button class="icon-btn small" aria-label={t('content.shareNamed', { name: m.name })} title={t('common.send')} onclick={() => share(m)}><Icon name="send" size={14} /></button>
              {#if m.source === 'modrinth' || m.source === 'curseforge'}
                <button class="icon-btn small" aria-label={t('content.changeVersion')} title={t('content.changeVersion')} onclick={() => (dialog = { version: m })}><Icon name="swap" size={14} /></button>
              {/if}
              {#if m.previousVersion}
                <button class="icon-btn small" aria-label={t('content.rollbackNamed', { name: m.name, version: m.previousVersion })} title={t('content.rollback', { version: m.previousVersion })} onclick={() => rollback(m)}><Icon name="restore" size={14} /></button>
              {/if}
              <div class="grow"></div>
              <Toggle checked={m.enabled} label={t('content.enabledNamed', { name: m.name })} onchange={() => toggle(m)} />
            {:else}
              <span class="locked"><Icon name="lock" size={12} />{t('content.axoLocked')}</span>
            {/if}
          </div>
        </article>
      {/each}
    </div>
  {:else}
    <div class="list" class:selecting style="--k: {size}">
      {#each shown as m, i (m.file)}
        <!-- svelte-ignore a11y_click_events_have_key_events, a11y_no_static_element_interactions -->
        <div class="row" class:opens={hasProfile(m)} class:off={!m.enabled} class:picked={selected.has(m.file)} onclick={(e) => clickItem(e, m)} animate:flip={{ duration: flipMs }} in:fadeOnly|global={{ duration: DUR.med }} out:fadeOut={{ duration: DUR.med }}>
          {#if selectable(m)}{@render pick(m)}{/if}
          {#if m.iconUrl}<img class="row-icon" src={m.iconUrl} alt="" use:fadeLoad={m.iconUrl} />{:else}<span class="row-icon no-icon"><Icon name={m.locked ? 'sparkle' : type === 'mod' ? 'puzzle' : 'image'} size={18} /></span>{/if}
          <div class="row-text">
            <span class="row-title">
              {#if hasProfile(m)}
                <button class="row-name name-link truncate" title={t('profile.openNamed', { name: m.name })} onclick={() => (dialog = { profile: m })}>{m.name}</button>
              {:else}
                <span class="row-name truncate">{m.name}</span>
              {/if}
              {#if m.version}<span class="row-ver truncate" title={m.version}>{m.version}</span>{/if}
              {#if updateFiles.has(m.file)}<span class="badge green static">{t('content.update')}</span>{/if}
            </span>
            <span class="sub truncate">{sourceLabel(m)} · {m.file} · {bytes(m.size)}</span>
          </div>
          <div class="row-actions">
            {#if m.modLocked}
              <span class="locked" title={t('modLock.rowHint')}><Icon name="lock" size={12} />{t('modLock.locked')}</span>
            {:else if !m.locked}
              {#if m.source === 'modrinth' || m.source === 'curseforge'}
                <button class="icon-btn small" aria-label={t('content.changeVersion')} title={t('content.changeVersion')} onclick={() => (dialog = { version: m })}><Icon name="swap" size={14} /></button>
              {:else}
                <span class="slot"></span>
              {/if}
              {#if m.previousVersion}
                <button class="icon-btn small" aria-label={t('content.rollbackNamed', { name: m.name, version: m.previousVersion })} title={t('content.rollback', { version: m.previousVersion })} onclick={() => rollback(m)}><Icon name="restore" size={14} /></button>
              {:else if anyRollback}
                <span class="slot"></span>
              {/if}
              <Toggle checked={m.enabled} label={t('content.enabledNamed', { name: m.name })} onchange={() => toggle(m)} />
            {:else}
              <span class="locked"><Icon name="lock" size={12} />{t('content.axoLocked')}</span>
            {/if}
          </div>
          {#if !m.locked && !m.modLocked}
            <button class="remove" aria-label={t('content.removeNamed', { name: m.name })} title={t('common.remove')} onclick={() => remove(m)}><Icon name="x" size={12} /></button>
          {/if}
        </div>
      {/each}
    </div>
  {/if}
  </div>

  {#if selecting && mode === 'installed'}
    <div class="select-bar" role="toolbar" aria-label={t('content.selection.count', { count: selected.size })} in:fadeSlide={{ y: 12 }} out:fadeOut>
      <span class="sel-count">{t('content.selection.count', { count: selected.size })}</span>
      <button class="btn btn-tool sm" disabled={bulkBusy} aria-pressed={allSelected} onclick={toggleAll}>{allSelected ? t('content.selection.none') : t('content.selection.all')}</button>
      <span class="sel-sep"></span>
      <button class="btn btn-tool sm" disabled={bulkBusy} onclick={() => setSelectedEnabled(true)}><Icon name="play" size={13} />{t('content.selection.enable')}</button>
      <button class="btn btn-tool sm" disabled={bulkBusy} onclick={() => setSelectedEnabled(false)}><Icon name="stop" size={13} />{t('content.selection.disable')}</button>
      <button class="btn btn-tool sm danger" disabled={bulkBusy} onclick={removeSelected}><Icon name="trash" size={13} />{t('content.selection.remove')}</button>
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
  .name-link {
    max-width: 100%;
    padding: 0;
    border: 0;
    background: transparent;
    color: inherit;
    font: inherit;
    text-align: left;
    cursor: pointer;
  }
  .name-link:hover {
    color: var(--accent-text);
    text-decoration: underline;
    text-underline-offset: 3px;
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
  .grid {
    flex-grow: 1;
    min-height: 0;
    overflow-y: auto;
    overflow-x: hidden;
    margin-right: -8px;
    padding-right: 8px;
    display: grid;
    grid-template-columns: repeat(auto-fill, minmax(calc(150px + var(--k) * 410px), 1fr));
    grid-auto-rows: max-content;
    gap: 16px;
    align-content: start;
  }
  .card {
    position: relative;
    padding: 10px;
    border-radius: 12px;
    background: var(--panel);
    display: flex;
    flex-direction: column;
    gap: 10px;
    transition: background-color 0.12s ease, opacity 0.12s ease;
  }
  .card.opens,
  .row.opens {
    cursor: pointer;
  }

  .card:hover {
    background: var(--panel-3);
  }
  .card:hover .icon {
    transform: scale(1.05);
  }
  .skel {
    overflow: hidden;
    pointer-events: none;
  }
  .skel-thumb {
    aspect-ratio: 16 / 9;
    border-radius: 8px;
  }
  .skel-line {
    height: 12px;
    margin: 3px 0;
    border-radius: 4px;
  }
  .skel-line.short {
    width: 30%;
    height: 10px;
  }
  .card.off,
  .row.off {
    opacity: 0.55;
  }
  .thumb {
    position: relative;
    aspect-ratio: 16 / 9;
    border-radius: 8px;
    overflow: hidden;
    background: var(--field);
    display: flex;
    align-items: center;
    justify-content: center;
  }
  .blur {
    position: absolute;
    inset: -20%;
    width: 140%;
    height: 140%;
    object-fit: cover;
    filter: blur(22px) saturate(1.3);
    opacity: 0.45;
  }
  .icon {
    position: relative;
    height: calc(100% - 36px);
    aspect-ratio: 1 / 1;
    border-radius: 18px;
    object-fit: cover;
    transition: transform 0.3s var(--ease-out);
  }
  .no-icon {
    display: flex;
    align-items: center;
    justify-content: center;
    background: var(--accent-soft-strong);
    color: var(--accent-text);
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
  .meta {
    display: flex;
    flex-direction: column;
    gap: 2px;
    padding: 0 2px;
  }
  h3 {
    font-size: calc(13px + var(--k) * 5px);
    font-weight: 600;
    margin: 0;
  }
  .sub {
    font-size: 12px;
    color: var(--muted-2);
  }
  .actions {
    display: flex;
    align-items: center;
    gap: 6px;
    padding: 0 2px;
    min-height: 30px;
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
  .btn-tool.square {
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
  .list {
    flex-grow: 1;
    min-height: 0;
    overflow-y: auto;
    overflow-x: hidden;
    margin: -8px -10px 0 -10px;
    padding: 8px 10px 0 10px;
    display: flex;
    flex-direction: column;
    gap: calc(6px + var(--k) * 4px);
  }
  .row {
    position: relative;
    flex-shrink: 0;
    padding: calc(6px + var(--k) * 6px) calc(10px + var(--k) * 4px);
    border-radius: 10px;
    background: var(--panel);
    display: flex;
    align-items: center;
    gap: calc(10px + var(--k) * 6px);
    transition: background-color 0.12s ease, opacity 0.12s ease;
  }
  .row:hover {
    background: var(--panel-3);
  }
  .row-icon {
    width: calc(32px + var(--k) * 64px);
    height: calc(32px + var(--k) * 64px);
    border-radius: calc(7px + var(--k) * 5px);
    object-fit: cover;
    flex-shrink: 0;
  }
  .row-text {
    flex-grow: 1;
    min-width: 0;
    display: flex;
    flex-direction: column;
    gap: calc(2px + var(--k) * 3px);
  }
  .row-title {
    min-width: 0;
    display: flex;
    align-items: center;
    gap: 8px;
  }
  .row-name {
    flex-shrink: 0;
    max-width: 60%;
    font-size: calc(13.5px + var(--k) * 3.5px);
    font-weight: 600;
  }
  .row-ver {
    min-width: 0;
    font-size: calc(12px + var(--k) * 1.5px);
    color: var(--muted);
  }
  .row .sub {
    font-size: calc(11.5px + var(--k) * 1.5px);
  }
  .row-actions {
    flex-shrink: 0;
    display: flex;
    align-items: center;
    justify-content: flex-end;
    gap: 8px;
  }
  .slot {
    width: 30px;
  }
  .remove {
    position: absolute;
    z-index: 1;
    width: 22px;
    height: 22px;
    border-radius: 11px;
    border: none;
    padding: 0;
    background: var(--line-2);
    color: var(--text);
    box-shadow: 0 2px 6px rgba(0, 0, 0, 0.45);
    display: flex;
    align-items: center;
    justify-content: center;
    cursor: pointer;
    opacity: 0;
    transform: scale(0.85);
    transition: opacity 0.12s ease, transform 0.12s ease, background-color 0.12s ease;
  }
  .row .remove {
    top: -7px;
    right: -7px;
  }
  .card .remove {
    top: 16px;
    right: 16px;
  }
  .row:hover .remove,
  .card:hover .remove,
  .remove:focus-visible {
    opacity: 1;
    transform: none;
  }
  .remove:hover {
    background: var(--red);
    color: #fff;
  }
  .pick {
    position: absolute;
    z-index: 2;
    width: 22px;
    height: 22px;
    padding: 0;
    border: 0;
    border-radius: 6px;
    background: rgba(10, 11, 13, 0.6);
    backdrop-filter: blur(6px);
    box-shadow: inset 0 0 0 1.5px rgba(255, 255, 255, 0.55), 0 2px 6px rgba(0, 0, 0, 0.4);
    color: #fff;
    display: flex;
    align-items: center;
    justify-content: center;
    cursor: pointer;
    opacity: 0;
    transform: scale(0.85);
    transition: opacity 0.12s ease, transform 0.12s ease, background-color 0.12s ease, box-shadow 0.12s ease;
  }
  .card .pick {
    top: 16px;
    left: 16px;
  }
  .row .pick {
    top: -7px;
    left: -7px;
  }
  .card:hover .pick,
  .row:hover .pick,
  .selecting .pick,
  .pick:focus-visible {
    opacity: 1;
    transform: none;
  }
  .pick:hover {
    box-shadow: inset 0 0 0 1.5px #fff, 0 2px 6px rgba(0, 0, 0, 0.4);
  }
  .pick[aria-checked='true'] {
    background: var(--accent);
    box-shadow: 0 2px 6px rgba(0, 0, 0, 0.4);
  }
  .selecting .card,
  .selecting .row {
    cursor: pointer;
  }
  .card.picked,
  .row.picked {
    background: var(--accent-soft);
    box-shadow: inset 0 0 0 1.5px var(--accent-ring);
  }
  .selecting {
    padding-bottom: 72px;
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
  .select-bar .btn-tool.sm {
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
