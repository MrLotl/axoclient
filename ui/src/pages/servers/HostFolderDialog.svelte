<script lang="ts">
  import { onMount, untrack } from 'svelte';
  import Dialog from '../../lib/components/Dialog.svelte';
  import Icon from '../../lib/components/Icon.svelte';
  import { app } from '../../lib/stores/app.svelte';
  import { call } from '../../lib/bridge/bridge';
  import { t } from '../../lib/i18n';
  import type { HostFolders, RemoteHost } from '../../lib/types';

  // Ordner auf einem anderen Rechner auswählen.
  let { host, path, onclose, onpick }: { host: RemoteHost; path: string; onclose: () => void; onpick: (path: string) => void } = $props();

  let current = $state<HostFolders | null>(null);
  let loading = $state(false);
  let naming = $state(false);
  let newName = $state('');

  async function open(target: string | null) {
    loading = true;
    try {
      current = await call<HostFolders>('remote.folders', { host: host.id, path: target });
    } catch (e) {
      app.error(e);
    } finally {
      loading = false;
    }
  }

  // Den Standardordner legt erst der erste Server an, dann geht es ganz oben los.
  onMount(async () => {
    const start = untrack(() => path);
    try {
      current = await call<HostFolders>('remote.folders', { host: host.id, path: start });
    } catch {
      await open(null);
    }
  });

  async function create() {
    if (!current || !newName.trim()) {
      return;
    }
    loading = true;
    try {
      current = await call<HostFolders>('remote.createFolder', { host: host.id, path: current.path, name: newName.trim() });
      naming = false;
      newName = '';
    } catch (e) {
      app.error(e);
    } finally {
      loading = false;
    }
  }
</script>

<Dialog title={t('remote.folder.title')} subtitle={t('remote.folder.subtitle', { name: host.name })} icon="folder" width={520} {onclose}>
  <div class="bar">
    <button class="icon-btn" disabled={loading || !current || current.parent === null} aria-label={t('remote.folder.up')} title={t('remote.folder.up')} onclick={() => open(current!.parent)}><Icon name="chevronUp" size={16} /></button>
    <span class="path mono truncate" title={current?.path}>{current?.path || t('remote.folder.drives')}</span>
    <button class="btn btn-secondary sm" disabled={loading || !current?.path} onclick={() => (naming = !naming)}><Icon name="plus" size={13} />{t('remote.folder.new')}</button>
  </div>
  {#if naming}
    <div class="bar">
      <!-- svelte-ignore a11y_autofocus -->
      <span class="field grow"><input bind:value={newName} maxlength="100" autofocus aria-label={t('remote.folder.newName')} placeholder={t('remote.folder.newName')} onkeydown={(e) => e.key === 'Enter' && create()} /></span>
      <button class="btn btn-secondary" disabled={loading || !newName.trim()} onclick={create}>{t('remote.folder.create')}</button>
    </div>
  {/if}
  <ul class="list" aria-busy={loading}>
    {#each current?.folders ?? [] as folder (folder.path)}
      <li><button class="menu-item" disabled={loading} onclick={() => open(folder.path)}><Icon name="folder" size={15} /><span class="truncate grow">{folder.name}</span><Icon name="chevronRight" size={13} /></button></li>
    {:else}
      <li class="none">{current ? t('remote.folder.empty') : t('common.loading')}</li>
    {/each}
  </ul>
  {#snippet footer()}
    <button class="btn btn-secondary" onclick={onclose}>{t('common.cancel')}</button>
    <button class="btn btn-primary" disabled={!current?.path} onclick={() => onpick(current!.path)}>{t('remote.folder.pick')}</button>
  {/snippet}
</Dialog>

<style>
  .bar {
    display: flex;
    align-items: center;
    gap: 10px;
  }
  .path {
    flex-grow: 1;
    min-width: 0;
    font-size: 13px;
    color: var(--text);
  }
  .list {
    height: 280px;
    margin: 0;
    padding: 6px;
    overflow-y: auto;
    list-style: none;
    border-radius: var(--radius-m);
    background: rgba(255, 255, 255, 0.03);
    box-shadow: inset 0 0 0 1px var(--line);
  }
  .list .menu-item {
    width: 100%;
  }
  .list :global(svg) {
    flex-shrink: 0;
    color: var(--muted);
  }
  .none {
    padding: 16px;
    font-size: 13px;
    color: var(--muted-2);
    text-align: center;
  }
</style>
