<script lang="ts">
  import { onMount } from 'svelte';
  import Dialog from '../lib/components/Dialog.svelte';
  import Icon from '../lib/components/Icon.svelte';
  import Head from '../lib/components/Head.svelte';
  import ImageBox from '../lib/components/ImageBox.svelte';
  import Toggle from '../lib/components/Toggle.svelte';
  import Select from '../lib/components/Select.svelte';
  import NotificationTypeTable from '../lib/components/NotificationTypeTable.svelte';
  import RecipePreview from '../lib/components/RecipePreview.svelte';
  import { app } from '../lib/stores/app.svelte';
  import { call } from '../lib/bridge/bridge';
  import { t, tr } from '../lib/i18n';
  import { ago, versionLabel } from '../lib/util/format';
  import type { InboxItem, NotificationItem } from '../lib/types';

  let { onclose }: { onclose: () => void } = $props();

  let busy = $state<Record<string, boolean>>({});
  let done = $state<Record<string, string | null>>({});
  let target = $state<Record<string, string>>({});
  // Zahnrad oben rechts: welche Benachrichtigungen in der Glocke und als Windows-Benachrichtigung erscheinen
  let showSettings = $state(false);

  onMount(() => {
    app.refreshNotifications();
    // Beim Öffnen gilt alles als gelesen
    const timer = setTimeout(() => call('notifications.read').catch(() => {}), 1200);
    return () => clearTimeout(timer);
  });

  const icons: Record<string, string> = {
    friendRequest: 'addUser',
    friendAccepted: 'heart',
    friendOnline: 'user',
    friendOnServer: 'servers',
    friendOpenWorld: 'world',
    invite: 'send',
    inbox: 'send',
    chatMessage: 'chat',
    partyInvite: 'party',
    partyMove: 'party',
    packInvite: 'instances',
    packUpdate: 'refresh',
    modUpdates: 'download',
    modpackUpdates: 'download',
    capeReview: 'cape',
    launcherUpdate: 'sparkle',
    jobFinished: 'check',
    authExpired: 'lock',
    lowDiskSpace: 'warning',
    serverCrashed: 'warning',
    serverPlayerJoined: 'servers',
    performanceDrop: 'stats'
  };

  function uuidOf(n: NotificationItem): string | null {
    const u = n.data?.['uuid'];
    return typeof u === 'string' ? u : null;
  }

  // Erst die Vorschau zeigen, der zweite Klick nimmt an
  let previewing = $state<Record<string, boolean>>({});
  let previewReady = $state<Record<string, boolean>>({});

  async function accept(item: InboxItem) {
    if (!previewing[item.id]) {
      previewing[item.id] = true;
      return;
    }
    if ((item.kind === 'mod' || item.kind === 'server') && !target[item.id]) {
      app.toast(t('inbox.chooseInstance'), 'error');
      return;
    }
    busy[item.id] = true;
    try {
      const result = await call<string | null>('inbox.accept', { id: item.id, instanceId: target[item.id] ?? null });
      done[item.id] = result;
      await app.refreshSocial();
    } catch (e) {
      app.error(e);
    } finally {
      busy[item.id] = false;
    }
  }

  async function discard(item: InboxItem) {
    try {
      await call('inbox.discard', { id: item.id });
      await app.refreshSocial();
    } catch (e) {
      app.error(e);
    }
  }

  async function partyAction(type: string, n: NotificationItem) {
    try {
      await call(type, { id: n.data?.['party'] });
      await call('notifications.remove', { id: n.id });
      if (type === 'party.join') app.dialog = { kind: 'party' };
    } catch (e) {
      app.error(e);
    }
  }

  async function friendAction(type: string, n: NotificationItem) {
    const uuid = uuidOf(n);
    if (!uuid) return;
    try {
      await call(type, { uuid });
      await app.refreshSocial();
      await call('notifications.remove', { id: n.id });
    } catch (e) {
      app.error(e);
    }
  }
</script>

<Dialog title={t('notifications.title')} width={680} {onclose} padded={false}>
  {#snippet header()}
    <div class="top">
      <h2 id="dlg-notif">{showSettings ? t('notifications.settingsTitle') : t('notifications.title')}</h2>
      {#if !showSettings && app.unread > 0}<span class="chip accent">{t('notifications.unread', { count: app.unread })}</span>{/if}
      <div class="grow"></div>
      <button
        class="icon-btn flat"
        class:active={showSettings}
        aria-label={showSettings ? t('notifications.backToList') : t('notifications.settingsTitle')}
        title={showSettings ? t('notifications.backToList') : t('notifications.settingsTitle')}
        aria-pressed={showSettings}
        onclick={() => (showSettings = !showSettings)}>
        <Icon name={showSettings ? 'bell' : 'settings'} size={14} />
      </button>
      <button class="icon-btn flat" aria-label={t('common.close')} onclick={onclose}><Icon name="x" size={14} /></button>
    </div>
  {/snippet}
  {#if showSettings && app.settings}
  <div class="list settings">
    <div class="setting">
      <div class="text"><span class="name">{t('settings.toasts')}</span><span class="desc">{t('settings.toastsHint')}</span></div>
      <Toggle checked={app.settings.notifications.windowsToasts} label={t('settings.toasts')} onchange={(v) => app.saveSettings((x) => (x.notifications.windowsToasts = v))} />
    </div>
    <div class="setting">
      <div class="text"><span class="name">{t('settings.quietWhilePlaying')}</span><span class="desc">{t('settings.quietWhilePlayingHint')}</span></div>
      <Toggle checked={app.settings.notifications.quietWhilePlaying} label={t('settings.quietWhilePlaying')} onchange={(v) => app.saveSettings((x) => (x.notifications.quietWhilePlaying = v))} />
    </div>
    <NotificationTypeTable />
  </div>
  {:else}
  <div class="list">
    {#each app.social.inbox as item (item.id)}
      <div class="item">
        <Head uuid={item.sender.uuid} size={36} radius={8} />
        <div class="main">
          <span class="title truncate">{t('notifications.inbox', { name: item.sender.name })}</span>
          <div class="share">
            <div class="share-head">
              {#if item.kind === 'instance'}
                <ImageBox name={item.title} width={32} radius={6} />
              {:else}
                <span class="kind-icon"><Icon name={item.kind === 'mod' ? 'puzzle' : item.kind === 'server' ? 'servers' : item.kind === 'screenshot' ? 'camera' : 'send'} /></span>
              {/if}
              <span class="share-text">
                <span class="share-name truncate">{item.title}</span>
                <span class="share-meta">{t('inbox.expires', { when: new Date(item.expires).toLocaleString('de-DE', { dateStyle: 'short', timeStyle: 'short' }) })}</span>
              </span>
              <span class="badge-kind">{t(`inbox.kinds.${item.kind}`)}</span>
            </div>
            {#if done[item.id] !== undefined}
              <div class="row">
                {#if item.kind === 'instance' && done[item.id]}
                  <button class="btn btn-second sm" onclick={() => { onclose(); app.navigate({ page: 'instance', id: done[item.id]! }); }}>
                    <Icon name="check" size={13} />{t('inbox.openInstance')}
                  </button>
                  {@const received = app.instances.find((i) => i.id === done[item.id])}
                  {#if received && received.modLock !== 'off'}
                    <span class="note"><Icon name="lock" size={11} />{t('inbox.withModLock', { level: t(`modLock.levels.${received.modLock}.name`) })}</span>
                  {/if}
                {:else if item.kind === 'screenshot'}
                  <button class="btn btn-second sm" onclick={() => { onclose(); app.navigate({ page: 'screenshots', id: 'friends' }); }}>
                    <Icon name="camera" size={13} />{t('inbox.openScreenshots')}
                  </button>
                {:else}
                  <span class="ok"><Icon name="check" size={13} />{t('inbox.accepted')}</span>
                {/if}
              </div>
            {:else}
              {#if previewing[item.id]}
                <RecipePreview source="inbox" id={item.id} onloaded={(p) => (previewReady[item.id] = p !== null)} />
              {/if}
              {#if item.kind === 'mod' || item.kind === 'server'}
                <Select
                  value={target[item.id] ?? null}
                  label={t('inbox.chooseInstance')}
                  placeholder={t('inbox.chooseInstance')}
                  options={app.instances.map((inst) => ({ value: inst.id, label: inst.name, hint: versionLabel(inst.minecraftVersion, inst.loader) }))}
                  onchange={(v) => (target[item.id] = v)} />
              {/if}
              <div class="row">
                {#if item.kind === 'invite'}
                  <button class="btn btn-second sm" onclick={() => { onclose(); app.joinAddress(item.title); discard(item); }}>
                    <Icon name="play" size={13} />{t('common.join')}
                  </button>
                {:else}
                  <button class="btn btn-second sm" disabled={busy[item.id] || (previewing[item.id] && !previewReady[item.id])} onclick={() => accept(item)}>
                    {#if busy[item.id]}<span class="spinner"></span>{:else}<Icon name={previewing[item.id] ? 'check' : 'eye'} size={13} stroke={1.8} />{/if}
                    {previewing[item.id] ? t(item.kind === 'instance' ? 'inbox.installConfirm' : item.kind === 'screenshot' ? 'inbox.saveScreenshot' : 'inbox.acceptConfirm') : t('inbox.preview')}
                  </button>
                {/if}
                <button class="btn btn-flat sm" onclick={() => discard(item)}>{t('inbox.decline')}</button>
                {#if item.kind !== 'screenshot'}<span class="grow note">{t('inbox.officialFiles')}</span>{/if}
              </div>
            {/if}
          </div>
          <span class="time">{ago(item.created)}</span>
        </div>
      </div>
    {/each}

    {#each app.notifications.filter((n) => n.type !== 'inbox') as n (n.id)}
      <div class="item" class:unread={!n.read}>
        {#if uuidOf(n)}
          <Head uuid={uuidOf(n)} size={36} radius={8} />
        {:else}
          <span class="n-icon"><Icon name={icons[n.type] ?? 'bell'} size={17} /></span>
        {/if}
        <div class="main">
          <button class="title-btn" onclick={() => app.openNotification(n)}>{tr(n.text)}</button>
          {#if n.type === 'partyInvite'}
            <div class="row">
              <button class="btn btn-second sm" onclick={() => partyAction('party.join', n)}>{t('common.join')}</button>
              <button class="btn btn-flat sm" onclick={() => partyAction('party.decline', n)}>{t('friends.declineShort')}</button>
            </div>
          {:else if n.type === 'partyMove' && typeof n.data?.['address'] === 'string'}
            <div class="row">
              <button class="btn btn-second sm" onclick={() => { onclose(); app.joinAddress(n.data!['address'] as string); }}><Icon name="play" size={13} />{t('common.join')}</button>
            </div>
          {:else if n.type === 'packInvite'}
            <div class="row">
              <button class="btn btn-second sm" onclick={() => (app.dialog = { kind: 'packs' })}>{t('packs.view')}</button>
            </div>
          {/if}
          {#if n.type === 'friendRequest'}
            <div class="row">
              <button class="btn btn-second sm" onclick={() => friendAction('social.accept', n)}>{t('friends.acceptShort')}</button>
              <button class="btn btn-flat sm" onclick={() => friendAction('social.decline', n)}>{t('friends.declineShort')}</button>
            </div>
          {/if}
          <span class="time">{ago(n.created)}</span>
        </div>
        {#if !n.read}<span class="dot" aria-label={t('notifications.unreadDot')}></span>{/if}
      </div>
    {/each}

    {#if app.social.inbox.length === 0 && app.notifications.filter((n) => n.type !== 'inbox').length === 0}
      <p class="empty">{t('notifications.empty')}</p>
    {/if}
  </div>
  {/if}
</Dialog>

<style>
  .top {
    padding: 20px 20px 14px;
    display: flex;
    align-items: center;
    gap: 10px;
  }
  h2 {
    font-family: var(--display);
    font-size: 22px;
    font-weight: 700;
    line-height: 1.1;
    letter-spacing: 0.06em;
    text-transform: uppercase;
    color: var(--text-strong);
  }
  .list {
    max-height: 560px;
    overflow-y: auto;
    padding: 0 12px 14px 20px;
    display: flex;
    flex-direction: column;
    gap: 4px;
  }
  .list.settings {
    gap: 0;
    padding-right: 20px;
  }
  .setting {
    padding: 10px 4px;
    display: flex;
    align-items: center;
    gap: 16px;
    border-bottom: 1px solid var(--line-2);
  }
  .setting .text {
    flex-grow: 1;
    display: flex;
    flex-direction: column;
    gap: 2px;
  }
  .setting .name {
    font-size: 13.5px;
    font-weight: 600;
    color: var(--text-strong);
  }
  .setting .desc {
    font-size: 12px;
    color: var(--muted-2);
  }
  .icon-btn.active {
    color: var(--accent-text);
  }
  .item {
    padding: 12px;
    border-radius: 12px;
    display: flex;
    align-items: flex-start;
    gap: 12px;
  }
  .item.unread {
    background: rgba(255, 255, 255, 0.025);
  }
  .n-icon {
    width: 36px;
    height: 36px;
    border-radius: 8px;
    background: var(--accent-soft-strong);
    color: var(--accent-text);
    display: flex;
    align-items: center;
    justify-content: center;
    flex-shrink: 0;
  }
  .main {
    flex-grow: 1;
    min-width: 0;
    display: flex;
    flex-direction: column;
    gap: 6px;
  }
  .title,
  .title-btn {
    font-size: 13.5px;
    font-weight: 600;
    color: var(--text-strong);
  }
  .title-btn {
    padding: 0;
    border: 0;
    background: transparent;
    text-align: left;
    cursor: pointer;
    line-height: 1.4;
  }
  .title-btn:hover {
    color: var(--accent-text);
  }
  .share {
    padding: 10px;
    border-radius: 10px;
    background: var(--panel);
    box-shadow: inset 0 0 0 1px var(--panel-4);
    display: flex;
    flex-direction: column;
    gap: 10px;
  }
  .share-head {
    display: flex;
    align-items: center;
    gap: 10px;
  }
  .kind-icon {
    width: 32px;
    height: 32px;
    border-radius: 6px;
    background: var(--panel-3);
    color: var(--muted);
    display: flex;
    align-items: center;
    justify-content: center;
  }
  .share-text {
    flex-grow: 1;
    min-width: 0;
    display: flex;
    flex-direction: column;
    gap: 2px;
  }
  .share-name {
    font-size: 13px;
    font-weight: 600;
    color: var(--text-strong);
  }
  .share-meta {
    font-size: 11.5px;
    color: var(--muted-2);
  }
  .badge-kind {
    height: 20px;
    padding: 0 7px;
    border-radius: 6px;
    background: var(--panel-3);
    color: var(--text-2);
    font-size: 10.5px;
    font-weight: 600;
    line-height: 20px;
  }
  .row {
    display: flex;
    align-items: center;
    gap: 8px;
  }
  .note {
    text-align: right;
    font-size: 11px;
    color: var(--faint);
    white-space: nowrap;
  }
  .ok {
    display: flex;
    align-items: center;
    gap: 6px;
    font-size: 12.5px;
    font-weight: 600;
    color: var(--green);
  }
  .time {
    font-size: 11.5px;
    color: var(--faint);
  }
  .dot {
    width: 8px;
    height: 8px;
    margin-top: 5px;
    border-radius: 4px;
    background: var(--accent);
    flex-shrink: 0;
  }
  .empty {
    padding: 40px 0;
    text-align: center;
    color: var(--muted-2);
    font-size: 13px;
  }
</style>
