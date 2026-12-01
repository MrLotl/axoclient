<script lang="ts">
  import Icon from './Icon.svelte';
  import Head from './Head.svelte';
  import ImageBox from './ImageBox.svelte';
  import { app } from '../stores/app.svelte';
  import { call } from '../bridge/bridge';
  import { t } from '../i18n';
  import { ago } from '../util/format';
  import type { SharedPackView } from '../types';

  /** Eine geteilte Instanz: als Host veröffentlichen und einladen, als Abonnent Stand und Ende des Abos. */
  let { view, onclose }: { view: SharedPackView; onclose: () => void } = $props();

  let busy = $state(false);
  let changed = $state(false);
  let publishing = $state(false);
  let note = $state('');

  const pack = $derived(view.pack);
  const owner = $derived(pack.role === 'owner');
  const instance = $derived(app.instances.find((i) => i.id === view.instanceId));
  const current = $derived(view.installed >= pack.revision);

  $effect(() => {
    if (!owner || !view.instanceId) return;
    void pack.revision;
    call<boolean>('packs.hasChanges', { id: view.instanceId }).then((value) => (changed = value)).catch(() => {});
  });

  async function run(work: () => Promise<SharedPackView[]>, done?: () => void) {
    busy = true;
    try {
      app.packs = await work();
      done?.();
    } catch (e) {
      app.error(e);
    } finally {
      busy = false;
    }
  }

  function publish() {
    run(() => call('packs.publish', { instanceId: view.instanceId, note: note.trim() || null }), () => {
      publishing = false;
      note = '';
      changed = false;
      app.toast(t('packs.published', { name: pack.name }), 'success');
    });
  }

  function end() {
    app.dialog = {
      kind: 'confirm',
      data: {
        title: t(owner ? 'packs.unshareTitle' : 'packs.leaveTitle', { name: pack.name }),
        text: t(owner ? 'packs.unshareText' : 'packs.leaveText'),
        confirm: t(owner ? 'packs.unshare' : 'packs.leave'),
        danger: true,
        onconfirm: () => run(() => owner ? call('packs.unshare', { id: pack.id }) : call('packs.removeMember', { id: pack.id, uuid: app.social.me?.uuid ?? '' }))
      }
    };
  }
</script>

<div class="card">
  <div class="head">
    <ImageBox url={instance?.hasIcon ? instance.iconUrl : null} name={pack.name} width={40} radius={8} />
    <span class="text">
      <span class="name truncate">{pack.name}</span>
      <span class="meta">
        {owner ? t('packs.version', { revision: pack.revision }) : t('packs.from', { name: pack.owner.name, revision: pack.revision })} · {ago(pack.updated)}
      </span>
    </span>
    {#if owner}
      {#if changed}<span class="chip accent">{t('packs.changed')}</span>{/if}
    {:else if current}
      <span class="ok"><Icon name="check" size={12} />{t('packs.current')}</span>
    {:else if view.instanceId}
      <button class="btn btn-second sm" disabled={busy} onclick={() => run(() => call('packs.update', { id: pack.id }))}>
        {#if busy}<span class="spinner"></span>{:else}<Icon name="refresh" size={13} />{/if}{t('packs.update')}
      </button>
    {/if}
    {#if view.instanceId}
      <button class="icon-btn flat" aria-label={t('inbox.openInstance')} title={t('inbox.openInstance')} onclick={() => { onclose(); app.navigate({ page: 'instance', id: view.instanceId! }); }}>
        <Icon name="arrowRight" size={14} />
      </button>
    {/if}
  </div>
  {#if pack.note}<p class="note">{pack.note}</p>{/if}
  {#if owner}
    {#if pack.members.length > 0}
      <div class="members">
        {#each pack.members as member (member.uuid)}
          <span class="member" title={member.state === 'invited' ? t('packs.memberInvited') : t('packs.memberRevision', { revision: member.revision })}>
            <Head uuid={member.uuid} size={20} radius={4} dim={member.state === 'invited'} />
            <span class="truncate">{member.name}</span>
            {#if member.state === 'subscribed'}
              <span class="state" class:behind={member.revision < pack.revision}><Icon name={member.revision < pack.revision ? 'clock' : 'check'} size={11} /></span>
            {/if}
            <button class="remove" aria-label={t('packs.removeMember', { name: member.name })} onclick={() => run(() => call('packs.removeMember', { id: pack.id, uuid: member.uuid }))}><Icon name="x" size={10} /></button>
          </span>
        {/each}
      </div>
    {/if}
    {#if publishing}
      <span class="field"><input bind:value={note} maxlength="300" placeholder={t('packs.notePlaceholder')} aria-label={t('packs.notePlaceholder')} data-autofocus /></span>
    {/if}
  {/if}
  <div class="actions">
    {#if owner}
      <button class="btn btn-flat sm" onclick={() => (app.dialog = { kind: 'share', data: { mode: 'instance', instanceId: view.instanceId, permanent: true } })} disabled={!view.instanceId}>
        <Icon name="addUser" size={13} />{t('packs.invite')}
      </button>
      <button class="btn btn-danger sm" disabled={busy} onclick={end}>{t('packs.unshare')}</button>
      <div class="grow"></div>
      {#if publishing}
        <button class="btn btn-flat sm" onclick={() => (publishing = false)}>{t('common.cancel')}</button>
        <button class="btn btn-grad sm" disabled={busy} onclick={publish}>{#if busy}<span class="spinner"></span>{/if}{t('packs.publish')}</button>
      {:else}
        <button class="btn btn-second sm" disabled={!view.instanceId} onclick={() => (publishing = true)}><Icon name="upload" size={13} />{t('packs.publishNew')}</button>
      {/if}
    {:else}
      <button class="btn btn-danger sm" disabled={busy} onclick={end}>{t('packs.leave')}</button>
    {/if}
  </div>
</div>

<style>
  .card {
    padding: 12px;
    border-radius: 10px;
    background: var(--panel-2);
    box-shadow: inset 0 0 0 1px var(--line);
    display: flex;
    flex-direction: column;
    gap: 10px;
  }
  .head {
    display: flex;
    align-items: center;
    gap: 10px;
  }
  .text {
    flex-grow: 1;
    min-width: 0;
    display: flex;
    flex-direction: column;
    gap: 2px;
  }
  .name {
    font-size: 13.5px;
    font-weight: 600;
    color: var(--text-strong);
  }
  .meta {
    font-size: 12px;
    color: var(--muted-2);
  }
  .ok {
    display: flex;
    align-items: center;
    gap: 6px;
    font-size: 12px;
    font-weight: 600;
    color: var(--green);
  }
  .note {
    font-size: 12.5px;
    line-height: 1.45;
    color: var(--text-2);
  }
  .members {
    display: flex;
    flex-wrap: wrap;
    gap: 6px;
  }
  .member {
    max-width: 190px;
    height: 28px;
    padding: 0 6px 0 4px;
    border-radius: 6px;
    background: var(--panel-4);
    font-size: 12px;
    display: flex;
    align-items: center;
    gap: 6px;
  }
  .state {
    display: flex;
    color: var(--green);
  }
  .state.behind {
    color: var(--yellow);
  }
  .remove {
    padding: 2px;
    border: 0;
    border-radius: 4px;
    background: transparent;
    color: var(--muted-2);
    display: flex;
    cursor: pointer;
  }
  .remove:hover {
    background: var(--red-soft);
    color: var(--red);
  }
  .actions {
    display: flex;
    align-items: center;
    gap: 8px;
  }
</style>
