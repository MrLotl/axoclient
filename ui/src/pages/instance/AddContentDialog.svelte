<script lang="ts">
  import { onMount } from 'svelte';
  import Dialog from '../../lib/components/Dialog.svelte';
  import Icon from '../../lib/components/Icon.svelte';
  import Segmented from '../../lib/components/Segmented.svelte';
  import Select from '../../lib/components/Select.svelte';
  import ProjectProfile from '../../lib/components/ProjectProfile.svelte';
  import PageSizeSwitch from '../../lib/components/PageSizeSwitch.svelte';
  import { pageSize } from '../../lib/stores/pageSize.svelte';
  import { app } from '../../lib/stores/app.svelte';
  import { call, on } from '../../lib/bridge/bridge';
  import { t } from '../../lib/i18n';
  import { compactNumber, ago } from '../../lib/util/format';
  import type { ContentItem, ContentProject, ContentType, ContentVersion, Instance, JobInfo, SearchPage, SearchSort } from '../../lib/types';

  // Datapacks gehören zu einer Welt: dann ist world gesetzt und type 'dataPack'
  let {
    instance,
    type,
    installed,
    world = null,
    onclose
  }: { instance: Instance; type: ContentType | 'dataPack'; installed: { projectId: string | null }[]; world?: string | null; onclose: () => void } = $props();
  const isDatapack = $derived(type === 'dataPack');

  const kind = $derived(type === 'mod' ? 'mod' : type === 'resourcePack' ? 'resourcePack' : type === 'dataPack' ? 'dataPack' : 'shaderPack');
  const key = $derived(type === 'mod' ? 'mods' : type === 'resourcePack' ? 'packs' : type === 'dataPack' ? 'datapacks' : 'shaders');

  let source = $state(app.ui?.contentSource.addMods ?? 'modrinth');
  let sort = $state<SearchSort>(app.ui?.sort.addMods ?? 'popular');
  let query = $state('');
  let category = $state<string | null>(null);
  let page = $state(0);
  let result = $state<SearchPage | null>(null);
  let loading = $state(false);
  let installing = $state<Record<string, 'busy' | 'done'>>({});
  let versionsFor = $state<string | null>(null);
  let versions = $state<ContentVersion[]>([]);
  // Profil eines Suchtreffers im Launcher ansehen (Klick auf Titel oder Symbol)
  let profileFor = $state<ContentProject | null>(null);
  let timer: ReturnType<typeof setTimeout> | undefined;

  // Vollbild wie die Modpack-Seite; die Wahl merkt sich der Launcher (nur hier im Browser-Speicher)
  const FULL_KEY = 'axo.addContent.fullscreen';
  let full = $state(readFull());
  function readFull() {
    try {
      return localStorage.getItem(FULL_KEY) === '1';
    } catch {
      return false;
    }
  }
  // Im Vollbild wahlweise Karten wie auf der Modpack-Seite
  const VIEW_KEY = 'axo.addContent.view';
  let view = $state<'list' | 'grid'>(readView());
  const cards = $derived(full && view === 'grid');
  function readView(): 'list' | 'grid' {
    try {
      return localStorage.getItem(VIEW_KEY) === 'grid' ? 'grid' : 'list';
    } catch {
      return 'list';
    }
  }
  function saveView(v: string) {
    try {
      localStorage.setItem(VIEW_KEY, v);
    } catch {
      // nur für dieses Mal
    }
  }

  function toggleFull() {
    full = !full;
    try {
      localStorage.setItem(FULL_KEY, full ? '1' : '0');
    } catch {
      // ohne Speicher gilt die Wahl nur für dieses Mal
    }
  }

  const installedProjects = $derived(new Set(installed.map((i) => i.projectId).filter(Boolean)));

  const categories: Record<string, string[]> = {
    mod: ['optimization', 'utility', 'adventure', 'technology', 'magic', 'decoration', 'storage', 'worldgen', 'library', 'equipment', 'food', 'mobs'],
    resourcePack: ['vanilla-like', 'realistic', 'simplistic', 'cartoon', 'decoration', 'combat', 'gui', 'tweaks'],
    shaderPack: ['vanilla-like', 'realistic', 'fantasy', 'semi-realistic', 'cartoon', 'potato', 'low', 'medium', 'high'],
    dataPack: ['worldgen', 'adventure', 'game-mechanics', 'utility', 'mobs', 'equipment', 'magic', 'decoration']
  };

  async function search(reset = true) {
    if (reset) page = 0;
    loading = true;
    try {
      result = await call<SearchPage>('content.search', {
        source,
        kind,
        text: query,
        minecraft: instance.minecraft.version,
        loader: type === 'mod' ? instance.loader.type : null,
        category,
        sort: query.trim() && sort === 'popular' ? 'relevance' : sort,
        page,
        pageSize: pageSize.for(source)
      });
    } catch (e) {
      app.error(e);
      result = { items: [], total: 0 };
    } finally {
      loading = false;
    }
  }

  onMount(() => {
    search();
    // Fertige Installationen markieren
    return on<JobInfo>('job.changed', (job) => {
      if (job.kind !== (isDatapack ? 'datapack.install' : 'content.install') || job.subject !== instance.id || job.state === 'running') return;
      for (const [id, state] of Object.entries(installing)) {
        if (state !== 'busy') continue;
        if (job.state === 'succeeded') installing[id] = 'done';
        else delete installing[id];
      }
    });
  });

  function onQuery() {
    clearTimeout(timer);
    timer = setTimeout(() => search(), 300);
  }

  async function install(project: ContentProject, versionId: string | null = null) {
    installing[project.id] = 'busy';
    versionsFor = null;
    try {
      if (isDatapack) await call('datapacks.install', { instanceId: instance.id, world, source, projectId: project.id, versionId });
      else await call('content.install', { instanceId: instance.id, type, source, projectId: project.id, versionId });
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
      versions = await call<ContentVersion[]>('content.projectVersions', { source, projectId: project.id, instanceId: instance.id, kind });
    } catch (e) {
      app.error(e);
    }
  }

  const webLabel = $derived(t('content.onSource', { source: source === 'curseforge' ? 'CurseForge' : 'Modrinth' }));
  const pages = $derived(result ? Math.ceil(result.total / pageSize.for(source)) : 0);
</script>

{#snippet actionsFor(p: ContentProject, state: 'busy' | 'done' | undefined)}
                <div class="act-row">
                {#if state === 'done'}
                  <span class="installed"><Icon name="check" size={13} />{installedProjects.has(p.id) ? t('content.installed') : t('content.added')}</span>
                {:else if state === 'busy'}
                  <button class="btn btn-second sm" disabled><span class="spinner"></span>{t('content.installingShort')}</button>
                {:else}
                  <div class="split">
                    <button class="btn btn-second sm" onclick={() => install(p)}><Icon name="download" size={13} stroke={1.8} />{t('content.install')}</button>
                    <button class="btn btn-second sm more" aria-label={t('content.versions')} aria-expanded={versionsFor === p.id} onclick={() => openVersions(p)}><Icon name="chevronDown" size={13} /></button>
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

<Dialog title={t(`content.${key}.add`)} width={980} padded={false} fullscreen={full} {onclose}>
  {#snippet header()}
    <div class="top">
      <h2>{t(`content.${key}.add`)}</h2>
      <span class="for">{t('content.forInstance', { name: instance.name, version: instance.minecraft.version })}</span>
      <div class="grow"></div>
      {#if full}
        <Segmented bind:value={view} label={t('common.view')} onchange={saveView}
          options={[{ value: 'list', icon: 'list', aria: t('common.listView') }, { value: 'grid', icon: 'grid', aria: t('common.gridView') }]} />
      {/if}
      <Segmented
        bind:value={source}
        label={t('content.source')}
        options={[
          { value: 'modrinth', label: 'Modrinth' },
          { value: 'curseforge', label: app.curseForge ? 'CurseForge' : `CurseForge · ${t('common.comingSoon')}` }
        ]}
        onchange={(v) => {
          if (v === 'curseforge' && !app.curseForge) {
            source = 'modrinth';
            app.toast(t('content.curseForgeSoon'));
            return;
          }
          search();
        }} />
      <button class="icon-btn flat" aria-label={full ? t('content.fullscreenOff') : t('content.fullscreenOn')} title={full ? t('content.fullscreenOff') : t('content.fullscreenOn')}
              aria-pressed={full} onclick={toggleFull}><Icon name={full ? 'shrink' : 'expand'} size={14} /></button>
      <button class="icon-btn flat" aria-label={t('common.close')} onclick={onclose}><Icon name="x" size={14} /></button>
    </div>
  {/snippet}
  <div class="body" class:full>
    <aside class="filters">
      <span class="section-label">{t('content.categories')}</span>
      <div class="cats" role="radiogroup" aria-label={t('content.categories')}>
        <button class="cat" class:on={category === null} onclick={() => { category = null; search(); }}>{t('common.all')}</button>
        {#each categories[kind] ?? [] as c (c)}
          <button class="cat" class:on={category === c} onclick={() => { category = c; search(); }}>{t(`categories.${c}`)}</button>
        {/each}
      </div>
    </aside>
    <div class="results">
      <div class="search-row">
        <label class="field">
          <span style="color: var(--muted-2); display: flex"><Icon name="search" /></span>
          <input bind:value={query} oninput={onQuery} placeholder={t(`content.${key}.search`)} data-autofocus />
        </label>
        <Select
          bind:value={sort}
          label={t('content.sort')}
          width="170px"
          options={(['popular', 'relevance', 'newest', 'updated'] as const).map((k) => ({ value: k, label: t(`content.sorts.${k}`) }))}
          onchange={() => { app.updateUiState({ sortAddMods: sort }); search(); }} />
      </div>
      <div class="list" class:loading class:cards>
        {#if result}
          {#each result.items as p (p.id)}
            {@const state = installedProjects.has(p.id) ? 'done' : installing[p.id]}
            {#if cards}
              <article class="card" class:menu-open={versionsFor === p.id}>
                <div class="thumb">
                  {#if p.imageUrl}<img class="banner" src={p.imageUrl} alt="" loading="lazy" />{:else if p.iconUrl}<img class="banner blur" src={p.iconUrl} alt="" loading="lazy" />{/if}
                  {#if p.iconUrl}<img class="c-icon" src={p.iconUrl} alt="" loading="lazy" />{:else}<span class="c-icon blank"><Icon name="puzzle" /></span>{/if}
                </div>
                <div class="c-info">
                  <h3 class="truncate"><button class="p-link" title={t('profile.openNamed', { name: p.title })} onclick={() => (profileFor = p)}>{p.title}</button></h3>
                  {#if p.author}<span class="by">{t('content.by', { author: p.author })}</span>{/if}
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
            <p class="none">{t('content.nothingFound')}</p>
          {/each}
        {/if}
      </div>
      {#if result && result.total > 0}
        <div class="pager">
          {#if pages > 1}
            <button class="icon-btn" disabled={page === 0} aria-label={t('content.prevPage')} onclick={() => { page--; search(false); }}><Icon name="chevronLeft" /></button>
            <span>{t('content.page', { page: page + 1, pages })}</span>
            <button class="icon-btn" disabled={page + 1 >= pages} aria-label={t('content.nextPage')} onclick={() => { page++; search(false); }}><Icon name="chevronRight" /></button>
          {/if}
          <span class="pager-end"><PageSizeSwitch onchange={() => search()} /></span>
        </div>
      {/if}
    </div>
  </div>
</Dialog>

{#if profileFor}
  {@const shown = profileFor}
  <ProjectProfile
    {source}
    projectId={shown.id}
    kind={isDatapack ? 'dataPack' : kind}
    instanceId={instance.id}
    installed={installedProjects.has(shown.id) || installing[shown.id] === 'done'}
    installing={installing[shown.id] === 'busy'}
    oninstall={(versionId) => install(shown, versionId)}
    onclose={() => (profileFor = null)} />
{/if}

<style>
  /* Titel und Symbol öffnen das Profil */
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
  .top {
    padding: 18px 20px 14px;
    display: flex;
    align-items: center;
    gap: 12px;
  }
  h2 {
    font-family: var(--display);
    font-size: 26px;
    font-weight: 700;
    line-height: 1.1;
    letter-spacing: 0.01em;
    text-transform: uppercase;
    color: var(--text-strong);
  }
  .for {
    font-size: 13px;
    color: var(--muted-2);
  }
  .body {
    height: 600px;
    display: flex;
    border-top: 1px solid var(--line);
  }
  .body.full {
    height: auto;
    flex: 1;
    min-height: 0;
  }
  /* Karten wie auf der Modpack-Seite (nur im Vollbild wählbar) */
  .list.cards {
    display: grid;
    grid-template-columns: repeat(auto-fill, minmax(260px, 1fr));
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
    border-radius: 12px 12px 0 0;
    background: var(--field);
    overflow: hidden;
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
  /* Installieren und daneben der Button zur Webseite */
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
  .filters {
    width: 200px;
    flex-shrink: 0;
    padding: 16px;
    border-right: 1px solid var(--line);
    display: flex;
    flex-direction: column;
    gap: 10px;
    overflow-y: auto;
  }
  .cats {
    display: flex;
    flex-direction: column;
    gap: 2px;
  }
  .cat {
    height: 32px;
    padding: 0 10px;
    border: 0;
    border-radius: 8px;
    background: transparent;
    color: var(--muted);
    font-size: 13px;
    text-align: left;
    cursor: pointer;
  }
  .cat:hover {
    background: var(--panel-3);
    color: var(--text);
  }
  .cat.on {
    background: var(--accent-soft);
    color: var(--accent-text);
    font-weight: 600;
  }
  .results {
    flex-grow: 1;
    min-width: 0;
    padding: 16px 16px 12px;
    display: flex;
    flex-direction: column;
    gap: 12px;
  }
  .search-row {
    display: flex;
    gap: 10px;
  }
  .search-row .field {
    flex-grow: 1;
    height: 38px;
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
  /* Ein durchgehender Button aus zwei Teilen, getrennt nur durch eine feine Linie */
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
    text-align: center;
    color: var(--muted-2);
    font-size: 13px;
  }
  .pager {
    position: relative;
    min-height: 32px;
    display: flex;
    align-items: center;
    justify-content: center;
    gap: 12px;
    font-size: 12.5px;
    color: var(--muted);
  }
  /* Seitengröße rechts, die Seitenpfeile bleiben mittig */
  .pager-end {
    position: absolute;
    right: 0;
    top: 50%;
    transform: translateY(-50%);
  }
</style>
