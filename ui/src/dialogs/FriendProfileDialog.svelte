<script lang="ts">
  import Icon from '../lib/components/Icon.svelte';
  import { shownAddress } from '../lib/util/inviteAddress';
  import Head from '../lib/components/Head.svelte';
  import SkinViewer from '../lib/components/SkinViewer.svelte';
  import Dialog from '../lib/components/Dialog.svelte';
  import { app } from '../lib/stores/app.svelte';
  import { call } from '../lib/bridge/bridge';
  import { t } from '../lib/i18n';
  import { statusText, presenceColors, ago } from '../lib/util/social';
  import type { FriendProfile } from '../lib/types';
  import { dateOnly } from '../lib/util/format';

  let { uuid, onclose }: { uuid: string; onclose: () => void } = $props();
  const friend = $derived(app.social.friends.find((f) => f.uuid === uuid));
  let confirmRemove = $state(false);
  let profile = $state<FriendProfile | null>(null);

  $effect(() => {
    call<FriendProfile>('social.profile', { uuid }).then((value) => (profile = value)).catch(() => {});
  });

  function openChat() {
    onclose();
    app.chat = uuid;
  }

  function playtime(seconds: number): string {
    const minutes = Math.round(seconds / 60);
    return minutes < 60 ? t('common.minutes', { count: minutes }) : t('common.hours', { count: Math.round(minutes / 60) });
  }

  async function remove() {
    try {
      await call('social.remove', { uuid });
      await app.refreshSocial();
      onclose();
    } catch (e) {
      app.error(e);
    }
  }

  async function block() {
    const name = friend?.name ?? '';
    try {
      await call('social.block', { uuid, block: true });
      await app.refreshSocial();
      onclose();
      app.toast(t('friends.blockedToast', { name }), 'info', {
        label: t('friends.showBlocked'),
        run: () => app.navigate({ page: 'settings', tab: 'privacy' })
      });
    } catch (e) {
      app.error(e);
    }
  }

  function invite() {
    app.dialog = { kind: 'share', data: { mode: 'invite', preselect: [uuid] } };
  }
</script>

{#if friend}
  <Dialog title={friend.name} width={794} padded={false} {onclose}>
    {#snippet header()}<span></span>{/snippet}
    <div class="profile">
      <div class="model">
        <span class="glow"></span>
        <SkinViewer skin={`/axo/head/${uuid.replaceAll('-', '')}`} width={256} height={410} label={t('friends.skinOf', { name: friend.name })} />
      </div>
      <div class="info">
        <div class="top">
          <Head {uuid} size={48} radius={9} />
          <div class="titles">
            <h2>{friend.name}</h2>
            <span class="status"><span class="dot" style="background: {presenceColors[friend.state]}"></span>{statusText(friend)}</span>
          </div>
          <button class="icon-btn flat" aria-label={t('common.close')} onclick={onclose}><Icon name="x" size={14} /></button>
        </div>

        {#if friend.join}
          <div class="where">
            <span class="section-label">{t('friends.playingOn')}</span>
            <span class="addr"><Icon name="servers" size={14} />{shownAddress(friend.join)}</span>
          </div>
        {/if}

        {#if profile}
          <div class="facts">
            <div class="fact"><span class="label">{t('friends.since')}</span><span class="value">{dateOnly(profile.since)}</span></div>
            <div class="fact"><span class="label">{t('friends.together')}</span><span class="value">{profile.together >= 60 ? playtime(profile.together) : t('friends.notYet')}</span></div>
            {#if profile.last}<div class="fact"><span class="label">{t('friends.lastTogether')}</span><span class="value">{ago(profile.last)}</span></div>{/if}
          </div>
          {#if profile.servers.length > 0}
            <div class="where">
              <span class="section-label">{t('friends.commonServers')}</span>
              <div class="servers">
                {#each profile.servers as server (server.address)}
                  <span class="addr"><Icon name="servers" size={13} />{shownAddress(server.address)}<span class="dim">{playtime(server.seconds)}</span></span>
                {/each}
              </div>
            </div>
          {/if}
        {/if}

        <p class="privacy">{t('friends.privacyNote')}</p>

        <div class="grow"></div>
        {#if confirmRemove}
          <div class="confirm">
            <span>{t('friends.removeConfirm', { name: friend.name })}</span>
            <button class="btn btn-secondary sm" onclick={() => (confirmRemove = false)}>{t('common.cancel')}</button>
            <button class="btn btn-danger sm" style="background: var(--red-soft)" onclick={remove}>{t('friends.remove')}</button>
          </div>
        {:else}
          <div class="row">
            {#if friend.join}
              <button class="btn btn-secondary compact" onclick={() => { onclose(); app.joinAddress(friend.join!); }}><Icon name="play" size={13} />{t('friends.joinShort')}</button>
            {/if}
            <button class="btn btn-secondary compact" onclick={openChat}><Icon name="chat" size={14} />{t('chat.write')}</button>
            <button class="btn btn-secondary compact" onclick={invite}><Icon name="send" size={14} stroke={1.6} />{t('friends.invite')}</button>
            <div class="grow"></div>
            <button class="icon-btn" aria-label={t('report.title', { name: friend.name })} title={t('report.short')} onclick={() => (app.dialog = { kind: 'report', data: { uuid, name: friend.name } })}><Icon name="flag" size={14} /></button>
            <button class="icon-btn trash" aria-label={t('friends.block')} title={t('friends.block')} onclick={block}><Icon name="lock" size={14} /></button>
            <button class="icon-btn trash" aria-label={t('friends.remove')} title={t('friends.remove')} onclick={() => (confirmRemove = true)}><Icon name="trash" size={14} /></button>
          </div>
        {/if}
      </div>
    </div>
  </Dialog>
{/if}

<style>
  .profile {
    height: 496px;
    display: flex;
  }
  .model {
    width: 286px;
    flex-shrink: 0;
    position: relative;
    background: radial-gradient(120% 70% at 50% 85%, var(--panel-4) 0%, var(--panel-2) 55%, var(--panel) 100%);
    display: flex;
    align-items: flex-end;
    justify-content: center;
    padding-bottom: 18px;
  }
  .glow {
    position: absolute;
    left: 0;
    right: 0;
    top: 0;
    height: 120px;
    background: linear-gradient(180deg, color-mix(in srgb, var(--accent-from) 18%, transparent), transparent);
  }
  .info {
    flex-grow: 1;
    min-width: 0;
    padding: 22px;
    display: flex;
    flex-direction: column;
    gap: 16px;
  }
  .top {
    display: flex;
    align-items: flex-start;
    gap: 12px;
  }
  .titles {
    flex-grow: 1;
    display: flex;
    flex-direction: column;
    gap: 5px;
  }
  h2 {
    font-family: var(--display);
    font-size: 32px;
    font-weight: 700;
    line-height: 0.95;
    letter-spacing: 0.01em;
    text-transform: uppercase;
    color: var(--text-strong);
  }
  .status {
    display: flex;
    align-items: center;
    gap: 7px;
    font-size: 12.5px;
    color: var(--muted);
  }
  .dot {
    width: 8px;
    height: 8px;
    border-radius: 4px;
  }
  .where {
    display: flex;
    flex-direction: column;
    gap: 8px;
  }
  .addr {
    align-self: flex-start;
    height: 30px;
    padding: 0 10px;
    border-radius: 8px;
    background: var(--panel-3);
    display: flex;
    align-items: center;
    gap: 8px;
    font-size: 12.5px;
    font-weight: 500;
  }
  .compact {
    padding: 0 12px;
  }
  .facts {
    display: flex;
    gap: 22px;
  }
  .fact {
    display: flex;
    flex-direction: column;
    gap: 3px;
  }
  .fact .label {
    font-size: 11.5px;
    color: var(--muted-2);
  }
  .fact .value {
    font-size: 14px;
    font-weight: 600;
    color: var(--text-strong);
  }
  .servers {
    display: flex;
    flex-wrap: wrap;
    gap: 6px;
  }
  .dim {
    color: var(--muted-2);
  }
  .privacy {
    font-size: 12.5px;
    color: var(--muted-2);
    line-height: 1.5;
  }
  .confirm {
    display: flex;
    align-items: center;
    gap: 8px;
    font-size: 13px;
    color: var(--text-2);
  }
  .confirm span {
    flex-grow: 1;
  }
</style>
