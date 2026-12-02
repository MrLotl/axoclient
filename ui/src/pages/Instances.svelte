<script lang="ts">
  import { app } from '../lib/stores/app.svelte';
  import { call } from '../lib/bridge/bridge';
  import { t } from '../lib/i18n';
  import DropOverlay from '../lib/components/DropOverlay.svelte';
  import Icon from '../lib/components/Icon.svelte';
  import Select from '../lib/components/Select.svelte';
  import ViewMenu from '../lib/components/ViewMenu.svelte';
  import { usePageSearch } from '../lib/stores/pageSearch.svelte';
  import { loaderName, ago, duration } from '../lib/util/format';
  import { backdrop } from '../lib/util/art';
  import { orderInstances, moveId } from '../lib/util/order';
  import { upload } from '../lib/util/files';
  import { flip } from 'svelte/animate';
  import { fadeOnly } from '../lib/util/motion';
  import { fadeSlide, reducedMotion, pop, DUR } from '../lib/util/motion';
  import type { InstanceFolder, InstanceSort, InstanceSummary } from '../lib/types';

  const flipMs = reducedMotion() ? 0 : 220;

  let view = $state<'grid' | 'list'>(app.ui?.views.instances ?? 'grid');
  let size = $state(app.ui?.views.instancesSize ?? 0.5);
  let sort = $state<InstanceSort>(app.ui?.sort.instances ?? 'recent');
  let filter = $state<string>('all');
  let showRecent = $state(app.ui?.views.instancesRecent ?? true);
  // Gesucht wird über die Suche oben rechts; Treffer öffnen die Instanz
  const search = usePageSearch({
    label: () => t('app.nav.instances'),
    items: (q) =>
      matches(app.instances, q).map((i) => ({
        label: i.name,
        sub: i.minecraftVersion + ' · ' + loaderName(i.loader),
        img: i.hasIcon ? i.iconUrl : null,
        box: i.name,
        icon: 'instances',
        act: 'palette.acts.open',
        run: () => open(i.id)
      }))
  });
  const query = $derived(search.query);

  function matches(source: InstanceSummary[], text: string) {
    const q = text.trim().toLowerCase();
    return source.filter((i) => !q || (i.name + ' ' + i.minecraftVersion + ' ' + loaderName(i.loader)).toLowerCase().includes(q));
  }
  let menu = $state<'new' | 'folder' | null>(null);

  // Geteilte Instanzen: welche Instanz gehört zu welcher (als Host oder Abonnent)
  const sharedOf = $derived(new Map(app.packs.filter((p) => p.instanceId).map((p) => [p.instanceId!, p])));
  const packInvites = $derived(app.packs.filter((p) => p.pack.role === 'invited').length);

  // ---- Ordner ----
  const folders = $derived(app.ui?.folders ?? []);
  const folderOf = $derived(new Map(folders.flatMap((f) => f.instances.map((id) => [id, f.id] as const))));
  let folderName = $state('');
  let renamingFolder = $state<string | null>(null);
  let contextMenu = $state<{ id: string; x: number; y: number } | null>(null);
  let dropFolder = $state<string | null>(null);

  async function saveFolders(next: InstanceFolder[]) {
    if (app.ui) app.ui.folders = next; // sofort anzeigen, C# bestätigt nur
    try {
      app.ui = await call('folders.save', { folders: next });
    } catch (e) {
      app.error(e);
    }
  }

  function createFolder(firstInstance: string | null = null) {
    const name = folderName.trim();
    if (!name) return;
    const id = crypto.randomUUID().replaceAll('-', '');
    const without = folders.map((f) => ({ ...f, instances: f.instances.filter((i) => i !== firstInstance) }));
    saveFolders([...without, { id, name, collapsed: false, instances: firstInstance ? [firstInstance] : [] }]);
    folderName = '';
    menu = null;
  }

  function moveToFolder(instanceId: string, folderId: string | null) {
    saveFolders(
      folders.map((f) => ({
        ...f,
        instances: f.id === folderId ? [...f.instances.filter((i) => i !== instanceId), instanceId] : f.instances.filter((i) => i !== instanceId)
      }))
    );
    contextMenu = null;
  }

  const toggleFolder = (id: string) => saveFolders(folders.map((f) => (f.id === id ? { ...f, collapsed: !f.collapsed } : f)));
  const deleteFolder = (id: string) => saveFolders(folders.filter((f) => f.id !== id));

  function renameFolder(id: string, name: string) {
    renamingFolder = null;
    if (name.trim()) saveFolders(folders.map((f) => (f.id === id ? { ...f, name: name.trim() } : f)));
  }

  function oncontextmenu(e: MouseEvent, id: string) {
    e.preventDefault();
    contextMenu = { id, x: Math.min(e.clientX, window.innerWidth - 230), y: Math.min(e.clientY, window.innerHeight - 280) };
  }

  /** Ziehen auf einen Ordnerkopf legt die Instanz in den Ordner (null = ohne Ordner) */
  function onFolderDragOver(e: DragEvent, folderId: string | null) {
    if (!dragId) return;
    e.preventDefault();
    dropFolder = folderId ?? '';
  }

  function onFolderDrop(e: DragEvent, folderId: string | null) {
    e.preventDefault();
    const id = dragId;
    dragId = null;
    liveOrder = null;
    dropFolder = null;
    if (id) moveToFolder(id, folderId);
  }


  // Ziehen zum Sortieren: solange gezogen wird, gilt diese Reihenfolge (die Karten weichen per flip aus)
  let dragId = $state<string | null>(null);
  let liveOrder = $state<string[] | null>(null);
  // Nur die ungefilterte Liste lässt sich umsortieren, sonst wären Positionen nicht eindeutig
  const canDrag = $derived(filter === 'all' && !query.trim());

  const ordered = $derived(orderInstances(app.instances, app.ui, sort));
  const list = $derived.by(() => {
    const q = query.trim().toLowerCase();
    let base = ordered;
    if (liveOrder) {
      const pos = new Map(liveOrder.map((id, i) => [id, i]));
      base = [...ordered].sort((a, b) => (pos.get(a.id) ?? 0) - (pos.get(b.id) ?? 0));
    }
    return matches(
      base.filter((i) => filter === 'all' || folderOf.get(i.id) === filter.slice(7)),
      q
    );
  });

  // Die zuletzt gespielten Instanzen stehen als größere Kacheln über der Liste (nur ungefiltert, Kachelansicht)
  const recent = $derived(
    view === 'grid' && canDrag && showRecent && app.instances.length >= 4
      ? app.instances
          .filter((i) => i.lastPlayed)
          .sort((a, b) => String(b.lastPlayed).localeCompare(String(a.lastPlayed)))
          .slice(0, 2)
      : []
  );
  // Was oben als große Kachel steht, erscheint nicht noch einmal in der Liste darunter
  const recentIds = $derived(new Set(recent.map((i) => i.id)));
  const rest = $derived(recentIds.size ? list.filter((i) => !recentIds.has(i.id)) : list);

  /** Ungefiltert erscheinen die Ordner als eigene Abschnitte, darunter alles ohne Ordner */
  const groups = $derived.by(() => {
    const items = view === 'grid' ? rest : list;
    if (filter !== 'all' || query.trim() || folders.length === 0) return [{ folder: null as InstanceFolder | null, items }];
    return [
      ...folders.map((folder) => ({ folder: folder as InstanceFolder | null, items: items.filter((i) => folderOf.get(i.id) === folder.id) })),
      { folder: null, items: items.filter((i) => !folderOf.has(i.id)) }
    ];
  });

  // Kachelbreite bzw. Zeilenhöhe folgen dem Regler (0 = klein, 1 = groß)
  const tileMin = $derived(Math.round(190 + size * 190));
  const rowHeight = $derived(Math.round(48 + size * 44));

  let saveTimer: ReturnType<typeof setTimeout> | undefined;
  function onSize() {
    clearTimeout(saveTimer);
    saveTimer = setTimeout(() => app.updateUiState({ instancesSize: size }), 300);
  }

  function setSort(value: InstanceSort) {
    sort = value;
    if (app.ui) app.ui.sort.instances = value;
    app.updateUiState({ sortInstances: value });
  }

  function ondragstart(e: DragEvent, id: string) {
    if (!canDrag) return;
    dragId = id;
    liveOrder = list.map((i) => i.id);
    if (e.dataTransfer) {
      e.dataTransfer.effectAllowed = 'move';
      e.dataTransfer.setData('text/plain', id);
    }
  }

  function ondragover(e: DragEvent, target: string) {
    if (!dragId || !liveOrder) return;
    e.preventDefault();
    if (e.dataTransfer) e.dataTransfer.dropEffect = 'move';
    if (target === dragId) return;
    const box = (e.currentTarget as HTMLElement).getBoundingClientRect();
    const after = view === 'grid' ? e.clientX > box.left + box.width / 2 : e.clientY > box.top + box.height / 2;
    const next = moveId(liveOrder, dragId, target, after);
    if (next.join() !== liveOrder.join()) liveOrder = next;
  }

  function finishDrag() {
    if (!dragId || !liveOrder) return;
    const order = liveOrder;
    const changed = order.join() !== ordered.map((i) => i.id).join();
    if (changed) {
      if (app.ui) {
        app.ui.instanceOrder = order;
        app.ui.sort.instances = 'custom';
      }
      sort = 'custom';
      app.updateUiState({ sortInstances: 'custom', order });
    }
    dragId = null;
    liveOrder = null;
  }

  function art(i: InstanceSummary) {
    return backdrop(i, app.settings?.appearance.versionPanorama ?? true);
  }

  function badge(i: InstanceSummary) {
    if (app.jobFor('launch', i.id)) return t('instances.starting');
    if (i.running || app.running.includes(i.id)) return t('common.running');
    return i.lastPlayed ? ago(i.lastPlayed) : t('instances.never');
  }

  async function playOrStop(i: InstanceSummary) {
    if (app.running.includes(i.id)) {
      try {
        await call('instances.stop', { id: i.id });
      } catch (e) {
        app.error(e);
      }
      return;
    }
    if (app.ui) app.ui.lastInstance = i.id;
    app.launch(i.id);
  }

  function open(id: string) {
    if (!dragId) app.navigate({ page: 'instance', id });
  }

  function importFile() {
    app.dialog = { kind: 'import' };
  }

  async function ondrop(files: File[]) {
    app.dialog = { kind: 'import', data: { file: await upload(files[0]!) } };
  }

  const columns: { key: InstanceSort | null; label: string }[] = [
    { key: 'name', label: 'instances.col.name' },
    { key: null, label: 'instances.col.version' },
    { key: null, label: 'instances.col.loader' },
    { key: 'mods', label: 'instances.col.mods' },
    { key: 'playtime', label: 'instances.col.playtime' },
    { key: 'recent', label: 'instances.col.last' }
  ];
</script>

{#snippet tileBody(i: InstanceSummary)}
  <span class="badge" class:live={app.running.includes(i.id)}>{badge(i)}</span>
  {#if sharedOf.get(i.id)}
    {@const shared = sharedOf.get(i.id)!}
    <button
      class="shared-badge"
      title={shared.pack.role === 'owner' ? t('instances.sharedByYou', { count: shared.pack.members.length }) : t('instances.sharedFrom', { name: shared.pack.owner.name })}
      onclick={(e) => { e.stopPropagation(); app.dialog = { kind: 'packs' }; }}>
      <Icon name="send" size={11} />{shared.pack.role === 'owner' ? t('instances.sharedShort', { count: shared.pack.members.length }) : shared.pack.owner.name}
    </button>
  {/if}
  <span class="info">
    {#if i.hasIcon}<img class="ico" src={i.iconUrl} alt="" draggable="false" />{/if}
    <span class="txt">
      <b class="name">{i.name}</b>
      <span class="tags">
        <span class="tag">{loaderName(i.loader)}</span>
        <span class="tag">{i.minecraftVersion}</span>
        {#if i.modCount}<small>{t('instances.mods', { count: i.modCount })}{i.totalSeconds ? ' · ' + duration(i.totalSeconds) : ''}</small>{/if}
      </span>
    </span>
    <button
      class="pl"
      class:stop={app.running.includes(i.id)}
      aria-label={app.running.includes(i.id) ? t('home.stopGame') : t('common.play')}
      onclick={(e) => { e.stopPropagation(); playOrStop(i); }}>
      <Icon name={app.running.includes(i.id) ? 'stop' : 'play'} size={15} />
    </button>
  </span>
{/snippet}

<svelte:window
  onmousedown={(e) => {
    const target = e.target as HTMLElement;
    if (menu && !target.closest('.pw')) menu = null;
    if (contextMenu && !target.closest('.ctx')) contextMenu = null;
  }}
  onkeydown={(e) => e.key === 'Escape' && (contextMenu = null)} />

{#snippet folderHead(folder: InstanceFolder | null, count: number)}
  <div
    class="folder-head"
    class:drop={dropFolder === (folder?.id ?? '')}
    role="group"
    aria-label={folder ? folder.name : t('instances.folders.none')}
    ondragover={(e) => onFolderDragOver(e, folder?.id ?? null)}
    ondragleave={() => (dropFolder = null)}
    ondrop={(e) => onFolderDrop(e, folder?.id ?? null)}>
    {#if folder}
      <button class="collapse" aria-expanded={!folder.collapsed} aria-label={folder.collapsed ? t('instances.folders.expand') : t('instances.folders.collapse')} onclick={() => toggleFolder(folder.id)}>
        <Icon name={folder.collapsed ? 'chevronRight' : 'chevronDown'} size={13} />
      </button>
      <Icon name="folder" size={14} />
      {#if renamingFolder === folder.id}
        <!-- svelte-ignore a11y_autofocus -->
        <span class="field rename"><input value={folder.name} maxlength="40" autofocus aria-label={t('instances.folders.rename')}
          onkeydown={(e) => { if (e.key === 'Enter') renameFolder(folder.id, e.currentTarget.value); if (e.key === 'Escape') renamingFolder = null; }}
          onblur={(e) => renameFolder(folder.id, e.currentTarget.value)} /></span>
      {:else}
        <button class="fname" title={t('instances.folders.rename')} ondblclick={() => (renamingFolder = folder.id)} onclick={() => toggleFolder(folder.id)}>{folder.name}</button>
      {/if}
      <span class="count-pill">{count}</span>
      <div class="grow"></div>
      <button class="icon-btn flat" aria-label={t('instances.folders.rename')} title={t('instances.folders.rename')} onclick={() => (renamingFolder = folder.id)}><Icon name="edit" size={13} /></button>
      <button class="icon-btn flat" aria-label={t('instances.folders.delete')} title={t('instances.folders.deleteHint')} onclick={() => deleteFolder(folder.id)}><Icon name="trash" size={13} /></button>
    {:else}
      <span class="fname plain">{t('instances.folders.none')}</span>
      <span class="count-pill">{count}</span>
    {/if}
  </div>
{/snippet}

<div class="page">
  {#if app.instances.length === 0}
    <div class="empty" in:fadeSlide={{ y: 0, duration: DUR.slow }}>
      <img src="/img/logo.svg" alt="" width="72" height="72" />
      <h2 class="display">{t('instances.emptyTitle')}</h2>
      <p>{t('instances.emptyText')}</p>
      <div class="row">
        <button class="btn btn-grad" onclick={() => app.navigate({ page: 'instanceCreate' })}><Icon name="plus" />{t('instances.new')}</button>
        <button class="btn btn-second" onclick={() => app.navigate({ page: 'modpacks' })}><Icon name="download" />{t('instances.browseModpacks')}</button>
      </div>
    </div>
  {:else}
    <div class="toolbar">
      <div class="filters" role="group" aria-label={t('common.view')}>
        <button class:on={filter === 'all'} onclick={() => (filter = 'all')}>{t('instances.all')} {app.instances.length}</button>
        {#each folders as f (f.id)}
          <button class="folder-chip" class:on={filter === 'folder:' + f.id} onclick={() => (filter = 'folder:' + f.id)}><Icon name="folder" size={12} />{f.name}</button>
        {/each}
      </div>
      <div class="grow"></div>
      <Select
        value={sort}
        label={t('instances.sortLabel')}
        width="150px"
        options={(['custom', 'recent', 'name', 'playtime', 'mods'] as const).map((k) => ({ value: k, label: t(`instances.sort.${k}`) }))}
        onchange={(v) => setSort(v as InstanceSort)} />
      <ViewMenu
        {view}
        {size}
        sizeLabel={view === 'grid' ? t('instances.gridSize') : t('instances.listSize')}
        onview={(v) => { view = v; app.updateUiState({ instances: v }); }}
        onsize={(v) => { size = v; onSize(); }}
        recent={view === 'grid' ? showRecent : undefined}
        onrecent={(v) => { showRecent = v; app.updateUiState({ instancesRecent: v ? 'true' : 'false' }); }} />
      <div class="pw">
        <button class="btn btn-grad" aria-haspopup="menu" aria-expanded={menu === 'new'} onclick={() => (menu = menu === 'new' ? null : 'new')}>
          <Icon name="plus" stroke={2} />{t('instances.new')}<Icon name="chevronDown" size={14} />
          {#if packInvites > 0}<span class="dot-mark" aria-label={t('instances.packInvites', { count: packInvites })}></span>{/if}
        </button>
        {#if menu === 'new'}
          <div class="menu popup items" role="menu" in:pop={{ origin: 'top right', scale: 0.96, y: -6, duration: DUR.med }}>
            <button role="menuitem" onclick={() => { menu = null; app.navigate({ page: 'instanceCreate' }); }}><Icon name="plus" size={15} />{t('instances.createNew')}</button>
            <button role="menuitem" onclick={() => { menu = null; importFile(); }}><Icon name="import" size={15} />{t('instances.import')}</button>
            <button role="menuitem" onclick={() => { menu = null; app.navigate({ page: 'modpacks' }); }}><Icon name="download" size={15} />{t('instances.browseModpacks')}</button>
            <button role="menuitem" onclick={() => (menu = 'folder')}><Icon name="folder" size={15} />{t('instances.folders.new')}</button>
            <button role="menuitem" onclick={() => { menu = null; app.dialog = { kind: 'packs' }; }}>
              <Icon name="send" size={15} />{t('packs.title')}{#if packInvites > 0}<span class="invites">{packInvites}</span>{/if}
            </button>
          </div>
        {:else if menu === 'folder'}
          <form class="menu popup folder-form" onsubmit={(e) => { e.preventDefault(); createFolder(); }} in:pop={{ origin: 'top right', scale: 0.96, y: -6, duration: DUR.med }}>
            <!-- svelte-ignore a11y_autofocus -->
            <span class="field"><input bind:value={folderName} maxlength="40" placeholder={t('instances.folders.namePlaceholder')} aria-label={t('instances.folders.name')} autofocus /></span>
            <button class="btn btn-grad sm" disabled={!folderName.trim()}>{t('instances.folders.create')}</button>
            <small>{t('instances.folders.hint')}</small>
          </form>
        {/if}
      </div>
    </div>

    <div class="scroll">
    {#if recent.length}
      <h2 class="sec">{t('instances.recentTitle')}</h2>
      <div class="grid" style="--min: {tileMin}px; --k: {size}" in:fadeOnly={{ duration: 160 }}>
        {#each recent as i (i.id)}
          <div
            class="card"
            role="button"
            tabindex="0"
            aria-label={t('instances.open', { name: i.name })}
            style="background-image: {art(i)}"
            onclick={() => open(i.id)}
            onkeydown={(e) => e.key === 'Enter' && open(i.id)}
            oncontextmenu={(e) => oncontextmenu(e, i.id)}>
            {@render tileBody(i)}
          </div>
        {/each}
      </div>
      <h2 class="sec">{t('instances.allTitle')}</h2>
    {/if}

    {#if list.length === 0}
      <p class="none">{query.trim() ? t('instances.noMatch', { query: query.trim() }) : t('instances.folders.empty')}</p>
    {:else if view === 'grid'}
      {#each groups as group (group.folder?.id ?? '')}
      {#if groups.length > 1}{@render folderHead(group.folder, group.items.length)}{/if}
      {#if !group.folder?.collapsed}
      <div class="grid" style="--min: {tileMin}px; --k: {size}" in:fadeOnly={{ duration: 160 }}>
        {#each group.items as i (i.id)}
          <div
            class="card"
            class:dragging={dragId === i.id}
            class:draggable={canDrag}
            role="button"
            tabindex="0"
            draggable={canDrag}
            aria-label={t('instances.open', { name: i.name })}
            style="background-image: {art(i)}"
            onclick={() => open(i.id)}
            onkeydown={(e) => e.key === 'Enter' && open(i.id)}
            oncontextmenu={(e) => oncontextmenu(e, i.id)}
            ondragstart={(e) => ondragstart(e, i.id)}
            ondragover={(e) => ondragover(e, i.id)}
            ondrop={(e) => { e.preventDefault(); finishDrag(); }}
            ondragend={finishDrag}
            animate:flip={{ duration: flipMs }}>
            {@render tileBody(i)}
          </div>
        {/each}
      </div>
      {/if}
      {/each}
    {:else}
      <section class="list" style="--rh: {rowHeight}px; --k: {size}" in:fadeOnly={{ duration: 160 }}>
        <div class="lrow hd">
          <span></span>
          {#each columns as c (c.label)}
            {#if c.key}
              <button class:on={sort === c.key} onclick={() => setSort(c.key!)}>{t(c.label)}{sort === c.key ? ' ↓' : ''}</button>
            {:else}
              <span>{t(c.label)}</span>
            {/if}
          {/each}
          <span></span>
        </div>
        {#each groups as group (group.folder?.id ?? '')}
        {#if groups.length > 1}{@render folderHead(group.folder, group.items.length)}{/if}
        {#if !group.folder?.collapsed}
        <div class="rows">
          {#each group.items as i (i.id)}
            <div
              class="lrow"
              class:dragging={dragId === i.id}
              class:draggable={canDrag}
              role="button"
              tabindex="0"
              draggable={canDrag}
              aria-label={t('instances.open', { name: i.name })}
              onclick={() => open(i.id)}
              onkeydown={(e) => e.key === 'Enter' && open(i.id)}
              oncontextmenu={(e) => oncontextmenu(e, i.id)}
              ondragstart={(e) => ondragstart(e, i.id)}
              ondragover={(e) => ondragover(e, i.id)}
              ondrop={(e) => { e.preventDefault(); finishDrag(); }}
              ondragend={finishDrag}
              animate:flip={{ duration: flipMs }}>
              <span class="thumb" style="background-image: {art(i)}">
                {#if i.hasIcon}<img src={i.iconUrl} alt="" draggable="false" />{/if}
              </span>
              <span class="nm">
                <b class="truncate">{i.name}{#if sharedOf.get(i.id)}<span class="shared-mark" title={sharedOf.get(i.id)!.pack.role === 'owner' ? t('instances.sharedByYou', { count: sharedOf.get(i.id)!.pack.members.length }) : t('instances.sharedFrom', { name: sharedOf.get(i.id)!.pack.owner.name })}><Icon name="send" size={11} /></span>{/if}</b>
                <small class="truncate">{badge(i)}</small>
              </span>
              <span class="c m">{i.minecraftVersion}</span>
              <span class="c">{loaderName(i.loader)}</span>
              <span class="c m">{i.modCount || '–'}</span>
              <span class="c m">{i.totalSeconds ? duration(i.totalSeconds) : '–'}</span>
              <span class="c">{i.lastPlayed ? ago(i.lastPlayed) : t('instances.never')}</span>
              <span class="ac">
                <button
                  class="icon-btn"
                  class:stop={app.running.includes(i.id)}
                  aria-label={app.running.includes(i.id) ? t('home.stopGame') : t('common.play')}
                  onclick={(e) => { e.stopPropagation(); playOrStop(i); }}>
                  <Icon name={app.running.includes(i.id) ? 'stop' : 'play'} size={14} />
                </button>
              </span>
            </div>
          {/each}
        </div>
        {/if}
        {/each}
      </section>
    {/if}
    </div>
  {/if}

  {#if contextMenu}
    {@const current = folderOf.get(contextMenu.id) ?? null}
    <div class="menu popup ctx" role="menu" tabindex="-1" style="left: {contextMenu.x}px; top: {contextMenu.y}px" in:pop={{ scale: 0.96, duration: DUR.fast }}>
      <span class="ctx-title">{t('instances.folders.moveTo')}</span>
      {#each folders as f (f.id)}
        <button class="menu-item" class:active={current === f.id} role="menuitem" disabled={current === f.id} onclick={() => moveToFolder(contextMenu!.id, f.id)}><Icon name="folder" size={14} />{f.name}</button>
      {/each}
      {#if current}
        <div class="menu-sep"></div>
        <button class="menu-item" role="menuitem" onclick={() => moveToFolder(contextMenu!.id, null)}><Icon name="x" size={14} />{t('instances.folders.remove')}</button>
      {/if}
      <form class="ctx-new" onsubmit={(e) => { e.preventDefault(); const id = contextMenu!.id; contextMenu = null; createFolder(id); }}>
        <span class="field"><input bind:value={folderName} maxlength="40" placeholder={t('instances.folders.newWith')} aria-label={t('instances.folders.name')} /></span>
      </form>
    </div>
  {/if}

  <DropOverlay icon="import" hint={t('instances.dropHint')} accept={(f) => /\.(mrpack|zip)$/i.test(f.name)} {ondrop} />
</div>

<style>
  .page {
    position: relative;
    height: 100%;
    padding: 10px 32px 20px;
    display: flex;
    flex-direction: column;
    gap: 18px;
  }
  .sec {
    margin: 0 0 -8px;
    font-size: 11.5px;
    font-weight: 600;
    letter-spacing: 0.1em;
    text-transform: uppercase;
    color: var(--muted);
  }
  .pw {
    position: relative;
    flex-shrink: 0;
  }
  .shared-badge {
    position: absolute;
    top: 8px;
    right: 8px;
    z-index: 2;
    height: 22px;
    padding: 0 8px;
    border: 0;
    border-radius: 6px;
    display: inline-flex;
    align-items: center;
    gap: 5px;
    background: color-mix(in srgb, var(--accent-from) 70%, rgba(10, 11, 13, 0.6));
    backdrop-filter: blur(6px);
    color: #fff;
    font-size: 11px;
    font-weight: 600;
    cursor: pointer;
  }
  .shared-mark {
    margin-left: 6px;
    color: var(--accent-text);
    vertical-align: -1px;
  }
  .invites {
    margin-left: auto;
    min-width: 18px;
    height: 18px;
    padding: 0 5px;
    border-radius: 9px;
    background: var(--accent-from);
    color: #fff;
    font-size: 11px;
    font-weight: 700;
    display: inline-flex;
    align-items: center;
    justify-content: center;
  }
  .dot-mark {
    position: absolute;
    top: -3px;
    right: -3px;
    width: 10px;
    height: 10px;
    border-radius: 5px;
    background: var(--accent-from);
    box-shadow: 0 0 0 2px var(--panel);
  }
  .pw > .btn {
    position: relative;
  }
  .folder-form {
    position: absolute;
    top: calc(100% + 6px);
    right: 0;
    z-index: 20;
    width: 260px;
    padding: 12px;
    display: grid;
    gap: 8px;
  }
  .folder-form .field,
  .ctx-new .field {
    height: 34px;
  }
  .folder-form small {
    font-size: 11.5px;
    line-height: 1.4;
    color: var(--muted-2);
  }
  .folder-head {
    display: flex;
    align-items: center;
    gap: 8px;
    margin: 4px 0 -6px;
    padding: 6px 8px;
    border-radius: 8px;
    color: var(--muted);
    transition: background 0.15s;
  }
  .folder-head.drop {
    background: var(--accent-soft-strong);
    color: var(--accent-text);
  }
  .collapse {
    border: 0;
    background: none;
    color: inherit;
    display: flex;
    cursor: pointer;
    padding: 2px;
  }
  .fname {
    border: 0;
    background: none;
    color: var(--text-strong);
    font: inherit;
    font-size: 13px;
    font-weight: 700;
    letter-spacing: 0.04em;
    text-transform: uppercase;
    cursor: pointer;
    padding: 0;
  }
  .fname.plain {
    color: var(--muted);
    cursor: default;
  }
  .rename {
    height: 30px;
    width: 220px;
  }
  .filters .folder-chip {
    display: inline-flex;
    align-items: center;
    gap: 5px;
  }
  .ctx {
    position: fixed;
    z-index: 60;
    min-width: 220px;
  }
  .ctx-title {
    padding: 4px 8px 6px;
    font-size: 11px;
    font-weight: 600;
    letter-spacing: 0.08em;
    text-transform: uppercase;
    color: var(--muted-2);
  }
  .ctx-new {
    margin-top: 6px;
  }
  .pw .menu {
    position: absolute;
    top: calc(100% + 6px);
    right: 0;
    z-index: 20;
    min-width: 190px;
    padding: 10px;
    display: grid;
    gap: 10px;
  }
  .pw .menu.items {
    padding: 6px;
    gap: 2px;
  }
  .pw .menu.items button {
    display: flex;
    align-items: center;
    gap: 10px;
    height: 36px;
    padding: 0 10px;
    border: 0;
    border-radius: var(--radius-s);
    background: transparent;
    color: var(--text);
    font-size: 13.5px;
    font-weight: 600;
    text-align: left;
    cursor: pointer;
  }
  .pw .menu.items button:hover {
    background: rgba(255, 255, 255, 0.08);
  }
  .tags {
    display: flex;
    align-items: center;
    gap: 6px;
    min-width: 0;
    overflow: hidden;
    white-space: nowrap;
  }
  .tag {
    font-size: 11px;
    font-weight: 600;
    padding: 2px 7px;
    border-radius: 6px;
    background: rgba(255, 255, 255, 0.14);
    color: var(--text);
  }
  .toolbar {
    display: flex;
    align-items: center;
    gap: 14px;
    white-space: nowrap;
  }
  /* Auswahl, Ansicht und "Neue Instanz" gleich hoch */
  .toolbar :global(.trigger.field),
  .toolbar :global(.btn),
  .toolbar :global(.btn-tool) {
    height: 40px;
  }
  .filters {
    display: flex;
    gap: 14px;
    min-width: 0;
    overflow: hidden;
  }
  .filters button {
    padding: 0;
    border: 0;
    background: transparent;
    font-family: var(--display);
    font-weight: 600;
    font-size: 14px;
    letter-spacing: 0.08em;
    text-transform: uppercase;
    color: var(--faint);
    cursor: pointer;
  }
  .filters button:hover {
    color: var(--text);
  }
  .filters button.on {
    color: var(--text-strong);
  }
  .none {
    color: var(--muted);
    padding: 40px 0;
    text-align: center;
  }
  /* Kacheln, Ordner und Liste scrollen gemeinsam; so behält jede Kachel ihre Höhe */
  .scroll {
    flex-grow: 1;
    min-height: 0;
    overflow-y: auto;
    overflow-x: hidden;
    display: flex;
    flex-direction: column;
    gap: 18px;
    padding: 6px 6px 10px;
    margin: -6px -6px 0;
  }
  .scroll > * {
    flex-shrink: 0;
  }
  .grid {
    display: grid;
    grid-template-columns: repeat(auto-fill, minmax(var(--min), 1fr));
    grid-auto-rows: max-content;
    gap: calc(12px + var(--k) * 10px);
    align-content: start;
  }
  .card {
    position: relative;
    aspect-ratio: 16 / 9;
    border-radius: var(--radius-m);
    overflow: hidden;
    background-size: cover;
    background-position: center;
    box-shadow: 0 10px 26px rgba(0, 0, 0, 0.5);
    cursor: pointer;
    transition: transform var(--dur-med) var(--ease-out), box-shadow var(--dur-med) ease;
  }
  .card.draggable {
    cursor: grab;
  }
  .card.dragging,
  .lrow.dragging {
    opacity: 0.45;
  }
  .card::after {
    content: '';
    position: absolute;
    inset: 0;
    background: linear-gradient(0deg, rgba(8, 9, 11, 0.92) 0%, rgba(8, 9, 11, 0.2) 55%, transparent 75%);
  }
  .card:hover {
    transform: translateY(-4px);
    box-shadow: 0 0 0 2px var(--text-strong), 0 16px 30px rgba(0, 0, 0, 0.6);
  }
  .badge {
    position: absolute;
    top: 10px;
    left: 10px;
    z-index: 1;
    font-size: 11.5px;
    font-weight: 700;
    color: var(--text-strong);
    background: rgba(10, 11, 13, 0.65);
    padding: 3px 9px;
    border-radius: var(--radius-s);
    backdrop-filter: blur(6px);
  }
  .badge.live {
    background: var(--green);
    color: #0b130e;
  }
  .info {
    position: absolute;
    left: 14px;
    right: 14px;
    bottom: 12px;
    z-index: 1;
    display: flex;
    align-items: flex-end;
    gap: 10px;
  }
  .txt {
    flex: 1;
    min-width: 0;
    display: grid;
    gap: 3px;
  }
  .name {
    font-family: var(--display);
    font-weight: 700;
    font-size: calc(17px + var(--k) * 11px);
    line-height: 1;
    text-transform: uppercase;
    color: var(--text-strong);
    white-space: nowrap;
    overflow: hidden;
    text-overflow: ellipsis;
  }
  .txt small {
    font-size: 12px;
    color: var(--muted);
    white-space: nowrap;
    overflow: hidden;
    text-overflow: ellipsis;
  }
  .pl {
    width: 38px;
    height: 38px;
    padding: 0;
    border: 0;
    border-radius: 50%;
    display: grid;
    place-items: center;
    background: var(--text-strong);
    color: #0d0d0f;
    cursor: pointer;
    flex-shrink: 0;
    opacity: 0;
    transform: scale(0.9);
    transition: opacity var(--dur-fast) ease, transform var(--dur-fast) ease;
  }
  .pl.stop {
    background: var(--green);
    opacity: 1;
    transform: none;
  }
  .card:hover .pl,
  .card:focus-within .pl {
    opacity: 1;
    transform: none;
  }
  .list {
    display: flex;
    flex-direction: column;
    border-radius: var(--radius-l);
    background: var(--glass);
    border: 1px solid var(--line);
    overflow: hidden;
  }
  .rows {
    overflow-y: auto;
    min-height: 0;
  }
  .lrow {
    --th: calc(48px + var(--k) * 80px);
    display: grid;
    grid-template-columns: var(--th) minmax(0, 1fr) 70px 90px 56px 90px 110px 44px;
    gap: 14px;
    align-items: center;
    height: var(--rh);
    padding: 0 14px;
    border-bottom: 1px solid var(--line);
    cursor: pointer;
  }
  .rows .lrow:last-child {
    border-bottom: 0;
  }
  .lrow:not(.hd):hover {
    background: rgba(255, 255, 255, 0.05);
  }
  .lrow.hd {
    height: 40px;
    cursor: default;
    font-family: var(--display);
    font-weight: 600;
    font-size: 13px;
    letter-spacing: 0.08em;
    text-transform: uppercase;
    color: var(--faint);
    white-space: nowrap;
  }
  .lrow.hd button {
    padding: 0;
    border: 0;
    background: transparent;
    text-align: left;
    color: inherit;
    font: inherit;
    letter-spacing: inherit;
    text-transform: inherit;
    cursor: pointer;
  }
  .lrow.hd button:hover,
  .lrow.hd button.on {
    color: var(--text-strong);
  }
  .thumb {
    position: relative;
    display: block;
    width: var(--th);
    aspect-ratio: 16 / 9;
    max-width: 100%;
    border-radius: 4px;
    background-size: cover;
    background-position: center;
  }
  .thumb img {
    position: absolute;
    left: 4px;
    bottom: 4px;
    width: 40%;
    max-width: 30px;
    aspect-ratio: 1;
    border-radius: 4px;
    object-fit: cover;
    box-shadow: 0 2px 6px rgba(0, 0, 0, 0.5);
  }
  .lrow.draggable {
    cursor: grab;
  }
  .ico {
    width: calc(30px + var(--k) * 14px);
    height: calc(30px + var(--k) * 14px);
    border-radius: var(--radius-s);
    object-fit: cover;
    flex-shrink: 0;
    box-shadow: 0 4px 12px rgba(0, 0, 0, 0.5);
  }
  .nm {
    min-width: 0;
    display: grid;
    gap: 2px;
  }
  .nm b {
    font-weight: 600;
    font-size: calc(14px + var(--k) * 10px);
    color: var(--text-strong);
  }
  .nm small {
    font-size: 12px;
    color: var(--muted);
  }
  .c {
    font-size: 13px;
    color: var(--muted);
    white-space: nowrap;
  }
  .c.m {
    font-family: var(--mono);
    font-size: 12.5px;
  }
  .ac {
    display: flex;
    justify-content: flex-end;
  }
  .ac .icon-btn.stop {
    background: var(--green);
    color: #0b130e;
  }
  .empty {
    flex-grow: 1;
    display: flex;
    flex-direction: column;
    align-items: center;
    justify-content: center;
    gap: 12px;
    text-align: center;
  }
  .empty h2 {
    font-size: 32px;
  }
  .empty p {
    max-width: 420px;
    color: var(--muted);
    line-height: 1.5;
  }
  @media (max-width: 1240px) {
    .filters {
      display: none;
    }
  }
</style>
