<script lang="ts">
  import { onMount } from 'svelte';
  import { flip } from 'svelte/animate';
  import { app } from '../../lib/stores/app.svelte';
  import { call } from '../../lib/bridge/bridge';
  import { t } from '../../lib/i18n';
  import Icon from '../../lib/components/Icon.svelte';
  import Segmented from '../../lib/components/Segmented.svelte';
  import Select from '../../lib/components/Select.svelte';
  import Toggle from '../../lib/components/Toggle.svelte';
  import ProjectProfile from '../../lib/components/ProjectProfile.svelte';
  import ContentBrowser from '../instance/ContentBrowser.svelte';
  import { cardSize } from '../../lib/stores/cardSize.svelte';
  import { bytes } from '../../lib/util/format';
  import { fadeSlide, fadeOut, pop, fadeLoad, fadeOnly, reducedMotion, DUR } from '../../lib/util/motion';
  import type { ServerAddon, ServerView } from '../../lib/types';

  // Gleicher Aufbau wie der Mods-Reiter einer Instanz: Installiert als Karten oder Liste, Entdecken mit dem ContentBrowser.
  let { server, count = $bindable(null) }: { server: ServerView; count?: number | null } = $props();

  const mods = $derived(server.software === 'fabric');
  const kind = $derived(mods ? 'mods' : 'plugins');
  const folder = $derived(mods ? 'mods' : 'plugins');

  type Mode = 'installed' | 'discover';
  type Sort = 'name' | 'size' | 'disabled';
  const SORTS: Sort[] = ['name', 'size', 'disabled'];

  let mode = $state<Mode>('installed');
  let discovered = $state(false);
  let installed = $state<ServerAddon[]>([]);
  let loaded = $state(false);
  let changed = $state(false);
  let filter = $state('');
  let sort = $state<Sort>('name');
  let view = $state<'grid' | 'list'>(app.ui?.views.content ?? 'grid');
  let profile = $state<ServerAddon | null>(null);
  let toolbarSlot = $state<HTMLElement>();

  $effect.pre(() => {
    if (mode === 'discover') {
      discovered = true;
    }
  });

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
        return byName;
      })
  );
  const flipMs = $derived(reducedMotion() || shown.length > 120 ? 0 : DUR.slow);
  const origin = (a: ServerAddon) => (a.projectId ? 'Modrinth' : t('localServers.addons.local'));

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

  onMount(load);

  function installedNew(list: ServerAddon[]) {
    apply(list);
    changed = true;
  }

  async function toggle(addon: ServerAddon) {
    try {
      apply(await call<ServerAddon[]>('localServers.setAddonEnabled', { id: server.id, file: addon.file, enabled: !addon.enabled }));
      changed = true;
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
            changed = true;
          } catch (e) {
            app.error(e);
          }
        }
      }
    };
  }

  function clickItem(event: MouseEvent, addon: ServerAddon) {
    if ((event.target as HTMLElement).closest('button, input, label, a') || !addon.projectId) {
      return;
    }
    profile = addon;
  }
</script>

<div class="tab">
  <div class="toolbar">
    <Segmented bind:value={mode} label={t(`localServers.tabs.${kind}`)}
      options={[{ value: 'installed', label: t('localServers.addons.installedTab'), count: loaded ? installed.length : null }, { value: 'discover', label: t('localServers.addons.discover') }]} />
    <div class="toolbar-slot" class:hidden={mode !== 'discover'} bind:this={toolbarSlot}></div>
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
      <button class="btn btn-tool square" aria-label={t('content.openFolder')} title={t('content.openFolder')} onclick={() => call('shell.openFolder', { kind: 'serverSub', id: server.id, sub: folder })}>
        <Icon name="folder" />
      </button>
      <Segmented bind:value={view} label={t('common.view')} onchange={(v) => app.updateUiState({ content: v })}
        options={[{ value: 'grid', icon: 'grid', aria: t('common.gridView') }, { value: 'list', icon: 'list', aria: t('common.listView') }]} />
    </div>
  </div>

  {#if changed && server.running}
    <p class="note" in:fadeSlide={{ y: 6 }}><Icon name="info" size={14} />{t('localServers.addons.restartNeeded')}</p>
  {/if}

  {#if discovered}
    <div class="pane" class:hidden={mode !== 'discover'}>
      <ContentBrowser {server} type="mod" {installed} toolbarTarget={toolbarSlot} oninstalled={installedNew} />
    </div>
  {/if}

  <div class="pane" class:hidden={mode !== 'installed'}>
    {#if !loaded}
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
    {:else if installed.length === 0}
      <div class="empty" in:fadeSlide={{ y: 10, duration: DUR.slow }}>
        <span class="empty-icon"><Icon name="puzzle" size={22} /></span>
        <h2>{t(`localServers.addons.empty.${kind}`)}</h2>
        <p>{t(`localServers.addons.emptyText.${kind}`)}</p>
        <button class="btn btn-second" onclick={() => (mode = 'discover')}><Icon name="plus" />{t(`localServers.addons.add.${kind}`)}</button>
      </div>
    {:else if view === 'grid'}
      <div class="grid" style="--k: {size}">
        {#each shown as a (a.file)}
          <!-- svelte-ignore a11y_click_events_have_key_events, a11y_no_noninteractive_element_interactions -->
          <article class="card" class:opens={!!a.projectId} class:off={!a.enabled} onclick={(e) => clickItem(e, a)} animate:flip={{ duration: flipMs }} in:fadeOnly|global={{ duration: DUR.med }} out:pop={{ scale: 0.94, duration: DUR.med }}>
            <button class="remove" aria-label={t('localServers.addons.remove', { name: a.name })} title={t('common.remove')} onclick={() => remove(a)}><Icon name="x" size={12} /></button>
            <div class="thumb">
              {#if a.iconUrl}
                <img class="blur" src={a.iconUrl} alt="" aria-hidden="true" use:fadeLoad={a.iconUrl} />
                <img class="icon" src={a.iconUrl} alt="" use:fadeLoad={a.iconUrl} />
              {:else}
                <span class="icon no-icon"><Icon name="puzzle" size={26} /></span>
              {/if}
            </div>
            <div class="meta">
              {#if a.projectId}
                <h3 class="truncate"><button class="name-link" title={t('profile.openNamed', { name: a.name })} onclick={() => (profile = a)}>{a.name}</button></h3>
              {:else}
                <h3 class="truncate">{a.name}</h3>
              {/if}
              <span class="sub truncate">{a.version ?? ''}{a.version ? ' · ' : ''}{origin(a)}</span>
            </div>
            <div class="actions">
              <span class="sub">{bytes(a.size)}</span>
              <div class="grow"></div>
              <Toggle checked={a.enabled} label={t('localServers.addons.enable', { name: a.name })} onchange={() => toggle(a)} />
            </div>
          </article>
        {/each}
      </div>
    {:else}
      <div class="list" style="--k: {size}">
        {#each shown as a (a.file)}
          <!-- svelte-ignore a11y_click_events_have_key_events, a11y_no_static_element_interactions -->
          <div class="row" class:opens={!!a.projectId} class:off={!a.enabled} onclick={(e) => clickItem(e, a)} animate:flip={{ duration: flipMs }} in:fadeOnly|global={{ duration: DUR.med }} out:fadeOut={{ duration: DUR.med }}>
            {#if a.iconUrl}<img class="row-icon" src={a.iconUrl} alt="" use:fadeLoad={a.iconUrl} />{:else}<span class="row-icon no-icon"><Icon name="puzzle" size={18} /></span>{/if}
            <div class="row-text">
              <span class="row-title">
                {#if a.projectId}
                  <button class="row-name name-link truncate" title={t('profile.openNamed', { name: a.name })} onclick={() => (profile = a)}>{a.name}</button>
                {:else}
                  <span class="row-name truncate">{a.name}</span>
                {/if}
                {#if a.version}<span class="row-ver truncate" title={a.version}>{a.version}</span>{/if}
              </span>
              <span class="sub truncate">{origin(a)} · {a.file} · {bytes(a.size)}</span>
            </div>
            <div class="row-actions">
              <Toggle checked={a.enabled} label={t('localServers.addons.enable', { name: a.name })} onchange={() => toggle(a)} />
            </div>
            <button class="remove" aria-label={t('localServers.addons.remove', { name: a.name })} title={t('common.remove')} onclick={() => remove(a)}><Icon name="x" size={12} /></button>
          </div>
        {/each}
      </div>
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
  .btn-tool.square {
    width: 36px;
    padding: 0;
    justify-content: center;
  }
  .note {
    flex-shrink: 0;
    display: flex;
    align-items: center;
    gap: 8px;
    font-size: 12.5px;
    color: var(--muted-2);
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
