<script lang="ts">
  import { tick, untrack } from 'svelte';
  import { app } from '../stores/app.svelte';
  import { call, on } from '../bridge/bridge';
  import { t } from '../i18n';
  import Icon from './Icon.svelte';
  import Head from './Head.svelte';
  import { statusText, presenceColors } from '../util/social';
  import { fadeSlide, DUR } from '../util/motion';
  import type { ChatMessage } from '../types';

  const MAX = 500;
  // app.chat: '' = Übersicht, 'party' = Gruppe, sonst die UUID eines Freundes
  const current = $derived(app.chat ?? '');
  const isParty = $derived(current === 'party');
  const friend = $derived(app.social.friends.find((f) => f.uuid === current && f.relation === 'friends'));
  const title = $derived(isParty ? t('party.title') : (friend?.name ?? t('chat.title')));

  let messages = $state<ChatMessage[]>([]);
  let more = $state(false);
  let loading = $state(false);
  let text = $state('');
  let sending = $state(false);
  let list: HTMLElement | undefined = $state();

  const friends = $derived(
    app.social.friends
      .filter((f) => f.relation === 'friends')
      .sort((a, b) => unreadOf(b.uuid) - unreadOf(a.uuid) || Number(b.state !== 'offline') - Number(a.state !== 'offline') || a.name.localeCompare(b.name))
  );

  function unreadOf(uuid: string) {
    return app.unreadChats.friends[uuid] ?? 0;
  }

  // Wechselt der Verlauf, lädt er neu; eine verspätete Antwort des alten zählt nicht mehr
  $effect(() => {
    const chat = current;
    messages = [];
    more = false;
    if (!chat) return;
    untrack(() => load(chat));
  });

  async function load(chat: string, before: number | null = null) {
    loading = true;
    const height = list?.scrollHeight ?? 0;
    try {
      const page = await call<{ messages: ChatMessage[]; more: boolean }>('chat.load', { friend: chat === 'party' ? null : chat, before });
      if (chat !== current) return;
      messages = before ? [...page.messages, ...messages] : page.messages;
      more = page.more;
      await tick();
      if (list) list.scrollTop = before ? list.scrollHeight - height : list.scrollHeight;
      if (!before) markRead(chat);
    } catch (e) {
      app.error(e);
    } finally {
      loading = false;
    }
  }

  function markRead(chat: string) {
    call('chat.read', { friend: chat === 'party' ? null : chat }).catch(() => {});
  }

  $effect(() =>
    on<{ friend: string | null; party: string | null; message: ChatMessage }>('chat.message', async (event) => {
      const chat = event.friend ?? 'party';
      if (chat !== current || messages.some((m) => m.id === event.message.id)) return;
      const atEnd = !list || list.scrollHeight - list.scrollTop - list.clientHeight < 80;
      messages = [...messages, event.message];
      if (document.hasFocus()) markRead(chat);
      await tick();
      if (atEnd && list) list.scrollTop = list.scrollHeight;
    })
  );

  // Kommt der Launcher wieder nach vorn, gilt der offene Verlauf als gelesen
  function onfocus() {
    if (current) markRead(current);
  }

  async function send() {
    const value = text.trim();
    if (!value || sending || !current) return;
    sending = true;
    const chat = current;
    try {
      const message = await call<ChatMessage>('chat.send', { friend: chat === 'party' ? null : chat, text: value });
      text = '';
      if (chat === current && !messages.some((m) => m.id === message.id)) messages = [...messages, message];
      await tick();
      if (list) list.scrollTop = list.scrollHeight;
    } catch (e) {
      app.error(e);
    } finally {
      sending = false;
    }
  }

  function onkeydown(e: KeyboardEvent) {
    if (e.key === 'Enter' && !e.shiftKey) {
      e.preventDefault();
      send();
    }
  }

  function close() {
    app.chat = null;
  }

  function time(ms: number) {
    const date = new Date(ms);
    const today = date.toDateString() === new Date().toDateString();
    return date.toLocaleString('de-DE', today ? { hour: '2-digit', minute: '2-digit' } : { day: '2-digit', month: '2-digit', hour: '2-digit', minute: '2-digit' });
  }

  /** Aufeinanderfolgende Nachrichten derselben Person stehen zusammen. */
  function startsGroup(index: number) {
    const before = messages[index - 1];
    const message = messages[index];
    return !before || before.sender !== message.sender || message.created - before.created > 5 * 60_000;
  }
</script>

<svelte:window {onfocus} onkeydown={(e) => e.key === 'Escape' && !app.dialog && close()} />

<aside class="drawer" aria-label={t('chat.title')} in:fadeSlide={{ y: 0, x: 24, duration: DUR.med }} out:fadeSlide={{ y: 0, x: 24, duration: DUR.fast }}>
  <header>
    {#if current}
      <button class="icon-btn flat" aria-label={t('chat.back')} title={t('chat.back')} onclick={() => (app.chat = '')}><Icon name="chevronLeft" size={14} /></button>
      {#if friend}<Head uuid={friend.uuid} size={30} radius={6} />{:else}<span class="party-icon"><Icon name="party" size={15} /></span>{/if}
    {/if}
    <div class="titles">
      <h2 class="truncate">{title}</h2>
      {#if friend}
        <span class="status"><span class="dot" style="background: {presenceColors[friend.state]}"></span>{statusText(friend)}</span>
      {:else if isParty && app.party}
        <span class="status truncate">{app.party.members.map((m) => m.name).join(', ')}</span>
      {/if}
    </div>
    <button class="icon-btn flat" aria-label={t('common.close')} onclick={close}><Icon name="x" size={14} /></button>
  </header>

  {#if !current}
    <div class="overview">
      {#if app.party}
        <button class="conversation" onclick={() => (app.chat = 'party')}>
          <span class="party-icon big"><Icon name="party" size={18} /></span>
          <span class="text"><span class="name">{t('party.title')}</span><span class="status">{t('party.members', { count: app.party.members.length })}</span></span>
          {#if app.unreadChats.party > 0}<span class="count">{app.unreadChats.party}</span>{/if}
        </button>
      {/if}
      {#each friends as f (f.uuid)}
        <button class="conversation" onclick={() => (app.chat = f.uuid)}>
          <Head uuid={f.uuid} size={36} radius={6} />
          <span class="text">
            <span class="name truncate">{f.name}</span>
            <span class="status"><span class="dot" style="background: {presenceColors[f.state]}"></span>{statusText(f)}</span>
          </span>
          {#if unreadOf(f.uuid) > 0}<span class="count">{unreadOf(f.uuid)}</span>{/if}
        </button>
      {:else}
        <p class="empty">{app.social.available ? t('friends.empty') : t('friends.unavailable')}</p>
      {/each}
    </div>
  {:else}
    <div class="messages" bind:this={list} role="log" aria-live="polite">
      {#if more}
        <button class="btn btn-flat sm older" disabled={loading} onclick={() => load(current, messages[0]?.id)}>{t('chat.older')}</button>
      {/if}
      {#if loading && messages.length === 0}
        <span class="spinner dark center"></span>
      {:else if messages.length === 0}
        <p class="empty">{t('chat.empty')}</p>
      {/if}
      {#each messages as message, index (message.id)}
        {@const own = message.sender === app.social.me?.uuid}
        {#if startsGroup(index)}
          <div class="group" class:own>
            {#if !own && isParty}<Head uuid={message.sender} size={18} radius={4} /><span class="who">{message.name}</span>{/if}
            <span class="when">{time(message.created)}</span>
          </div>
        {/if}
        {#if message.security === 'unreadable'}
          <div class="bubble muted" class:own title={t('chat.unreadableHint')}><Icon name="lock" size={11} />{t('chat.unreadable')}</div>
        {:else}
          <div class="bubble" class:own class:warn={message.security === 'unverified'}>{message.text}</div>
          {#if message.security === 'unverified'}
            <span class="flag" class:own><Icon name="warning" size={11} />{t('chat.unverified')}</span>
          {:else if message.security === 'plain'}
            <span class="flag" class:own title={t('chat.plainHint')}>{t('chat.plain')}</span>
          {/if}
        {/if}
      {/each}
    </div>
    <form class="compose" onsubmit={(e) => { e.preventDefault(); send(); }}>
      <span class="field input">
        <textarea bind:value={text} rows="1" maxlength={MAX} placeholder={t('chat.placeholder')} aria-label={t('chat.placeholder')} {onkeydown}></textarea>
      </span>
      <button class="icon-btn send" aria-label={t('common.send')} title={t('common.send')} disabled={!text.trim() || sending}>
        {#if sending}<span class="spinner small"></span>{:else}<Icon name="send" size={15} />{/if}
      </button>
    </form>
    <p class="keep">
      {#if text.length > MAX - 100}{t('chat.left', { count: MAX - text.length })}{:else}<Icon name="lock" size={10} />{t('chat.retention')}{/if}
    </p>
  {/if}
</aside>

<style>
  .drawer {
    position: absolute;
    z-index: 30;
    top: 8px;
    right: 12px;
    bottom: 12px;
    width: 372px;
    border-radius: var(--radius-xl);
    background: var(--glass-strong);
    backdrop-filter: blur(18px);
    box-shadow: 0 24px 70px rgba(0, 0, 0, 0.55), inset 0 0 0 1px var(--line-2);
    display: flex;
    flex-direction: column;
    overflow: hidden;
  }
  header {
    padding: 12px 12px 12px 14px;
    display: flex;
    align-items: center;
    gap: 10px;
    border-bottom: 1px solid var(--line);
  }
  .titles {
    flex-grow: 1;
    min-width: 0;
    display: flex;
    flex-direction: column;
    gap: 2px;
  }
  h2 {
    font-family: var(--display);
    font-size: 18px;
    font-weight: 700;
    line-height: 1.1;
    letter-spacing: 0.05em;
    text-transform: uppercase;
    color: var(--text-strong);
  }
  .status {
    display: flex;
    align-items: center;
    gap: 6px;
    font-size: 11.5px;
    color: var(--muted);
  }
  .dot {
    width: 7px;
    height: 7px;
    border-radius: 4px;
    flex-shrink: 0;
  }
  .party-icon {
    width: 30px;
    height: 30px;
    border-radius: 6px;
    background: var(--accent-soft-strong);
    color: var(--accent-text);
    display: flex;
    align-items: center;
    justify-content: center;
    flex-shrink: 0;
  }
  .party-icon.big {
    width: 36px;
    height: 36px;
  }
  .overview {
    flex-grow: 1;
    overflow-y: auto;
    padding: 8px;
    display: flex;
    flex-direction: column;
    gap: 2px;
  }
  .conversation {
    padding: 8px 10px;
    border: 0;
    border-radius: 8px;
    background: transparent;
    color: var(--text);
    display: flex;
    align-items: center;
    gap: 11px;
    cursor: pointer;
    text-align: left;
  }
  .conversation:hover {
    background: var(--hover);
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
    color: var(--text-strong);
  }
  .count {
    min-width: 20px;
    height: 20px;
    padding: 0 6px;
    border-radius: 10px;
    background: var(--badge);
    color: #fff;
    font-size: 11px;
    font-weight: 700;
    line-height: 20px;
    text-align: center;
  }
  .messages {
    flex-grow: 1;
    min-height: 0;
    overflow-y: auto;
    padding: 14px;
    display: flex;
    flex-direction: column;
    gap: 4px;
  }
  .older {
    align-self: center;
  }
  .center {
    margin: auto;
  }
  .group {
    margin-top: 8px;
    display: flex;
    align-items: center;
    gap: 7px;
    font-size: 11px;
    color: var(--faint);
  }
  .group.own {
    justify-content: flex-end;
  }
  .who {
    font-weight: 600;
    color: var(--text-2);
  }
  .bubble {
    align-self: flex-start;
    max-width: 82%;
    padding: 8px 11px;
    border-radius: 4px 10px 10px 10px;
    background: var(--panel-4);
    color: var(--text);
    font-size: 13.5px;
    line-height: 1.4;
    white-space: pre-wrap;
    overflow-wrap: anywhere;
    user-select: text;
  }
  .bubble.own {
    align-self: flex-end;
    border-radius: 10px 4px 10px 10px;
    background: color-mix(in srgb, var(--accent-from) 34%, var(--panel-3));
    color: #fff;
  }
  .bubble.muted {
    display: flex;
    align-items: center;
    gap: 6px;
    font-style: italic;
    color: var(--muted);
    background: var(--panel-3);
  }
  .bubble.warn {
    box-shadow: inset 0 0 0 1px var(--yellow);
  }
  .flag {
    align-self: flex-start;
    display: flex;
    align-items: center;
    gap: 4px;
    margin-top: -2px;
    font-size: 10.5px;
    color: var(--faint);
  }
  .flag.own {
    align-self: flex-end;
  }
  .compose {
    padding: 10px 12px 4px;
    display: flex;
    align-items: flex-end;
    gap: 8px;
  }
  .input {
    flex-grow: 1;
    height: auto;
    min-height: 40px;
  }
  textarea {
    field-sizing: content;
    max-height: 110px;
  }
  .send {
    width: 40px;
    height: 40px;
    background: var(--accent);
    color: #fff;
  }
  .send:not(:disabled):hover {
    background: var(--accent);
    filter: brightness(1.1);
  }
  .spinner.small {
    width: 14px;
    height: 14px;
    border-width: 2px;
  }
  .keep {
    padding: 0 14px 10px;
    display: flex;
    align-items: center;
    gap: 5px;
    font-size: 11px;
    color: var(--faint);
  }
  .empty {
    margin: auto;
    padding: 24px;
    text-align: center;
    font-size: 13px;
    line-height: 1.5;
    color: var(--muted-2);
  }
</style>
