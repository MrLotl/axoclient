<script lang="ts">
  import { onMount, untrack } from 'svelte';
  import Icon from '../../lib/components/Icon.svelte';
  import Segmented from '../../lib/components/Segmented.svelte';
  import Select from '../../lib/components/Select.svelte';
  import ProjectProfile from '../../lib/components/ProjectProfile.svelte';
  import PageSizeSwitch from '../../lib/components/PageSizeSwitch.svelte';
  import { pageSize } from '../../lib/stores/pageSize.svelte';
  import { cardSize } from '../../lib/stores/cardSize.svelte';
  import { app } from '../../lib/stores/app.svelte';
  import { call, on } from '../../lib/bridge/bridge';
  import { t } from '../../lib/i18n';
  import { compactNumber, ago } from '../../lib/util/format';
  import type { ContentProject, ContentType, ContentVersion, Instance, JobInfo, SearchPage, SearchSort, ServerAddon, ServerView } from '../../lib/types';

  let {
    instance = null,
    server = null,
    type,
    installed,
    world = null,
    toolbarTarget = undefined,
    oninstalled = undefined
  }: {
    instance?: Instance | null;
    server?: ServerView | null;
    type: ContentType | 'dataPack';
    installed: { projectId: string | null }[];
    world?: string | null;
    toolbarTarget?: HTMLElement;
    oninstalled?: (list: ServerAddon[]) => void;
  } = $props();
  const isDatapack = $derived(type === 'dataPack');
  const serverMods = $derived(server?.software === 'fabric');

  const kind = $derived(server && !serverMods ? 'plugin' : type === 'mod' ? 'mod' : type === 'resourcePack' ? 'resourcePack' : type === 'dataPack' ? 'dataPack' : 'shaderPack');
  const key = $derived(type === 'mod' ? 'mods' : type === 'resourcePack' ? 'packs' : type === 'dataPack' ? 'datapacks' : 'shaders');
  const searchLabel = $derived(server ? t(`localServers.addons.search.${serverMods ? 'mods' : 'plugins'}`) : t(`content.${key}.search`));

  let source = $state(untrack(() => server) ? 'modrinth' : (app.ui?.contentSource.addMods ?? 'modrinth'));
  let sort = $state<SearchSort>(app.ui?.sort.addMods ?? 'popular');
  let query = $state('');
  let picked = $state<string[]>([]);
  let page = $state(0);
  let result = $state<SearchPage | null>(null);
  let loading = $state(false);
  let installing = $state<Record<string, 'busy' | 'done'>>({});
  let versionsFor = $state<string | null>(null);
  let versions = $state<ContentVersion[]>([]);
  let profileFor = $state<ContentProject | null>(null);
  let timer: ReturnType<typeof setTimeout> | undefined;
  let latestRequest = 0;

  const VIEW_KEY = 'axo.addContent.view';
  let view = $state<'list' | 'grid'>(readView());
  const cards = $derived(view === 'grid');

  function readView(): 'list' | 'grid' {
    try {
      return localStorage.getItem(VIEW_KEY) === 'list' ? 'list' : 'grid';
    } catch {
      return 'grid';
    }
  }

  function saveView(value: string) {
    try {
      localStorage.setItem(VIEW_KEY, value);
    } catch {
    }
    fit = measureFit();
    search();
  }

  const cardMinWidth = $derived(Math.round(200 + cardSize.value * 120));
  const CARD_GAP = 14;
  const CARD_BODY_ESTIMATE = 176;
  let listEl = $state<HTMLElement>();
  let fit = $state<number | null>(null);
  let resizeTimer: ReturnType<typeof setTimeout> | undefined;

  const perPage = $derived(cards && fit ? Math.min(fit, source === 'curseforge' ? 50 : 100) : pageSize.for(source));

  function measureFit(): number | null {
    if (!listEl || !cards) {
      return null;
    }
    const width = listEl.clientWidth;
    const height = listEl.clientHeight;
    if (width <= 0 || height <= 0) {
      return null;
    }
    const columns = Math.max(1, Math.floor((width + CARD_GAP) / (cardMinWidth + CARD_GAP)));
    const columnWidth = (width - CARD_GAP * (columns - 1)) / columns;
    const rendered = [...listEl.querySelectorAll<HTMLElement>('.card')].map((c) => c.offsetHeight);
    const cardHeight = rendered.length ? Math.max(...rendered) : (columnWidth * 7) / 16 + CARD_BODY_ESTIMATE;
    const rows = Math.max(1, Math.floor((height + CARD_GAP) / (cardHeight + CARD_GAP)));
    return columns * rows;
  }

  function refit() {
    const next = measureFit();
    if (next === null || next === fit) {
      return;
    }
    const firstShown = page * perPage;
    fit = next;
    page = Math.floor(firstShown / perPage);
    search(false, false);
  }

  function scheduleRefit() {
    clearTimeout(resizeTimer);
    resizeTimer = setTimeout(refit, 150);
  }

  $effect(() => {
    if (!listEl) {
      return;
    }
    const observer = new ResizeObserver(scheduleRefit);
    observer.observe(listEl);
    return () => {
      observer.disconnect();
      clearTimeout(resizeTimer);
    };
  });

  $effect(() => {
    void cardMinWidth;
    requestAnimationFrame(scheduleRefit);
  });

  $effect(() => {
    if (result && cards) {
      requestAnimationFrame(scheduleRefit);
    }
  });

  const installedProjects = $derived(new Set(installed.map((i) => i.projectId).filter(Boolean)));

  const categories: Record<string, string[]> = {
    mod: ['optimization', 'utility', 'adventure', 'technology', 'magic', 'decoration', 'storage', 'worldgen', 'library', 'equipment', 'food', 'mobs'],
    resourcePack: ['vanilla-like', 'realistic', 'simplistic', 'cartoon', 'decoration', 'combat', 'gui', 'tweaks'],
    shaderPack: ['vanilla-like', 'realistic', 'fantasy', 'semi-realistic', 'cartoon', 'potato', 'low', 'medium', 'high'],
    dataPack: ['worldgen', 'adventure', 'game-mechanics', 'utility', 'mobs', 'equipment', 'magic', 'decoration'],
    plugin: ['management', 'utility', 'economy', 'game-mechanics', 'social', 'minigame', 'adventure', 'optimization', 'worldgen', 'technology', 'library']
  };

  async function search(reset = true, toTop = true) {
    if (reset) {
      page = 0;
    }
    clearTimeout(timer);
    loading = true;
    const request = ++latestRequest;
    try {
      const sortBy = query.trim() && sort === 'popular' ? 'relevance' : sort;
      const next = server
        ? await call<SearchPage>('localServers.searchAddons', { id: server.id, text: query, sort: sortBy, categories: picked, page, pageSize: perPage })
        : await call<SearchPage>('content.search', {
            source,
            kind,
            text: query,
            minecraft: instance?.minecraft.version,
            loader: type === 'mod' ? instance?.loader.type : null,
            categories: picked,
            sort: sortBy,
            page,
            pageSize: perPage
          });
      if (request === latestRequest) {
        result = next;
        if (toTop) {
          listEl?.scrollTo({ top: 0 });
        }
      }
    } catch (e) {
      if (request === latestRequest) {
        app.error(e);
        result = { items: [], total: 0 };
      }
    } finally {
      if (request === latestRequest) {
        loading = false;
      }
    }
  }

  onMount(() => {
    fit = measureFit();
    search();
    return on<JobInfo>('job.changed', (job) => {
      if (!instance || job.kind !== (isDatapack ? 'datapack.install' : 'content.install') || job.subject !== instance.id || job.state === 'running') {
        return;
      }
      for (const [id, state] of Object.entries(installing)) {
        if (state !== 'busy') {
          continue;
        }
        if (job.state === 'succeeded') {
          installing[id] = 'done';
        } else {
          delete installing[id];
        }
      }
    });
  });

  function onQuery() {
    clearTimeout(timer);
    timer = setTimeout(() => search(), 300);
  }

  function onQueryKey(e: KeyboardEvent) {
    if (e.key === 'Enter') {
      e.preventDefault();
      search();
    } else if (e.key === 'Escape' && query) {
      e.preventDefault();
      e.stopPropagation();
      clearQuery();
    }
  }

  let queryInput = $state<HTMLInputElement>();

  function clearQuery() {
    query = '';
    search();
    queryInput?.focus();
  }

  function toggleCategory(next: string) {
    picked = picked.includes(next) ? picked.filter((c) => c !== next) : [...picked, next];
    search();
  }

  function clearCategories() {
    if (picked.length === 0) {
      return;
    }
    picked = [];
    search();
  }

  function resetFilters() {
    query = '';
    picked = [];
    search();
  }

  function changeSource(next: string) {
    if (next === 'curseforge' && !app.curseForge) {
      source = 'modrinth';
      app.toast(t('content.curseForgeSoon'));
      return;
    }
    search();
  }

  async function install(project: ContentProject, versionId: string | null = null) {
    installing[project.id] = 'busy';
    versionsFor = null;
    try {
      if (server) {
        const list = await call<ServerAddon[]>('localServers.installAddon', { id: server.id, projectId: project.id, versionId });
        installing[project.id] = 'done';
        oninstalled?.(list);
        app.toast(t('localServers.addons.installed', { name: project.title }), 'success');
      } else if (isDatapack) {
        await call('datapacks.install', { instanceId: instance?.id, world, source, projectId: project.id, versionId });
      } else {
        await call('content.install', { instanceId: instance?.id, type, source, projectId: project.id, versionId });
      }
    } catch (e) {
      delete installing[project.id];
      app.error(e);
    }
  }

  async function openVersions(project: ContentProject) {
    if (versionsFor === project.id) {
      versionsFor = null;
      return;
    }
    versionsFor = project.id;
    versions = [];
    try {
      versions = await call<ContentVersion[]>('content.projectVersions', { source, projectId: project.id, instanceId: instance?.id, kind });
    } catch (e) {
      app.error(e);
    }
  }

  function moveTo(node: HTMLElement, target: HTMLElement | undefined) {
    const home = node.parentElement;
    function place(next: HTMLElement | undefined) {
      (next ?? home)?.appendChild(node);
    }
    place(target);
    return {
      update: place,
      destroy() {
        node.remove();
      }
    };
  }

  const webLabel = $derived(t('content.onSource', { source: source === 'curseforge' ? 'CurseForge' : 'Modrinth' }));
  const pages = $derived(result ? Math.ceil(result.total / perPage) : 0);
</script>

{#snippet actionsFor(p: ContentProject, state: 'busy' | 'done' | undefined)}
  <div class="act-row">
    {#if state === 'done'}
      <span class="installed"><Icon name="check" size={13} />{installedProjects.has(p.id) ? t('content.installed') : t('content.added')}</span>
    {:else if state === 'busy'}
      <button class="btn btn-secondary sm" disabled><span class="spinner"></span>{t('content.installingShort')}</button>
    {:else if server}
      <button class="btn btn-secondary sm" onclick={() => install(p)}><Icon name="download" size={13} stroke={1.8} />{t('content.install')}</button>
    {:else}
      <div class="split">
        <button class="btn btn-secondary sm" onclick={() => install(p)}><Icon name="download" size={13} stroke={1.8} />{t('content.install')}</button>
        <button class="btn btn-secondary sm more" aria-label={t('content.versions')} aria-expanded={versionsFor === p.id} onclick={() => openVersions(p)}><Icon name="chevronDown" size={13} /></button>
      </div>
      {#if versionsFor === p.id}
        <div class="menu versions" role="menu">
          {#each versions.slice(0, 12) as v (v.id)}
            <button class="menu-item" role="menuitem" onclick={() => install(p, v.id)}>
              <span class="truncate grow">{v.versionNumber}</span>
              {#if v.channel !== 'release'}<span class="chip">{v.channel === 'beta' ? 'Beta' : 'Alpha'}</span>{/if}
              {#if v === versions[0]}<span class="chip accent">{t('content.newest')}</span>{/if}
            </button>
          {:else}
            <span class="hint" style="padding: 10px">{t('common.loading')}</span>
          {/each}
        </div>
      {/if}
    {/if}
    <button class="icon-btn" aria-label={webLabel} title={webLabel} onclick={() => call('shell.openUrl', { url: p.webUrl })}><Icon name="external" size={14} /></button>
  </div>
{/snippet}

<div class="browser">
  <div class="search-home">
  <div class="search-row" class:moved={!!toolbarTarget} use:moveTo={toolbarTarget}>
    <label class="field">
      <span style="color: var(--muted-2); display: flex"><Icon name="search" /></span>
      <input bind:this={queryInput} bind:value={query} oninput={onQuery} onkeydown={onQueryKey} placeholder={searchLabel} aria-label={searchLabel} data-autofocus />
      {#if loading && result}
        <span class="spinner dark field-spinner" aria-hidden="true"></span>
      {/if}
      {#if query}
        <button class="icon-btn flat small" aria-label={t('common.clearSearch')} title={t('common.clearSearch')} onclick={clearQuery}><Icon name="x" size={12} /></button>
      {/if}
    </label>
    <Select
      bind:value={sort}
      label={t('content.sort')}
      size="sm"
      width="170px"
      options={(['popular', 'relevance', 'newest', 'updated'] as const).map((k) => ({ value: k, label: t(`content.sorts.${k}`) }))}
      onchange={() => { app.updateUiState({ sortAddMods: sort }); search(); }} />
    {#if !server}
    <Segmented
      bind:value={source}
      label={t('content.source')}
      options={[
        { value: 'modrinth', label: 'Modrinth' },
        { value: 'curseforge', label: app.curseForge ? 'CurseForge' : `CurseForge · ${t('common.comingSoon')}` }
      ]}
      onchange={changeSource} />
    {/if}
    <Segmented bind:value={view} label={t('common.view')} onchange={saveView}
      options={[{ value: 'grid', icon: 'grid', aria: t('common.gridView') }, { value: 'list', icon: 'list', aria: t('common.listView') }]} />
  </div>
  </div>

  <div class="cats" role="group" aria-label={t('content.categories')}>
    <button class="cat" aria-pressed={picked.length === 0} class:on={picked.length === 0} title={picked.length ? t('content.clearCategories') : undefined} onclick={clearCategories}>{t('common.all')}</button>
    {#each categories[kind] ?? [] as c (c)}
      <button class="cat" aria-pressed={picked.includes(c)} class:on={picked.includes(c)} onclick={() => toggleCategory(c)}>{#if picked.includes(c)}<Icon name="check" size={12} stroke={2.4} />{/if}{t(`categories.${c}`)}</button>
    {/each}
  </div>

  <div class="list" class:loading class:cards bind:this={listEl} style="--min: {cardMinWidth}px">
    {#if result}
      {#each result.items as p (p.id)}
        {@const state = installedProjects.has(p.id) ? 'done' : installing[p.id]}
        {#if cards}
          <article class="card" class:menu-open={versionsFor === p.id}>
            <button class="thumb" aria-label={t('profile.openNamed', { name: p.title })} onclick={() => (profileFor = p)}>
              {#if p.imageUrl}<img class="banner" src={p.imageUrl} alt="" loading="lazy" />{:else if p.iconUrl}<img class="banner blur" src={p.iconUrl} alt="" loading="lazy" />{/if}
              {#if p.iconUrl}<img class="c-icon" src={p.iconUrl} alt="" loading="lazy" />{:else}<span class="c-icon blank"><Icon name="puzzle" /></span>{/if}
            </button>
            <div class="c-info">
              <h3 class="truncate"><button class="p-link" title={t('profile.openNamed', { name: p.title })} onclick={() => (profileFor = p)}>{p.title}</button></h3>
              {#if p.author}<span class="by truncate">{t('content.by', { author: p.author })}</span>{/if}
              <p class="desc">{p.description}</p>
              <div class="p-meta">
                <span><Icon name="download" size={12} />{compactNumber(p.downloads)}</span>
                {#if p.updated}<span><Icon name="clock" size={12} />{ago(p.updated)}</span>{/if}
              </div>
            </div>
            <div class="c-actions p-actions">{@render actionsFor(p, state)}</div>
          </article>
        {:else}
          <article class="item">
            <button class="p-icon-btn" aria-label={t('profile.openNamed', { name: p.title })} onclick={() => (profileFor = p)}>
              {#if p.iconUrl}<img class="p-icon" src={p.iconUrl} alt="" loading="lazy" />{:else}<span class="p-icon blank"><Icon name="puzzle" /></span>{/if}
            </button>
            <div class="p-text">
              <div class="p-title"><button class="p-link truncate" title={t('profile.openNamed', { name: p.title })} onclick={() => (profileFor = p)}>{p.title}</button>{#if p.author}<span class="by">{t('content.by', { author: p.author })}</span>{/if}</div>
              <p class="desc">{p.description}</p>
              <div class="p-meta">
                <span><Icon name="download" size={12} />{compactNumber(p.downloads)}</span>
                {#if p.updated}<span><Icon name="clock" size={12} />{ago(p.updated)}</span>{/if}
                {#each p.categories.slice(0, 3) as c (c)}<span class="chip">{t(`categories.${c}`)}</span>{/each}
              </div>
            </div>
            <div class="p-actions">{@render actionsFor(p, state)}</div>
          </article>
        {/if}
      {:else}
        <div class="none">
          <p>{picked.length || query.trim() ? t('content.nothingFoundFiltered') : t('content.nothingFound')}</p>
          {#if picked.length || query.trim()}
            <button class="btn btn-secondary" onclick={resetFilters}><Icon name="x" size={13} />{t('content.resetFilters')}</button>
          {/if}
        </div>
      {/each}
    {:else}
      {#each Array(cards ? 8 : 6) as _, i (i)}
        <div class="skeleton" class:skel-card={cards} class:skel-item={!cards} style="animation-delay: {i * 60}ms"></div>
      {/each}
    {/if}
  </div>

  <div class="pager">
    {#if result && result.total > 0}
      <span class="pager-start">{t('content.results', { count: result.total })}</span>
    {/if}
    {#if result && pages > 1}
      <button class="icon-btn" disabled={page === 0} aria-label={t('content.prevPage')} onclick={() => { page--; search(false); }}><Icon name="chevronLeft" /></button>
      <span>{t('content.page', { page: page + 1, pages })}</span>
      <button class="icon-btn" disabled={page + 1 >= pages} aria-label={t('content.nextPage')} onclick={() => { page++; search(false); }}><Icon name="chevronRight" /></button>
    {/if}
    {#if result && result.total > 0 && !cards}
      <span class="pager-end"><PageSizeSwitch onchange={() => search()} /></span>
    {/if}
  </div>
</div>

{#if profileFor}
  {@const shown = profileFor}
  <ProjectProfile
    {source}
    projectId={shown.id}
    kind={isDatapack ? 'dataPack' : kind === 'plugin' ? 'mod' : kind}
    instanceId={instance?.id ?? null}
    installed={installedProjects.has(shown.id) || installing[shown.id] === 'done'}
    installing={installing[shown.id] === 'busy'}
    oninstall={(versionId) => install(shown, versionId)}
    onclose={() => (profileFor = null)} />
{/if}

<style>
  .browser {
    flex-grow: 1;
    min-height: 0;
    display: flex;
    flex-direction: column;
    gap: 12px;
  }
  .search-row {
    flex-shrink: 0;
    display: flex;
    flex-wrap: wrap;
    align-items: center;
    gap: 10px;
  }
  .search-home {
    display: contents;
  }
  .search-row.moved {
    flex: 1 1 760px;
    min-width: 0;
    flex-wrap: nowrap;
  }
  .search-row.moved > :global(:not(label.field)) {
    animation: appear var(--dur-med) var(--ease-out);
  }
  @keyframes appear {
    from {
      opacity: 0;
    }
  }
  @media (prefers-reduced-motion: reduce) {
    .search-row.moved > :global(:not(label.field)) {
      animation: none;
    }
  }
  .search-row .field {
    flex: 1 1 260px;
    min-width: 160px;
    height: 36px;
  }
  .cats {
    flex-shrink: 0;
    display: flex;
    flex-wrap: wrap;
    gap: 6px;
  }
  .cat {
    height: 30px;
    padding: 0 13px;
    border: 1px solid var(--line);
    border-radius: 999px;
    background: var(--panel-2);
    color: var(--text-2);
    font-size: 12.5px;
    font-weight: 500;
    display: inline-flex;
    align-items: center;
    gap: 5px;
    cursor: pointer;
    transition: background var(--dur-fast) ease, color var(--dur-fast) ease;
  }
  .cat:hover {
    background: var(--panel-3);
    color: var(--text-strong);
  }
  .cat.on {
    border-color: var(--accent-ring);
    background: var(--accent-soft);
    color: var(--accent-text);
    font-weight: 600;
  }
  .list {
    flex-grow: 1;
    min-height: 0;
    overflow-y: auto;
    display: flex;
    flex-direction: column;
    gap: 8px;
    transition: opacity 0.15s ease;
  }
  .list.loading {
    opacity: 0.5;
  }
  .list.cards {
    scrollbar-gutter: stable;
    display: grid;
    grid-template-columns: repeat(auto-fill, minmax(var(--min), 1fr));
    grid-auto-rows: max-content;
    gap: 14px;
    align-content: start;
  }
  .list.cards .none {
    grid-column: 1 / -1;
  }
  .card {
    position: relative;
    border-radius: 12px;
    background: var(--panel-2);
    display: flex;
    flex-direction: column;
  }
  .card.menu-open {
    z-index: 5;
  }
  .thumb {
    position: relative;
    aspect-ratio: 16 / 7;
    padding: 0;
    border: 0;
    border-radius: 12px 12px 0 0;
    background: var(--field);
    overflow: hidden;
    cursor: pointer;
  }
  .thumb:hover {
    filter: brightness(1.1);
  }
  .banner {
    position: absolute;
    inset: 0;
    width: 100%;
    height: 100%;
    object-fit: cover;
  }
  .banner.blur {
    filter: blur(22px) saturate(1.3);
    opacity: 0.5;
    transform: scale(1.4);
  }
  .c-icon {
    position: absolute;
    left: 12px;
    bottom: 10px;
    width: 48px;
    height: 48px;
    border-radius: 12px;
    object-fit: cover;
    box-shadow: 0 6px 16px rgba(0, 0, 0, 0.4);
  }
  .c-icon.blank {
    display: flex;
    align-items: center;
    justify-content: center;
    background: var(--panel-3);
    color: var(--muted-2);
  }
  .c-info {
    padding: 12px 14px 4px;
    display: flex;
    flex-direction: column;
    gap: 4px;
    flex-grow: 1;
    min-width: 0;
  }
  h3 {
    font-size: 14.5px;
    font-weight: 600;
    color: var(--text-strong);
  }
  .c-actions {
    padding: 10px 14px 14px;
  }
  .p-link {
    max-width: 100%;
    padding: 0;
    border: 0;
    background: transparent;
    color: inherit;
    font: inherit;
    text-align: left;
    cursor: pointer;
  }
  .p-link:hover {
    color: var(--accent-text);
    text-decoration: underline;
    text-underline-offset: 3px;
  }
  .p-icon-btn {
    padding: 0;
    border: 0;
    border-radius: 10px;
    background: transparent;
    cursor: pointer;
    flex-shrink: 0;
  }
  .p-icon-btn:hover {
    filter: brightness(1.12);
  }
  .act-row {
    display: flex;
    align-items: center;
    gap: 6px;
  }
  .c-actions .act-row > :first-child {
    flex-grow: 1;
  }
  .c-actions .split > .btn:first-child {
    flex-grow: 1;
  }
  .c-actions .installed {
    justify-content: center;
  }
  .item {
    padding: 12px;
    border-radius: 12px;
    background: var(--panel-2);
    display: flex;
    gap: 12px;
    align-items: flex-start;
  }
  .p-icon {
    width: 56px;
    height: 56px;
    border-radius: 12px;
    object-fit: cover;
    flex-shrink: 0;
  }
  .p-icon.blank {
    display: flex;
    align-items: center;
    justify-content: center;
    background: var(--panel-3);
    color: var(--muted-2);
  }
  .p-text {
    flex-grow: 1;
    min-width: 0;
    display: flex;
    flex-direction: column;
    gap: 4px;
  }
  .p-title {
    display: flex;
    align-items: baseline;
    gap: 8px;
    font-size: 14.5px;
    font-weight: 600;
    color: var(--text-strong);
    min-width: 0;
  }
  .by {
    font-size: 12px;
    font-weight: 400;
    color: var(--muted-2);
    white-space: nowrap;
  }
  .desc {
    font-size: 12.5px;
    color: var(--muted);
    line-height: 1.45;
    display: -webkit-box;
    -webkit-line-clamp: 2;
    line-clamp: 2;
    -webkit-box-orient: vertical;
    overflow: hidden;
  }
  .p-meta {
    display: flex;
    align-items: center;
    flex-wrap: wrap;
    gap: 10px;
    font-size: 11.5px;
    color: var(--muted-2);
  }
  .p-meta > span:not(.chip) {
    display: flex;
    align-items: center;
    gap: 4px;
  }
  .p-actions {
    position: relative;
    flex-shrink: 0;
  }
  .split {
    display: flex;
    border-radius: 8px;
    background: var(--panel-4);
    overflow: hidden;
  }
  .split .btn {
    background: transparent;
    box-shadow: none;
    border-radius: 0;
    filter: none;
  }
  .split .btn:hover {
    background: rgba(255, 255, 255, 0.1);
  }
  .split .more {
    width: 28px;
    padding: 0;
    border-left: 1px solid rgba(255, 255, 255, 0.1);
  }
  .versions {
    position: absolute;
    right: 0;
    top: 38px;
    z-index: 10;
    width: 260px;
    max-height: 320px;
    overflow-y: auto;
  }
  .installed {
    height: 32px;
    padding: 0 12px;
    border-radius: 8px;
    background: var(--green-bg);
    color: var(--green);
    font-size: 12.5px;
    font-weight: 600;
    display: flex;
    align-items: center;
    gap: 6px;
  }
  .none {
    padding: 40px 0;
    display: flex;
    flex-direction: column;
    align-items: center;
    gap: 12px;
    text-align: center;
    color: var(--muted-2);
    font-size: 13px;
  }
  .field-spinner {
    width: 14px;
    height: 14px;
    border-width: 2px;
  }
  .skel-card {
    height: 300px;
    border-radius: 12px;
  }
  .skel-item {
    flex-shrink: 0;
    height: 80px;
    border-radius: 12px;
  }
  .pager {
    flex-shrink: 0;
    position: relative;
    min-height: 32px;
    display: flex;
    align-items: center;
    justify-content: center;
    gap: 12px;
    font-size: 12.5px;
    color: var(--muted);
  }
  .pager-start {
    position: absolute;
    left: 0;
    top: 50%;
    transform: translateY(-50%);
    color: var(--muted-2);
    font-variant-numeric: tabular-nums;
  }
  .pager-end {
    position: absolute;
    right: 0;
    top: 50%;
    transform: translateY(-50%);
  }
</style>
