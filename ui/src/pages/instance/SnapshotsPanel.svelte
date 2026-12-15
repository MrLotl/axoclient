<script lang="ts">
  import { onMount } from 'svelte';
  import { app } from '../../lib/stores/app.svelte';
  import { call, on } from '../../lib/bridge/bridge';
  import { t } from '../../lib/i18n';
  import Icon from '../../lib/components/Icon.svelte';
  import { bytes, versionLabel } from '../../lib/util/format';
  import type { SnapshotInfo } from '../../lib/types';

  let { instanceId, blocked = false, onrestored }: { instanceId: string; blocked?: boolean; onrestored?: () => void } = $props();

  let snapshots = $state<SnapshotInfo[]>([]);
  let loaded = $state(false);
  let label = $state('');
  let busy = $state(false);

  const running = $derived(app.running.includes(instanceId));
  const job = $derived(app.jobFor('instance.snapshot', instanceId) ?? app.jobFor('instance.restore', instanceId));

  async function load() {
    try {
      snapshots = await call<SnapshotInfo[]>('snapshots.list', { id: instanceId });
    } catch (e) {
      app.error(e);
    } finally {
      loaded = true;
    }
  }

  onMount(() => {
    load();
    return on<{ instanceId: string }>('snapshots.changed', (d) => d?.instanceId === instanceId && load());
  });

  async function create() {
    busy = true;
    try {
      snapshots = await call<SnapshotInfo[]>('snapshots.create', { id: instanceId, label: label.trim() || null });
      label = '';
      app.toast(t('instance.snapshots.created'), 'success');
    } catch (e) {
      app.error(e);
    } finally {
      busy = false;
    }
  }

  function title(s: SnapshotInfo) {
    if (s.label) {
      return s.label;
    }
    return s.reason ? t(`instance.snapshots.reasons.${s.reason}`) : t('instance.snapshots.manual');
  }

  function date(iso: string) {
    return new Date(iso).toLocaleString('de-DE', { dateStyle: 'medium', timeStyle: 'short' });
  }

  function restore(s: SnapshotInfo) {
    app.dialog = {
      kind: 'confirm',
      data: {
        title: t('instance.snapshots.restoreTitle'),
        text: t('instance.snapshots.restoreText', { date: date(s.createdAt) }),
        confirm: t('instance.snapshots.restore'),
        icon: 'history',
        onconfirm: async () => {
          busy = true;
          try {
            snapshots = await call<SnapshotInfo[]>('snapshots.restore', { id: instanceId, file: s.file });
            app.toast(t('instance.snapshots.restored'), 'success');
            onrestored?.();
          } catch (e) {
            app.error(e);
          } finally {
            busy = false;
          }
        }
      }
    };
  }

  function remove(s: SnapshotInfo) {
    app.dialog = {
      kind: 'confirm',
      data: {
        title: t('instance.snapshots.deleteTitle'),
        text: t('instance.snapshots.deleteText', { date: date(s.createdAt) }),
        confirm: t('common.delete'),
        danger: true,
        icon: 'trash',
        onconfirm: async () => {
          try {
            snapshots = await call<SnapshotInfo[]>('snapshots.delete', { id: instanceId, file: s.file });
          } catch (e) {
            app.error(e);
          }
        }
      }
    };
  }
</script>

<div class="create">
  <span class="field grow"><input bind:value={label} maxlength="60" placeholder={t('instance.snapshots.labelPlaceholder')} aria-label={t('instance.snapshots.label')} onkeydown={(e) => e.key === 'Enter' && !busy && create()} /></span>
  <button class="btn btn-secondary" disabled={busy || !!job || blocked} onclick={create}>
    {#if busy && !job}<span class="spinner"></span>{:else}<Icon name="archive" size={15} />{/if}{t('instance.snapshots.create')}
  </button>
</div>
{#if job}
  <div class="progress">
    <span class="truncate">{t(job.kind === 'instance.restore' ? 'instance.snapshots.restoring' : 'instance.snapshots.creating')}</span>
    <div class="bar"><span style="width: {job.progress === null ? 30 : Math.max(3, job.progress * 100)}%" class:indeterminate={job.progress === null}></span></div>
  </div>
{/if}
{#if blocked}<p class="note"><Icon name="info" size={14} />{t('instance.snapshots.saveFirst')}</p>{/if}

{#if loaded && snapshots.length === 0}
  <p class="empty">{t('instance.snapshots.empty')}</p>
{:else}
  <ul class="list">
    {#each snapshots as s (s.file)}
      <li class="row">
        <span class="row-icon" class:auto={!!s.reason}><Icon name={s.reason ? 'history' : 'archive'} size={15} /></span>
        <span class="text">
          <span class="name truncate">{title(s)}</span>
          <span class="desc">{date(s.createdAt)} · {versionLabel(s.minecraft, s.loader)} · {t('instances.mods', { count: s.modCount })} · {bytes(s.sizeBytes)}</span>
        </span>
        <button class="btn btn-secondary sm" disabled={busy || !!job || running} title={running ? t('instances.running') : undefined} onclick={() => restore(s)}>
          <Icon name="history" size={13} />{t('instance.snapshots.restore')}
        </button>
        <button class="icon-btn trash" aria-label={t('instance.snapshots.deleteNamed', { name: title(s) })} title={t('common.delete')} disabled={busy || !!job} onclick={() => remove(s)}><Icon name="trash" size={14} /></button>
      </li>
    {/each}
  </ul>
{/if}

<style>
  .create {
    display: flex;
    gap: 8px;
    padding: 6px 0 12px;
  }
  .grow {
    flex-grow: 1;
    min-width: 0;
  }
  .progress {
    display: flex;
    flex-direction: column;
    gap: 6px;
    padding-bottom: 12px;
    font-size: 12px;
    color: var(--accent-text);
  }
  .bar {
    height: 4px;
    border-radius: 2px;
    background: var(--line-2);
    overflow: hidden;
  }
  .bar span {
    display: block;
    height: 100%;
    background: var(--accent);
    transition: width 0.25s ease;
  }
  .bar span.indeterminate {
    animation: axo-indeterminate 1.2s ease-in-out infinite;
  }
  .note {
    display: flex;
    align-items: center;
    gap: 8px;
    padding-bottom: 12px;
    font-size: 12.5px;
    color: var(--muted-2);
  }
  .empty {
    padding: 14px 0 16px;
    border-top: 1px solid var(--line);
    font-size: 12.5px;
    color: var(--muted-2);
  }
  .list {
    list-style: none;
    margin: 0;
    padding: 0 0 8px;
  }
  .row {
    min-height: 56px;
    padding: 10px 0;
    border-top: 1px solid var(--line);
    display: flex;
    align-items: center;
    gap: 12px;
  }
  .row-icon {
    width: 32px;
    height: 32px;
    flex-shrink: 0;
    border-radius: var(--radius-m);
    background: var(--accent-soft);
    color: var(--accent-text);
    display: flex;
    align-items: center;
    justify-content: center;
  }
  .row-icon.auto {
    background: rgba(255, 255, 255, 0.06);
    color: var(--muted);
  }
  .text {
    flex-grow: 1;
    min-width: 0;
    display: flex;
    flex-direction: column;
    gap: 3px;
  }
  .name {
    font-size: 13.5px;
    font-weight: 600;
    color: var(--text);
  }
  .desc {
    font-size: 12px;
    color: var(--muted-2);
  }
</style>
