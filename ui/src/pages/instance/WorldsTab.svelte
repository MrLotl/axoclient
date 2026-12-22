<script lang="ts">
  import { usePageSearch } from '../../lib/stores/pageSearch.svelte';
  import { onMount } from 'svelte';
  import { flip } from 'svelte/animate';
  import { fadeSlide, fadeOut, fadeLoad, reducedMotion, DUR, fadeOnly } from '../../lib/util/motion';

  const flipMs = reducedMotion() ? 0 : DUR.slow;
  import { app } from '../../lib/stores/app.svelte';
  import { call, on } from '../../lib/bridge/bridge';
  import { t } from '../../lib/i18n';
  import DropOverlay from '../../lib/components/DropOverlay.svelte';
  import Icon from '../../lib/components/Icon.svelte';
  import Segmented from '../../lib/components/Segmented.svelte';
  import { cardSize } from '../../lib/stores/cardSize.svelte';
  import { ago, bytes } from '../../lib/util/format';
  import { upload } from '../../lib/util/files';
  import type { BackupInfo, Instance, JobInfo, WorldInfo } from '../../lib/types';
  import BackupsDialog from './BackupsDialog.svelte';
  import WorldDetail from './WorldDetail.svelte';

  let { instanceId, instance }: { instanceId: string; instance: Instance } = $props();
  let openFolder = $state<string | null>(null);
  let worlds = $state<WorldInfo[]>([]);
  let backups = $state<BackupInfo[]>([]);
  let loaded = $state(false);
  const search = usePageSearch({ label: () => t('instance.tabs.worlds') });
  const query = $derived(search.query);
  let view = $state<'grid' | 'list'>('grid');
  let showBackups = $state(false);
  const opened = $derived(openFolder ? (worlds.find((w) => w.folder === openFolder) ?? null) : null);
  const orphanBackups = $derived(backups.filter((b) => !worlds.some((w) => w.folder === b.world)));
  const backupCounts = $derived(backups.reduce((counts, b) => counts.set(b.world, (counts.get(b.world) ?? 0) + 1), new Map<string, number>()));

  async function load() {
    try {
      const [nextWorlds, nextBackups] = await Promise.all([call<WorldInfo[]>('worlds.list', { id: instanceId }), call<BackupInfo[]>('worlds.backups', { id: instanceId })]);
      worlds = nextWorlds;
      backups = nextBackups;
    } catch (e) {
      app.error(e);
    } finally {
      loaded = true;
    }
  }

  onMount(() => {
    load();
    return on<JobInfo>('job.changed', (j) => {
      if ((j.kind === 'world.backup' || j.kind === 'world.restore') && j.subject === instanceId && j.state === 'succeeded') {
        load();
      }
    });
  });

  const shown = $derived(worlds.filter((w) => !query.trim() || w.name.toLowerCase().includes(query.trim().toLowerCase())));
  const modeLabel = (w: WorldInfo) => (w.hardcore ? t('worlds.modes.hardcore') : t(`worlds.modes.${w.gameMode}`));

  async function backup(w: WorldInfo) {
    try {
      await call('worlds.backup', { id: instanceId, folder: w.folder });
    } catch (e) {
      app.error(e);
    }
  }

  function remove(w: WorldInfo) {
    app.dialog = {
      kind: 'confirm',
      data: {
        title: t('worlds.deleteTitle', { name: w.name }),
        text: t('worlds.deleteText'),
        confirm: t('common.delete'),
        danger: true,
        icon: 'trash',
        onconfirm: async () => {
          try {
            await call('worlds.delete', { id: instanceId, folder: w.folder });
            await load();
          } catch (e) {
            app.error(e);
          }
        }
      }
    };
  }

  async function importWorlds(refs: string[]) {
    if (refs.length === 0) {
      return;
    }
    try {
      const names = await call<string[]>('worlds.import', { id: instanceId, fileRefs: refs });
      app.toast(names.length === 1 ? t('worlds.imported', { name: names[0] }) : t('worlds.importedMany', { count: names.length }), 'success');
      await load();
    } catch (e) {
      app.error(e);
    }
  }

  async function pickImport() {
    try {
      const files = await call<{ id: string }[]>('dialog.openFile', { purpose: 'world', multi: true });
      await importWorlds(files.map((f) => f.id));
    } catch (e) {
      app.error(e);
    }
  }

  async function ondrop(files: File[]) {
    try {
      const refs = [];
      for (const f of files) refs.push((await upload(f)).id);
      await importWorlds(refs);
    } catch (err) {
      app.error(err);
    }
  }

  const totalSize = $derived(worlds.reduce((sum, w) => sum + w.sizeBytes, 0));

  function open(event: MouseEvent, w: WorldInfo) {
    if ((event.target as HTMLElement).closest('button, input, label, a')) {
      return;
    }
    openFolder = w.folder;
  }

  function openKey(event: KeyboardEvent, w: WorldInfo) {
    if ((event.key === 'Enter' || event.key === ' ') && event.target === event.currentTarget) {
      event.preventDefault();
      openFolder = w.folder;
    }
  }
</script>

<div class="tab">
  {#if opened}
    {#key opened.folder}
      <WorldDetail {instance} world={opened} bind:backups onback={() => (openFolder = null)} onchanged={load} />
    {/key}
  {:else}
  <div class="toolbar">
    <label class="field filter">
      <span style="color: var(--muted-2); display: flex"><Icon name="search" /></span>
      <input bind:value={search.query} placeholder={t('worlds.filter')} aria-label={t('worlds.filter')} />
      {#if search.query}
        <button class="icon-btn flat small" aria-label={t('common.clearSearch')} title={t('common.clearSearch')} onclick={() => (search.query = '')}><Icon name="x" size={12} /></button>
      {/if}
    </label>
    {#if loaded}
      <span class="stat-pill" in:fadeSlide={{ y: 0, duration: DUR.med }}>
        <span>{t('worlds.count', { count: worlds.length })}</span>
        <span class="sep" aria-hidden="true"></span>
        <span class="dim">{bytes(totalSize)}</span>
      </span>
    {/if}
    <button class="btn btn-secondary square" aria-label={t('worlds.openFolder')} title={t('worlds.openFolder')} onclick={() => call('shell.openFolder', { kind: 'instanceSub', id: instanceId, sub: 'saves' })}><Icon name="folder" /></button>
    {#if orphanBackups.length}
      <button class="btn btn-secondary" onclick={() => (showBackups = true)} aria-haspopup="dialog" title={t('worlds.orphanBackupsHint')}>
        <Icon name="history" />{t('worlds.orphanBackups')}<span class="count">{orphanBackups.length}</span>
      </button>
    {/if}
    <button class="btn btn-secondary" onclick={pickImport}><Icon name="import" stroke={1.8} />{t('worlds.import')}</button>
    <Segmented bind:value={view} label={t('common.view')} options={[{ value: 'grid', icon: 'grid', aria: t('common.gridView') }, { value: 'list', icon: 'list', aria: t('common.listView') }]} />
  </div>

  {#if showBackups}
    <BackupsDialog {instanceId} bind:backups {worlds} onrestored={load} onclose={() => (showBackups = false)} />
  {/if}

  {#if loaded && worlds.length === 0}
    <div class="empty" in:fadeSlide={{ y: 10, duration: DUR.slow }}><Icon name="world" size={24} /><span>{t('worlds.empty')}</span></div>
  {:else if !loaded}
    <div class={view === 'grid' ? 'grid' : 'list'} style="--k: {cardSize.value}" aria-busy="true" aria-label={t('common.loading')}>
      {#each Array(6) as _, i (i)}
        <div class={view === 'grid' ? 'card' : 'row-card'}>
          <span class="shot skeleton" style="animation-delay: {i * 60}ms"></span>
          <div class="w-text">
            <span class="skeleton sk-title" style="width: {[58, 44, 66, 50][i % 4]}%"></span>
            <span class="skeleton sk-sub"></span>
          </div>
          <div class="w-actions">
            {#each Array(2) as _, n (n)}<span class="skeleton sk-icon"></span>{/each}
            <div class="grow"></div>
            <span class="skeleton sk-play"></span>
          </div>
        </div>
      {/each}
    </div>
  {:else}
    <div class={view === 'grid' ? 'grid' : 'list'} style="--k: {cardSize.value}">
      {#each shown as w, i (w.folder)}
        <!-- svelte-ignore a11y_no_noninteractive_tabindex, a11y_no_noninteractive_element_interactions -->
        <article
          class={view === 'grid' ? 'card' : 'row-card'}
          tabindex="0"
          aria-label={t('worlds.openNamed', { name: w.name })}
          onclick={(e) => open(e, w)}
          onkeydown={(e) => openKey(e, w)}
          animate:flip={{ duration: flipMs }} in:fadeOnly|global={{ duration: DUR.med }} out:fadeOut={{ duration: DUR.med }}>
          <button class="remove" aria-label={t('worlds.deleteNamed', { name: w.name })} title={t('common.delete')} onclick={() => remove(w)}><Icon name="x" size={12} /></button>
          <div class="shot">
            {#if w.iconUrl}<img src={w.iconUrl} alt="" use:fadeLoad={w.iconUrl} />{:else}<Icon name="map" size={view === 'grid' ? 22 : 18} />{/if}
            {#if view === 'grid'}<span class="mode" class:hardcore={w.hardcore}>{modeLabel(w)}</span>{/if}
          </div>
          <div class="w-text">
            <h3 class="truncate">{w.name}</h3>
            <span class="sub truncate">{view === 'list' ? `${modeLabel(w)} · ` : ''}{ago(w.lastPlayed)} · {bytes(w.sizeBytes)}{w.cheats ? ` · ${t('worlds.cheats')}` : ''}{backupCounts.get(w.folder) ? ` · ${t('worlds.backupCountShort', { count: backupCounts.get(w.folder) ?? 0 })}` : ''}</span>
          </div>
          <div class="w-actions">
            <button class="icon-btn small" aria-label={t('worlds.backupNamed', { name: w.name })} title={t('worlds.backup')} onclick={() => backup(w)}><Icon name="archive" size={14} /></button>
            <button class="icon-btn small" aria-label={t('worlds.openFolder')} title={t('common.openFolder')} onclick={() => call('shell.openFolder', { kind: 'world', id: instanceId, sub: w.folder })}><Icon name="folder" size={14} /></button>
            <div class="grow"></div>
            <button class="btn btn-secondary sm play" aria-label={t('worlds.playNamed', { name: w.name })} title={t('common.play')} onclick={() => app.launch(instanceId, { world: w.folder })}><Icon name="play" size={12} /><span class="play-label">{t('common.play')}</span></button>
          </div>
        </article>
      {/each}
    </div>
  {/if}


  <DropOverlay icon="import" hint={t('worlds.dropHint')} inset={0} accept={(f) => /\.zip$/i.test(f.name)} {ondrop} />
  {/if}
</div>


<style>
  .tab {
    flex-grow: 1;
    min-height: 0;
    display: flex;
    flex-direction: column;
    gap: 16px;
  }
  .toolbar {
    display: flex;
    flex-wrap: wrap;
    align-items: center;
    gap: 10px;
  }
  .filter {
    flex: 1 1 240px;
    min-width: 160px;
    height: 36px;
  }
  .btn-secondary .count {

    min-width: 18px;
    height: 18px;
    padding: 0 5px;
    border-radius: var(--radius-s);
    background: rgba(255, 255, 255, 0.1);
    color: var(--text);
    font-family: var(--mono);
    font-size: 10.5px;
    font-weight: 500;
    line-height: 18px;
    text-align: center;
  }
  .grid {
    flex-grow: 1;
    min-height: 0;
    overflow-y: auto;
    overflow-x: hidden;
    display: grid;
    grid-template-columns: repeat(auto-fill, minmax(calc(150px + var(--k) * 410px), 1fr));
    grid-auto-rows: max-content;
    gap: 16px;
    align-content: start;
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
    gap: 8px;
  }
  .card {
    position: relative;
    min-width: 0;
    padding: 8px;
    border-radius: 12px;
    background: var(--panel);
    display: flex;
    flex-direction: column;
    gap: 10px;
    cursor: pointer;
    container-type: inline-size;
    transition: background-color 0.12s ease;
  }
  .card:focus-visible,
  .row-card:focus-visible {
    outline: 2px solid var(--accent-ring);
    outline-offset: 2px;
  }
  .row-card {
    position: relative;
    cursor: pointer;
    padding: calc(4px + var(--k) * 6px) 12px calc(4px + var(--k) * 6px) calc(4px + var(--k) * 6px);
    border-radius: 10px;
    background: var(--panel);
    display: flex;
    align-items: center;
    gap: 14px;
    transition: background-color 0.12s ease;
  }
  .card:hover,
  .row-card:hover {
    background: var(--panel-3);
  }
  .shot {
    position: relative;
    flex-shrink: 0;
    border-radius: 6px;
    overflow: hidden;
    background: var(--field);
    color: var(--muted-2);
    display: flex;
    align-items: center;
    justify-content: center;
  }
  .shot img {
    width: 100%;
    height: 100%;
    object-fit: cover;
  }
  .card .shot {
    aspect-ratio: 16 / 9;
  }
  .row-card .shot {
    width: calc(64px + var(--k) * 72px);
    height: auto;
    aspect-ratio: 16 / 9;
  }
  .mode {
    position: absolute;
    left: 8px;
    bottom: 8px;
    height: 20px;
    padding: 0 7px;
    border-radius: var(--radius-s);
    background: rgba(10, 11, 13, 0.6);
    backdrop-filter: blur(6px);
    color: #fff;
    font-size: 11px;
    font-weight: 600;
    line-height: 20px;
  }
  .mode.hardcore {
    color: var(--red);
  }
  .w-text {
    flex-grow: 1;
    min-width: 0;
    display: flex;
    flex-direction: column;
    gap: 3px;
  }
  .card .w-text {
    padding: 0 4px;
  }
  h3 {
    margin: 0;
    font-size: calc(13px + var(--k) * 4px);
    font-weight: 600;
  }
  .sub {
    font-size: 12px;
    color: var(--muted-2);
  }
  .sk-title {
    height: calc(13px + var(--k) * 4px);
    margin: 2px 0;
  }
  .sk-sub {
    width: 70%;
    height: 12px;
    margin: 1px 0;
  }
  .sk-icon {
    width: 30px;
    height: 30px;
    border-radius: 7px;
    flex-shrink: 0;
  }
  .sk-play {
    width: 86px;
    height: 32px;
  }
  .row-card .sk-play {
    width: 110px;
  }
  .w-actions {
    display: flex;
    align-items: center;
    gap: 6px;
  }
  .card .w-actions {
    min-width: 0;
    padding: 0 4px 4px;
  }
  .card .play {
    min-width: 0;
    flex-shrink: 1;
    overflow: hidden;
  }
  @container (max-width: 190px) {
    .card .play {
      width: 32px;
      padding: 0;
    }
    .card .play-label {
      display: none;
    }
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
  .card .remove {
    top: 14px;
    right: 14px;
  }
  .row-card .remove {
    top: -7px;
    right: -7px;
  }
  .card:hover .remove,
  .row-card:hover .remove,
  .card:focus-within .remove,
  .row-card:focus-within .remove {
    opacity: 1;
    transform: none;
  }
  .remove:hover {
    background: var(--red);
    color: #fff;
  }
  .row-card .w-actions .grow {
    width: 6px;
    flex-grow: 0;
  }
  .row-card .play {
    min-width: 110px;
    justify-content: center;
  }
  .icon-btn.small {
    width: 30px;
    height: 30px;
    border-radius: 7px;
    background: var(--panel-4);
    color: var(--muted);
  }
  .icon-btn.small:hover {
    background: #3e3e3e;
    color: var(--text);
  }
  .square {
    width: 36px;
    padding: 0;
  }
  .tab {
    position: relative;
  }
  .empty {
    flex-grow: 1;
    display: flex;
    flex-direction: column;
    align-items: center;
    justify-content: center;
    gap: 10px;
    color: var(--muted-2);
    border-radius: 12px;
    box-shadow: inset 0 0 0 1.5px var(--panel-3);
  }
</style>
