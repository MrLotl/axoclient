<script lang="ts">
  import { flip } from 'svelte/animate';
  import Dialog from '../../lib/components/Dialog.svelte';
  import Icon from '../../lib/components/Icon.svelte';
  import { app } from '../../lib/stores/app.svelte';
  import { call } from '../../lib/bridge/bridge';
  import { t } from '../../lib/i18n';
  import { ago, bytes } from '../../lib/util/format';
  import { fadeOut, reducedMotion, DUR } from '../../lib/util/motion';
  import type { BackupInfo, WorldInfo } from '../../lib/types';

  // Welt-Backups nach Welt gruppiert: wiederherstellen oder (nach kurzer Rückfrage in der Zeile) löschen
  let {
    instanceId,
    backups = $bindable(),
    worlds,
    onrestored,
    onclose
  }: { instanceId: string; backups: BackupInfo[]; worlds: WorldInfo[]; onrestored: () => void; onclose: () => void } = $props();

  const flipMs = reducedMotion() ? 0 : DUR.med;
  let confirming = $state<string | null>(null);
  let busy = $state<string | null>(null);

  // Neueste Welt zuerst, in jeder Welt das neueste Backup zuerst (so liefert es der Dienst schon)
  const groups = $derived.by(() => {
    const byWorld = new Map<string, BackupInfo[]>();
    for (const backup of backups) {
      byWorld.set(backup.world, [...(byWorld.get(backup.world) ?? []), backup]);
    }
    return [...byWorld.entries()].map(([folder, items]) => ({
      folder,
      world: worlds.find((w) => w.folder === folder) ?? null,
      items,
      size: items.reduce((sum, b) => sum + b.sizeBytes, 0)
    }));
  });
  const totalSize = $derived(backups.reduce((sum, b) => sum + b.sizeBytes, 0));

  function date(iso: string) {
    return new Date(iso).toLocaleString('de-DE', { dateStyle: 'medium', timeStyle: 'short' });
  }

  async function restore(backup: BackupInfo) {
    busy = backup.file;
    try {
      const name = await call<string>('worlds.restore', { id: instanceId, file: backup.file });
      app.toast(t('worlds.restored', { name }), 'success');
      onrestored();
    } catch (e) {
      app.error(e);
    } finally {
      busy = null;
    }
  }

  async function remove(backup: BackupInfo) {
    busy = backup.file;
    try {
      backups = await call<BackupInfo[]>('worlds.deleteBackup', { id: instanceId, file: backup.file });
      confirming = null;
    } catch (e) {
      app.error(e);
    } finally {
      busy = null;
    }
  }
</script>

<Dialog
  title={t('worlds.backupsTitle')}
  subtitle={backups.length ? t('worlds.backupsSummary', { count: backups.length, size: bytes(totalSize) }) : t('worlds.backupsHint')}
  icon="archive"
  width={600}
  {onclose}>
  {#if backups.length === 0}
    <div class="empty">
      <Icon name="archive" size={22} />
      <strong>{t('worlds.noBackups')}</strong>
      <span class="hint">{t('worlds.noBackupsText')}</span>
    </div>
  {:else}
    <div class="groups">
      {#each groups as group (group.folder)}
        <section class="group" out:fadeOut={{ duration: DUR.fast }}>
          <header class="group-head">
            <span class="thumb">
              {#if group.world?.iconUrl}<img src={group.world.iconUrl} alt="" />{:else}<Icon name="map" size={16} />{/if}
            </span>
            <span class="col grow" style="min-width: 0; gap: 1px">
              <strong class="truncate">{group.world?.name ?? group.folder}</strong>
              <span class="hint">
                {group.items.length === 1 ? t('worlds.backupCountOne') : t('worlds.backupCount', { count: group.items.length })} · {bytes(group.size)}{group.world ? '' : ` · ${t('worlds.backupWorldGone')}`}
              </span>
            </span>
          </header>
          <div class="items">
            {#each group.items as backup (backup.file)}
              <div class="item" animate:flip={{ duration: flipMs }} out:fadeOut={{ duration: DUR.fast }}>
                <Icon name="clock" size={14} />
                <span class="col grow" style="min-width: 0; gap: 1px">
                  <span class="when truncate">{date(backup.createdAt)}</span>
                  <span class="hint">{ago(backup.createdAt)} · {bytes(backup.sizeBytes)}</span>
                </span>
                {#if confirming === backup.file}
                  <span class="hint ask">{t('worlds.deleteBackupAsk')}</span>
                  <button class="btn btn-ghost sm" disabled={busy !== null} onclick={() => (confirming = null)}>{t('common.cancel')}</button>
                  <button class="btn btn-danger sm" disabled={busy !== null} onclick={() => remove(backup)}>
                    {#if busy === backup.file}<span class="spinner"></span>{/if}{t('common.delete')}
                  </button>
                {:else}
                  <button class="btn btn-second sm" disabled={busy !== null} onclick={() => restore(backup)}>
                    {#if busy === backup.file}<span class="spinner dark"></span>{:else}<Icon name="refresh" size={13} />{/if}{t('worlds.restore')}
                  </button>
                  <button
                    class="icon-btn small"
                    disabled={busy !== null}
                    aria-label={t('worlds.deleteBackupNamed', { date: date(backup.createdAt) })}
                    title={t('common.delete')}
                    onclick={() => (confirming = backup.file)}>
                    <Icon name="trash" size={14} />
                  </button>
                {/if}
              </div>
            {/each}
          </div>
        </section>
      {/each}
    </div>
  {/if}
</Dialog>

<style>
  .hint {
    font-size: 12px;
    color: var(--muted-2);
  }
  .empty {
    display: flex;
    flex-direction: column;
    align-items: center;
    gap: 6px;
    padding: 28px 0 20px;
    color: var(--muted-2);
    text-align: center;
  }
  .empty strong {
    color: var(--text-strong);
    font-size: 14px;
  }
  .groups {
    display: flex;
    flex-direction: column;
    gap: 18px;
    max-height: 60vh;
    overflow-y: auto;
    overflow-x: hidden;
  }
  .group-head {
    display: flex;
    align-items: center;
    gap: 12px;
    margin-bottom: 8px;
  }
  .group-head strong {
    font-size: 14px;
    color: var(--text-strong);
  }
  .thumb {
    width: 40px;
    height: 40px;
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
  .items {
    display: flex;
    flex-direction: column;
    gap: 4px;
  }
  .item {
    display: flex;
    align-items: center;
    gap: 10px;
    padding: 8px 10px 8px 12px;
    border-radius: var(--radius-m);
    background: var(--panel-2);
    color: var(--muted-2);
  }
  .when {
    font-size: 13px;
    font-weight: 600;
    color: var(--text);
  }
  .ask {
    flex-shrink: 0;
  }
  .icon-btn.small {
    width: 30px;
    height: 30px;
    border-radius: 7px;
    background: var(--panel-4);
    color: var(--muted);
  }
  .icon-btn.small:hover:not(:disabled) {
    background: var(--red-soft);
    color: var(--red);
  }
</style>
