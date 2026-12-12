<script lang="ts">
  import { onMount } from 'svelte';
  import { flip } from 'svelte/animate';
  import { app } from '../../lib/stores/app.svelte';
  import { call, on } from '../../lib/bridge/bridge';
  import { t } from '../../lib/i18n';
  import Icon from '../../lib/components/Icon.svelte';
  import Segmented from '../../lib/components/Segmented.svelte';
  import Toggle from '../../lib/components/Toggle.svelte';
  import ContentBrowser from './ContentBrowser.svelte';
  import { ago, bytes } from '../../lib/util/format';
  import { fadeSlide, fadeOut, fadeLoad, fadeOnly, reducedMotion, DUR } from '../../lib/util/motion';
  import type { BackupInfo, DatapackItem, Instance, JobInfo, WorldInfo } from '../../lib/types';

  let {
    instance,
    world,
    backups = $bindable(),
    onback,
    onchanged
  }: { instance: Instance; world: WorldInfo; backups: BackupInfo[]; onback: () => void; onchanged: () => void } = $props();

  type Mode = 'installed' | 'discover' | 'backups';
  let mode = $state<Mode>('installed');
  let discovered = $state(false);
  $effect.pre(() => {
    if (mode === 'discover') {
      discovered = true;
    }
  });

  let items = $state<DatapackItem[]>([]);
  let loaded = $state(false);
  let query = $state('');
  let toolbarSlot = $state<HTMLElement>();
  let backingUp = $state(false);
  let confirming = $state<string | null>(null);
  let busy = $state<string | null>(null);
  const flipMs = reducedMotion() ? 0 : DUR.med;

  const worldBackups = $derived(backups.filter((b) => b.world === world.folder).sort((a, b) => Date.parse(b.createdAt) - Date.parse(a.createdAt)));
  const shown = $derived(items.filter((d) => !query.trim() || d.name.toLowerCase().includes(query.trim().toLowerCase()) || d.file.toLowerCase().includes(query.trim().toLowerCase())));
  const modeLabel = $derived(world.hardcore ? t('worlds.modes.hardcore') : t(`worlds.modes.${world.gameMode}`));
  const modeOptions = $derived([
    { value: 'installed' as Mode, label: t('content.installed'), count: loaded ? items.length : null },
    { value: 'discover' as Mode, label: t('content.discover') },
    { value: 'backups' as Mode, label: t('worlds.backupsButton'), count: worldBackups.length }
  ]);

  async function load() {
    try {
      items = await call<DatapackItem[]>('datapacks.list', { id: instance.id, folder: world.folder });
    } catch (e) {
      app.error(e);
    } finally {
      loaded = true;
    }
  }

  async function loadBackups() {
    try {
      backups = await call<BackupInfo[]>('worlds.backups', { id: instance.id });
    } catch (e) {
      app.error(e);
    }
  }

  onMount(() => {
    load();
    return on<JobInfo>('job.changed', (job) => {
      if (job.subject !== instance.id) {
        return;
      }
      if (job.kind === 'datapack.install' && job.state === 'succeeded') {
        load();
      }
      if (job.kind === 'world.backup' && (job.state === 'succeeded' || job.state === 'failed' || job.state === 'cancelled')) {
        backingUp = false;
        if (job.state === 'succeeded') {
          loadBackups();
        }
      }
    });
  });

  function onKey(event: KeyboardEvent) {
    if (event.key !== 'Escape' || app.dialog || event.defaultPrevented) {
      return;
    }
    const target = event.target as HTMLElement | null;
    if (target?.closest('input, textarea, [contenteditable="true"], [role="dialog"]')) {
      return;
    }
    event.preventDefault();
    onback();
  }

  async function backup() {
    backingUp = true;
    try {
      await call('worlds.backup', { id: instance.id, folder: world.folder });
    } catch (e) {
      backingUp = false;
      app.error(e);
    }
  }

  async function toggle(item: DatapackItem) {
    try {
      items = await call<DatapackItem[]>('datapacks.setEnabled', { id: instance.id, world: world.folder, file: item.file, enabled: !item.enabled });
    } catch (e) {
      app.error(e);
    }
  }

  function remove(item: DatapackItem) {
    app.dialog = {
      kind: 'confirm',
      data: {
        title: t('datapacks.removeTitle', { name: item.name }),
        text: t('datapacks.removeText'),
        confirm: t('common.remove'),
        danger: true,
        icon: 'trash',
        onconfirm: async () => {
          try {
            items = await call<DatapackItem[]>('datapacks.remove', { id: instance.id, world: world.folder, file: item.file });
          } catch (e) {
            app.error(e);
          }
        }
      }
    };
  }

  function date(iso: string) {
    return new Date(iso).toLocaleString('de-DE', { dateStyle: 'medium', timeStyle: 'short' });
  }

  async function restore(item: BackupInfo) {
    busy = item.file;
    try {
      const name = await call<string>('worlds.restore', { id: instance.id, file: item.file });
      app.toast(t('worlds.restored', { name }), 'success');
      onchanged();
    } catch (e) {
      app.error(e);
    } finally {
      busy = null;
    }
  }

  async function removeBackup(item: BackupInfo) {
    busy = item.file;
    try {
      backups = await call<BackupInfo[]>('worlds.deleteBackup', { id: instance.id, file: item.file });
      confirming = null;
    } catch (e) {
      app.error(e);
    } finally {
      busy = null;
    }
  }
</script>

<svelte:window onkeydown={onKey} />

<div class="detail">
  <header class="head" in:fadeSlide={{ y: 6, duration: DUR.med }}>
    <button class="icon-btn back" aria-label={t('worlds.backToList')} title={t('worlds.backToList')} onclick={onback}><Icon name="chevronLeft" /></button>
    <span class="thumb">
      {#if world.iconUrl}<img src={world.iconUrl} alt="" use:fadeLoad={world.iconUrl} />{:else}<Icon name="map" size={20} />{/if}
    </span>
    <div class="title">
      <h2 class="truncate">{world.name}</h2>
      <span class="sub truncate">
        <span class="mode" class:hardcore={world.hardcore}>{modeLabel}</span>
        {world.version ? `${world.version} · ` : ''}{ago(world.lastPlayed)} · {bytes(world.sizeBytes)}{world.cheats ? ` · ${t('worlds.cheats')}` : ''}
      </span>
    </div>
    <div class="head-actions">
      <button class="btn btn-tool" disabled={backingUp} onclick={backup}>
        {#if backingUp}<span class="spinner dark"></span>{:else}<Icon name="archive" />{/if}{t('worlds.backup')}
      </button>
      <button class="btn btn-tool square" aria-label={t('common.openFolder')} title={t('common.openFolder')} onclick={() => call('shell.openFolder', { kind: 'world', id: instance.id, sub: world.folder })}><Icon name="folder" /></button>
      <button class="btn btn-second play" onclick={() => app.launch(instance.id, { world: world.folder })}><Icon name="play" size={13} />{t('common.play')}</button>
    </div>
  </header>

  <div class="toolbar">
    <Segmented bind:value={mode} label={t('datapacks.manage', { name: world.name })} options={modeOptions} />
    <div class="toolbar-slot" class:hidden={mode !== 'discover'} bind:this={toolbarSlot}></div>
    <div class="tools" class:hidden={mode !== 'installed'}>
      <label class="field filter">
        <span style="color: var(--muted-2); display: flex"><Icon name="search" /></span>
        <input bind:value={query} placeholder={t('datapacks.filter')} aria-label={t('datapacks.filter')} />
        {#if query}
          <button class="icon-btn flat small" aria-label={t('common.clearSearch')} title={t('common.clearSearch')} onclick={() => (query = '')}><Icon name="x" size={12} /></button>
        {/if}
      </label>
      <button class="btn btn-tool square" aria-label={t('datapacks.openFolder')} title={t('datapacks.openFolder')} onclick={() => call('shell.openFolder', { kind: 'worldDatapacks', id: instance.id, sub: world.folder })}><Icon name="folder" /></button>
    </div>
    <div class="tools" class:hidden={mode !== 'backups'}>
      <span class="grow"></span>
      {#if worldBackups.length}
        <span class="stat-pill">
          <span>{worldBackups.length === 1 ? t('worlds.backupCountOne') : t('worlds.backupCount', { count: worldBackups.length })}</span>
          <span class="sep" aria-hidden="true"></span>
          <span class="dim">{bytes(worldBackups.reduce((sum, b) => sum + b.sizeBytes, 0))}</span>
        </span>

      {/if}
    </div>
  </div>

  {#if discovered}
    <div class="pane" class:hidden={mode !== 'discover'}>
      <ContentBrowser {instance} type="dataPack" installed={items} world={world.folder} toolbarTarget={toolbarSlot} />
    </div>
  {/if}

  <div class="pane" class:hidden={mode !== 'installed'}>
    {#if !loaded}
      <div class="list" aria-busy="true" aria-label={t('common.loading')}>
        {#each Array(4) as _, i (i)}
          <div class="row">
            <span class="skeleton row-icon" style="animation-delay: {i * 60}ms"></span>
            <span class="row-text">
              <span class="skeleton sk-line" style="width: {[34, 26, 40, 30][i % 4]}%"></span>
              <span class="skeleton sk-line short"></span>
            </span>
          </div>
        {/each}
      </div>
    {:else if items.length === 0}
      <div class="empty" in:fadeSlide={{ y: 10, duration: DUR.slow }}>
        <span class="empty-icon"><Icon name="puzzle" size={22} /></span>
        <h3>{t('datapacks.empty')}</h3>
        <p>{t('datapacks.emptyHint')}</p>
        <button class="btn btn-second" onclick={() => (mode = 'discover')}><Icon name="plus" />{t('content.datapacks.add')}</button>
      </div>
    {:else}
      <div class="list">
        {#each shown as d (d.file)}
          <div class="row" class:off={!d.enabled} animate:flip={{ duration: flipMs }} in:fadeOnly|global={{ duration: DUR.med }} out:fadeOut={{ duration: DUR.med }}>
            {#if d.iconUrl}<img class="row-icon" src={d.iconUrl} alt="" use:fadeLoad={d.iconUrl} />{:else}<span class="row-icon no-icon"><Icon name={d.isFolder ? 'folder' : 'puzzle'} size={18} /></span>{/if}
            <span class="row-text">
              <span class="row-name truncate">{d.name}</span>
              <span class="row-sub truncate">{d.version ? `${d.version} · ` : ''}{d.isFolder ? t('datapacks.folder') : d.file} · {bytes(d.size)}</span>
            </span>
            {#if d.isFolder}
              <span class="folder-hint" title={t('datapacks.folderToggle')}><Icon name="info" size={13} /></span>
            {:else}
              <Toggle checked={d.enabled} label={t('datapacks.enabledNamed', { name: d.name })} onchange={() => toggle(d)} />
            {/if}
            <button class="remove" aria-label={t('datapacks.removeNamed', { name: d.name })} title={t('common.remove')} onclick={() => remove(d)}><Icon name="x" size={12} /></button>
          </div>
        {/each}
      </div>
      <p class="hint"><Icon name="info" size={12} />{t('datapacks.worldgenNote')}</p>
    {/if}
  </div>

  <div class="pane" class:hidden={mode !== 'backups'}>
    {#if worldBackups.length === 0}
      <div class="empty">
        <span class="empty-icon"><Icon name="archive" size={22} /></span>
        <h3>{t('worlds.noBackups')}</h3>
        <p>{t('worlds.noBackupsWorld')}</p>
        <button class="btn btn-second" disabled={backingUp} onclick={backup}>
          {#if backingUp}<span class="spinner dark"></span>{:else}<Icon name="archive" />{/if}{t('worlds.backup')}
        </button>
      </div>
    {:else}
      <div class="list">
        {#each worldBackups as b (b.file)}
          <div class="row backup" animate:flip={{ duration: flipMs }} in:fadeOnly|global={{ duration: DUR.med }} out:fadeOut={{ duration: DUR.fast }}>
            <span class="row-icon no-icon"><Icon name="history" size={16} /></span>
            <span class="row-text">
              <span class="row-name truncate">{date(b.createdAt)}</span>
              <span class="row-sub">{ago(b.createdAt)} · {bytes(b.sizeBytes)}</span>
            </span>
            {#if confirming === b.file}
              <span class="row-sub ask">{t('worlds.deleteBackupAsk')}</span>
              <button class="btn btn-ghost sm" disabled={busy !== null} onclick={() => (confirming = null)}>{t('common.cancel')}</button>
              <button class="btn btn-danger sm" disabled={busy !== null} onclick={() => removeBackup(b)}>
                {#if busy === b.file}<span class="spinner"></span>{/if}{t('common.delete')}
              </button>
            {:else}
              <button class="btn btn-second sm" disabled={busy !== null} title={t('worlds.restoreHint')} onclick={() => restore(b)}>
                {#if busy === b.file}<span class="spinner dark"></span>{:else}<Icon name="refresh" size={13} />{/if}{t('worlds.restore')}
              </button>
              <button class="remove" disabled={busy !== null} aria-label={t('worlds.deleteBackupNamed', { date: date(b.createdAt) })} title={t('common.delete')} onclick={() => (confirming = b.file)}><Icon name="x" size={12} /></button>
            {/if}
          </div>
        {/each}
      </div>
      <p class="hint"><Icon name="info" size={12} />{t('worlds.restoreHint')}</p>
    {/if}
  </div>
</div>

<style>
  .detail {
    flex-grow: 1;
    min-height: 0;
    display: flex;
    flex-direction: column;
    gap: 16px;
  }
  .head {
    flex-shrink: 0;
    display: flex;
    align-items: center;
    gap: 14px;
    min-width: 0;
  }
  .back {
    flex-shrink: 0;
  }
  .thumb {
    width: 96px;
    aspect-ratio: 16 / 9;
    flex-shrink: 0;
    border-radius: 8px;
    overflow: hidden;
    background: var(--field);
    color: var(--muted-2);
    display: grid;
    place-items: center;
  }
  .thumb img {
    width: 100%;
    height: 100%;
    object-fit: cover;
  }
  .title {
    flex-grow: 1;
    min-width: 0;
    display: flex;
    flex-direction: column;
    gap: 4px;
  }
  h2 {
    margin: 0;
    font-size: 20px;
    font-weight: 700;
    color: var(--text-strong);
  }
  .sub {
    display: flex;
    align-items: center;
    gap: 8px;
    font-size: 12.5px;
    color: var(--muted-2);
  }
  .mode {
    flex-shrink: 0;
    height: 20px;
    padding: 0 7px;
    border-radius: 5px;
    background: rgba(76, 141, 255, 0.85);
    color: #fff;
    font-size: 11px;
    font-weight: 600;
    line-height: 20px;
  }
  .mode.hardcore {
    background: rgba(244, 112, 103, 0.9);
  }
  .head-actions {
    flex-shrink: 0;
    display: flex;
    align-items: center;
    gap: 8px;
  }
  .play {
    min-width: 110px;
    justify-content: center;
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
  .filter {
    flex: 1 1 240px;
    min-width: 160px;
    height: 36px;
  }
  .square {
    width: 36px;
    padding: 0;
    justify-content: center;
  }
  .pane {
    flex-grow: 1;
    min-height: 0;
    display: flex;
    flex-direction: column;
    gap: 12px;
    animation: pane-in var(--dur-med) var(--ease-out);
  }
  @keyframes pane-in {
    from {
      opacity: 0;
      transform: translateY(6px);
    }
  }
  @media (prefers-reduced-motion: reduce) {
    .pane {
      animation: none;
    }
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
  .row {
    position: relative;
    flex-shrink: 0;
    padding: 10px 14px 10px 10px;
    border-radius: 10px;
    background: var(--panel);
    display: flex;
    align-items: center;
    gap: 12px;
    transition: background-color 0.12s ease, opacity 0.12s ease;
  }
  .row:hover {
    background: var(--panel-3);
  }
  .row.off .row-text,
  .row.off .row-icon {
    opacity: 0.55;
  }
  .row-icon {
    width: 40px;
    height: 40px;
    border-radius: 9px;
    flex-shrink: 0;
    object-fit: cover;
  }
  .no-icon {
    display: flex;
    align-items: center;
    justify-content: center;
    background: var(--accent-soft-strong);
    color: var(--accent-text);
  }
  .backup .no-icon {
    background: var(--panel-4);
    color: var(--muted);
  }
  .row-text {
    flex-grow: 1;
    min-width: 0;
    display: flex;
    flex-direction: column;
    gap: 3px;
  }
  .row-name {
    font-size: 14px;
    font-weight: 600;
    color: var(--text);
  }
  .row-sub {
    font-size: 12px;
    color: var(--muted-2);
  }
  .ask {
    flex-shrink: 0;
  }
  .folder-hint {
    display: flex;
    color: var(--muted-2);
  }
  .sk-line {
    height: 12px;
    margin: 2px 0;
    border-radius: 4px;
  }
  .sk-line.short {
    width: 22%;
    height: 10px;
  }
  .remove {
    position: absolute;
    z-index: 1;
    top: -7px;
    right: -7px;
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
  .row:hover .remove,
  .remove:focus-visible {
    opacity: 1;
    transform: none;
  }
  .remove:hover:not(:disabled) {
    background: var(--red);
    color: #fff;
  }
  .hint {
    flex-shrink: 0;
    margin: 0;
    font-size: 11.5px;
    color: var(--muted-2);
    display: flex;
    align-items: center;
    gap: 6px;
  }
  .empty {
    flex-grow: 1;
    display: flex;
    flex-direction: column;
    align-items: center;
    justify-content: center;
    gap: 10px;
    padding: 24px;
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
  .empty h3 {
    margin: 0;
    font-size: 16px;
  }
  .empty p {
    margin: 0 0 4px;
    max-width: 440px;
    font-size: 13px;
    color: var(--muted);
    line-height: 1.5;
  }
</style>
