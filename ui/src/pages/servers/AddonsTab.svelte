<script lang="ts">
  import { onMount } from 'svelte';
  import { app } from '../../lib/stores/app.svelte';
  import { call } from '../../lib/bridge/bridge';
  import { t } from '../../lib/i18n';
  import Icon from '../../lib/components/Icon.svelte';
  import Segmented from '../../lib/components/Segmented.svelte';
  import Toggle from '../../lib/components/Toggle.svelte';
  import EmptyState from '../../lib/components/EmptyState.svelte';
  import { bytes, compactNumber } from '../../lib/util/format';
  import type { ServerAddon, ServerAddonHit, ServerAddonPage, ServerView } from '../../lib/types';

  let { server, count = $bindable(null) }: { server: ServerView; count?: number | null } = $props();

  const mods = $derived(server.software === 'fabric');
  const kind = $derived(mods ? 'mods' : 'plugins');

  let mode = $state<'installed' | 'discover'>('installed');
  let installed = $state<ServerAddon[]>([]);
  let loaded = $state(false);
  let query = $state('');
  let hits = $state<ServerAddonHit[]>([]);
  let total = $state(0);
  let page = $state(0);
  let searching = $state(false);
  let changed = $state(false);
  let installing = $state<string | null>(null);

  async function load() {
    try {
      installed = await call<ServerAddon[]>('localServers.addons', { id: server.id });
      count = installed.length;
    } catch (e) {
      app.error(e);
    } finally {
      loaded = true;
    }
  }

  onMount(load);

  let timer: ReturnType<typeof setTimeout> | undefined;
  $effect(() => {
    if (mode !== 'discover') {
      return;
    }
    const text = query;
    clearTimeout(timer);
    timer = setTimeout(() => search(text, 0), text ? 300 : 0);
    return () => clearTimeout(timer);
  });

  async function search(text: string, p: number) {
    searching = true;
    try {
      const result = await call<ServerAddonPage>('localServers.searchAddons', { id: server.id, text, page: p });
      hits = p === 0 ? result.items : [...hits, ...result.items];
      total = result.total;
      page = p;
    } catch (e) {
      app.error(e);
    } finally {
      searching = false;
    }
  }

  async function install(hit: ServerAddonHit) {
    installing = hit.id;
    try {
      installed = await call<ServerAddon[]>('localServers.installAddon', { id: server.id, projectId: hit.id });
      count = installed.length;
      const ids = new Set(installed.map((a) => a.projectId));
      hits = hits.map((h) => (ids.has(h.id) ? { ...h, installed: true } : h));
      changed = true;
      app.toast(t('localServers.addons.installed', { name: hit.title }), 'success');
    } catch (e) {
      app.error(e);
    } finally {
      installing = null;
    }
  }

  async function setEnabled(addon: ServerAddon, enabled: boolean) {
    try {
      installed = await call<ServerAddon[]>('localServers.setAddonEnabled', { id: server.id, file: addon.file, enabled });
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
        confirm: t('common.delete'),
        danger: true,
        icon: 'trash',
        onconfirm: async () => {
          try {
            installed = await call<ServerAddon[]>('localServers.removeAddon', { id: server.id, file: addon.file });
            count = installed.length;
            hits = hits.map((h) => (h.id === addon.projectId ? { ...h, installed: false } : h));
            changed = true;
          } catch (e) {
            app.error(e);
          }
        }
      }
    };
  }
</script>

<div class="wrap">
  <div class="toolbar">
    <Segmented bind:value={mode} label={t(`localServers.tabs.${kind}`)}
      options={[{ value: 'installed', label: t('localServers.addons.installedTab'), count: installed.length }, { value: 'discover', label: t('localServers.addons.discover') }]} />
    {#if mode === 'discover'}
      <label class="field search-field">
        <span class="search-icon"><Icon name="search" /></span>
        <input bind:value={query} placeholder={t(`localServers.addons.search.${kind}`)} aria-label={t(`localServers.addons.search.${kind}`)} />
        {#if query}<button class="icon-btn flat small" aria-label={t('common.clearSearch')} title={t('common.clearSearch')} onclick={() => (query = '')}><Icon name="x" size={12} /></button>{/if}
      </label>
      <span class="source">Modrinth</span>
    {/if}
  </div>

  {#if changed && server.running}
    <p class="note"><Icon name="info" size={14} />{t('localServers.addons.restartNeeded')}</p>
  {/if}

  <div class="scroll">
    {#if mode === 'installed'}
      {#if loaded && installed.length === 0}
        <EmptyState icon="puzzle" title={t(`localServers.addons.empty.${kind}`)} text={t(`localServers.addons.emptyText.${kind}`)}>
          {#snippet action()}<button class="btn btn-secondary" onclick={() => (mode = 'discover')}><Icon name="search" size={15} />{t('localServers.addons.discover')}</button>{/snippet}
        </EmptyState>
      {:else}
        <ul class="list panel">
          {#each installed as addon (addon.file)}
            <li class="row" class:off={!addon.enabled}>
              {#if addon.iconUrl}<img class="icon" src={addon.iconUrl} alt="" draggable="false" />{:else}<span class="icon blank"><Icon name="puzzle" size={16} /></span>{/if}
              <span class="col">
                <span class="name truncate">{addon.name}</span>
                <span class="sub truncate">{addon.version ? `${addon.version} · ` : ''}{bytes(addon.size)} · <span class="mono">{addon.file}</span></span>
              </span>
              <Toggle checked={addon.enabled} label={t('localServers.addons.enable', { name: addon.name })} onchange={(v) => setEnabled(addon, v)} />
              <button class="icon-btn trash" aria-label={t('localServers.addons.remove', { name: addon.name })} title={t('common.delete')} onclick={() => remove(addon)}><Icon name="trash" size={14} /></button>
            </li>
          {/each}
        </ul>
      {/if}
    {:else}
      <ul class="results">
        {#each hits as hit (hit.id)}
          <li class="hit panel">
            {#if hit.iconUrl}<img class="icon big" src={hit.iconUrl} alt="" draggable="false" />{:else}<span class="icon big blank"><Icon name="puzzle" size={20} /></span>{/if}
            <span class="col">
              <span class="name truncate">{hit.title}</span>
              <span class="sub truncate">{t('profile.by', { author: hit.author })} · {t('localServers.addons.downloads', { count: compactNumber(hit.downloads) })}</span>
              <span class="desc">{hit.description}</span>
            </span>
            {#if hit.installed}
              <span class="status-dot ok">{t('localServers.addons.isInstalled')}</span>
            {:else}
              <button class="btn btn-secondary sm" disabled={!!installing} onclick={() => install(hit)}>
                {#if installing === hit.id}<span class="spinner"></span>{:else}<Icon name="download" size={13} />{/if}{t('localServers.addons.install')}
              </button>
            {/if}
          </li>
        {/each}
      </ul>
      {#if !searching && hits.length === 0}
        <p class="empty">{t('localServers.addons.noResults')}</p>
      {/if}
      {#if hits.length < total}
        <div class="more">
          <button class="btn btn-secondary" disabled={searching} onclick={() => search(query, page + 1)}>{#if searching}<span class="spinner"></span>{/if}{t('localServers.addons.more')}</button>
        </div>
      {/if}
    {/if}
  </div>
</div>

<style>
  .wrap {
    flex-grow: 1;
    min-height: 0;
    display: flex;
    flex-direction: column;
    gap: 12px;
  }
  .search-icon {
    color: var(--muted-2);
    display: flex;
  }
  .source {
    font-size: 12px;
    color: var(--muted-2);
  }
  .note {
    display: flex;
    align-items: center;
    gap: 8px;
    font-size: 12.5px;
    color: var(--muted-2);
  }
  .scroll {
    flex-grow: 1;
    min-height: 0;
    overflow-y: auto;
    display: flex;
    flex-direction: column;
  }
  .list,
  .results {
    list-style: none;
    margin: 0;
  }
  .list {
    padding: 6px;
  }
  .row {
    min-height: 52px;
    padding: 8px 10px;
    border-radius: var(--radius-m);
    display: flex;
    align-items: center;
    gap: 12px;
  }
  .row:hover {
    background: var(--hover);
  }
  .row.off .name,
  .row.off .icon {
    opacity: 0.5;
  }
  .icon {
    width: 32px;
    height: 32px;
    flex-shrink: 0;
    border-radius: var(--radius-m);
    object-fit: cover;
  }
  .icon.big {
    width: 48px;
    height: 48px;
  }
  .icon.blank {
    background: rgba(255, 255, 255, 0.06);
    color: var(--muted);
    display: flex;
    align-items: center;
    justify-content: center;
  }
  .col {
    flex-grow: 1;
    min-width: 0;
    display: flex;
    flex-direction: column;
    gap: 2px;
  }
  .name {
    font-size: 13.5px;
    font-weight: 600;
    color: var(--text);
  }
  .sub {
    font-size: 12px;
    color: var(--muted-2);
  }
  .mono {
    font-family: var(--mono);
    font-size: 11px;
  }
  .desc {
    font-size: 12.5px;
    line-height: 1.45;
    color: var(--muted);
    display: -webkit-box;
    -webkit-line-clamp: 2;
    line-clamp: 2;
    -webkit-box-orient: vertical;
    overflow: hidden;
  }
  .results {
    padding: 0;
    display: grid;
    grid-template-columns: repeat(auto-fill, minmax(420px, 1fr));
    gap: 8px;
  }
  .hit {
    padding: 12px 14px;
    display: flex;
    align-items: center;
    gap: 14px;
    min-width: 0;
  }
  .empty {
    padding: 24px 0;
    text-align: center;
    font-size: 13px;
    color: var(--muted-2);
  }
  .more {
    padding: 14px 0;
    display: flex;
    justify-content: center;
  }
</style>
