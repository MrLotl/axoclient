<script lang="ts">
  import Dialog from '../lib/components/Dialog.svelte';
  import Icon from '../lib/components/Icon.svelte';
  import ImageBox from '../lib/components/ImageBox.svelte';
  import PackCard from '../lib/components/PackCard.svelte';
  import RecipePreview from '../lib/components/RecipePreview.svelte';
  import { app } from '../lib/stores/app.svelte';
  import { call } from '../lib/bridge/bridge';
  import { t } from '../lib/i18n';
  import type { SharedPackView } from '../lib/types';

  let { onclose }: { onclose: () => void } = $props();
  let busy = $state<string | null>(null);

  app.refreshPacks();

  const invited = $derived(app.packs.filter((p) => p.pack.role === 'invited'));
  const subscribed = $derived(app.packs.filter((p) => p.pack.role === 'subscribed'));
  const own = $derived(app.packs.filter((p) => p.pack.role === 'owner'));

  // Erst die Vorschau zeigen, der zweite Klick abonniert
  let previewing = $state<string | null>(null);
  let previewReady = $state(false);

  async function subscribe(view: SharedPackView) {
    if (previewing !== view.pack.id) {
      previewing = view.pack.id;
      previewReady = false;
      return;
    }
    busy = view.pack.id;
    try {
      const instanceId = await call<string>('packs.subscribe', { id: view.pack.id });
      await app.refreshInstances();
      app.toast(t('packs.subscribed', { name: view.pack.name }), 'success', {
        label: t('inbox.openInstance'),
        run: () => app.navigate({ page: 'instance', id: instanceId })
      });
    } catch (e) {
      app.error(e);
    } finally {
      busy = null;
      app.refreshPacks();
    }
  }

  async function decline(view: SharedPackView) {
    try {
      app.packs = await call<SharedPackView[]>('packs.removeMember', { id: view.pack.id, uuid: app.social.me?.uuid ?? '' });
    } catch (e) {
      app.error(e);
    }
  }
</script>

<Dialog title={t('packs.title')} subtitle={t('packs.hint')} icon="instances" width={640} {onclose}>
  <div class="list">
    {#each invited as view (view.pack.id)}
      <div class="invite">
        <ImageBox name={view.pack.name} width={40} radius={8} />
        <span class="text">
          <span class="name truncate">{view.pack.name}</span>
          <span class="meta">{t('packs.invitedBy', { name: view.pack.owner.name })}</span>
        </span>
        <button class="btn btn-flat sm" disabled={busy !== null} onclick={() => decline(view)}>{t('inbox.decline')}</button>
        <button class="btn btn-second sm" disabled={busy !== null || (previewing === view.pack.id && !previewReady)} onclick={() => subscribe(view)}>
          {#if busy === view.pack.id}<span class="spinner"></span>{:else}<Icon name={previewing === view.pack.id ? 'download' : 'eye'} size={13} />{/if}
          {previewing === view.pack.id ? t('packs.subscribe') : t('inbox.preview')}
        </button>
      </div>
      {#if previewing === view.pack.id}
        {#key view.pack.revision}<RecipePreview source="pack" id={view.pack.id} onloaded={(p) => (previewReady = p !== null)} />{/key}
      {/if}
    {/each}

    {#if subscribed.length > 0}
      <span class="section-label">{t('packs.subscribedTitle')}</span>
      {#each subscribed as view (view.pack.id)}<PackCard {view} {onclose} />{/each}
    {/if}
    {#if own.length > 0}
      <span class="section-label">{t('packs.ownTitle')}</span>
      {#each own as view (view.pack.id)}<PackCard {view} {onclose} />{/each}
    {/if}
    {#if app.packs.length === 0}
      <p class="empty">{app.social.available ? t('packs.empty') : t('service.unavailable')}</p>
    {/if}
  </div>
</Dialog>

<style>
  .list {
    max-height: 520px;
    overflow-y: auto;
    display: flex;
    flex-direction: column;
    gap: 10px;
  }
  .invite {
    padding: 10px;
    border-radius: 10px;
    background: var(--panel-2);
    box-shadow: inset 0 0 0 1px var(--accent-ring);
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
  .section-label {
    margin-top: 6px;
  }
  .empty {
    padding: 32px 0;
    text-align: center;
    font-size: 13px;
    line-height: 1.5;
    color: var(--muted-2);
  }
</style>
