<script lang="ts">
  import { onMount } from 'svelte';
  import { app } from '../../lib/stores/app.svelte';
  import { call } from '../../lib/bridge/bridge';
  import { t } from '../../lib/i18n';
  import Icon from '../../lib/components/Icon.svelte';
  import Head from '../../lib/components/Head.svelte';
  import Toggle from '../../lib/components/Toggle.svelte';
  import type { ServerPlayers, ServerPlayerEntry, ServerView } from '../../lib/types';

  let { server }: { server: ServerView } = $props();

  type ListKey = 'whitelist' | 'ops' | 'banned';

  let players = $state<ServerPlayers | null>(null);
  let pending = $state<string | null>(null);
  let names = $state<Record<ListKey, string>>({ whitelist: '', ops: '', banned: '' });

  const namePattern = /^[A-Za-z0-9_]{3,16}$/;
  const lists: { key: ListKey; add: string; remove: string; icon: string }[] = [
    { key: 'whitelist', add: 'whitelistAdd', remove: 'whitelistRemove', icon: 'check' },
    { key: 'ops', add: 'op', remove: 'deop', icon: 'shield' },
    { key: 'banned', add: 'ban', remove: 'pardon', icon: 'lock' }
  ];

  async function load() {
    try {
      players = await call<ServerPlayers>('localServers.players', { id: server.id });
    } catch (e) {
      app.error(e);
    }
  }

  onMount(load);

  async function act(action: string, name: string | null, list?: ListKey) {
    pending = `${action}:${name ?? ''}`;
    try {
      players = await call<ServerPlayers>('localServers.playerAction', { id: server.id, action, name });
      if (list) {
        names[list] = '';
      }
    } catch (e) {
      app.error(e);
    } finally {
      pending = null;
    }
  }

  function uuidOf(name: string): string | null {
    if (!players) {
      return null;
    }
    const all = [...players.whitelist, ...players.ops, ...players.banned];
    return all.find((p) => p.name.toLowerCase() === name.toLowerCase())?.uuid ?? null;
  }

  const isOp = (name: string) => players?.ops.some((p) => p.name.toLowerCase() === name.toLowerCase()) ?? false;

  function submit(list: (typeof lists)[number]) {
    const name = names[list.key].trim();
    if (namePattern.test(name)) {
      act(list.add, name, list.key);
    }
  }
</script>

<div class="scroll">
  {#if !server.running}
    <p class="note"><Icon name="info" size={14} />{t(players?.onlineMode === false ? 'localServers.players.offlineNote' : 'localServers.players.stoppedNote')}</p>
  {/if}

  <div class="grid">
    {#if server.running}
      <section class="panel box">
        <header class="panel-head stacked">
          <div class="title-row">
            <h2 class="panel-title">{t('localServers.players.online')}</h2>
            <span class="count-pill">{server.players.length} / {server.maxPlayers}</span>
          </div>
          <p class="panel-hint">{t('localServers.players.onlineHint')}</p>
        </header>
        {#if server.players.length === 0}
          <p class="empty">{t('localServers.players.nobodyOnline')}</p>
        {:else}
          <ul class="list">
            {#each server.players as name (name)}
              <li class="row">
                <Head uuid={uuidOf(name)} size={26} />
                <span class="name truncate">{name}</span>
                {#if isOp(name)}<span class="chip">{t('localServers.players.opBadge')}</span>{/if}
                <span class="spacer"></span>
                {#if !isOp(name)}
                  <button class="btn btn-quiet sm" disabled={!!pending} onclick={() => act('op', name)}>{t('localServers.players.makeOp')}</button>
                {/if}
                <button class="btn btn-quiet sm" disabled={!!pending} onclick={() => act('kick', name)}>{t('localServers.players.kick')}</button>
                <button class="btn btn-danger sm" disabled={!!pending} onclick={() => act('ban', name)}>{t('localServers.players.ban')}</button>
              </li>
            {/each}
          </ul>
        {/if}
      </section>
    {/if}

    {#each lists as list (list.key)}
      {@const entries = (players?.[list.key] ?? []) as ServerPlayerEntry[]}
      <section class="panel box">
        <header class="panel-head stacked">
          <div class="title-row">
            <h2 class="panel-title">{t(`localServers.players.${list.key}`)}</h2>
            <span class="count-pill">{entries.length}</span>
            {#if list.key === 'whitelist' && players}
              <span class="spacer"></span>
              <span class="toggle-label">{players.whitelistOn ? t('localServers.players.whitelistOn') : t('localServers.players.whitelistOff')}</span>
              <Toggle checked={players.whitelistOn} label={t('localServers.players.whitelistToggle')} disabled={!!pending}
                onchange={(v) => act(v ? 'whitelistOn' : 'whitelistOff', null)} />
            {/if}
          </div>
          <p class="panel-hint">{t(`localServers.players.${list.key}Hint`)}</p>
        </header>
        <form class="add" onsubmit={(e) => { e.preventDefault(); submit(list); }}>
          <span class="field grow" class:invalid={names[list.key].length > 0 && !namePattern.test(names[list.key].trim())}>
            <input bind:value={names[list.key]} maxlength="16" spellcheck="false" placeholder={t('localServers.players.namePlaceholder')} aria-label={t(`localServers.players.${list.key}Add`)} />
          </span>
          <button class="btn btn-secondary" type="submit" disabled={!!pending || !namePattern.test(names[list.key].trim())}>
            {#if pending?.startsWith(list.add + ':')}<span class="spinner"></span>{:else}<Icon name="plus" size={14} />{/if}{t(`localServers.players.${list.key}Add`)}
          </button>
        </form>
        {#if players && entries.length === 0}
          <p class="empty">{t(`localServers.players.${list.key}Empty`)}</p>
        {:else}
          <ul class="list">
            {#each entries as p (p.name)}
              <li class="row">
                <Head uuid={p.uuid} size={26} />
                <span class="col">
                  <span class="name truncate">{p.name}</span>
                  {#if list.key === 'banned' && p.reason}<span class="sub truncate">{p.reason}</span>{/if}
                </span>
                <button class="icon-btn" disabled={!!pending} aria-label={t(`localServers.players.${list.key}Remove`, { name: p.name })} title={t(`localServers.players.${list.key}Remove`, { name: p.name })} onclick={() => act(list.remove, p.name)}>
                  {#if pending === `${list.remove}:${p.name}`}<span class="spinner"></span>{:else}<Icon name="x" size={13} />{/if}
                </button>
              </li>
            {/each}
          </ul>
        {/if}
      </section>
    {/each}
  </div>
</div>

<style>
  .scroll {
    flex-grow: 1;
    min-height: 0;
    overflow-y: auto;
    display: flex;
    flex-direction: column;
    gap: 12px;
  }
  .note {
    display: flex;
    align-items: center;
    gap: 8px;
    font-size: 12.5px;
    color: var(--muted-2);
  }
  .grid {
    display: grid;
    grid-template-columns: repeat(auto-fill, minmax(340px, 1fr));
    gap: 12px;
    align-items: start;
  }
  .box {
    display: flex;
    flex-direction: column;
    min-width: 0;
    padding-bottom: 8px;
  }
  .title-row {
    display: flex;
    align-items: center;
    gap: 8px;
    min-height: 30px;
  }
  .toggle-label {
    font-size: 12px;
    color: var(--muted-2);
  }
  .spacer {
    flex-grow: 1;
  }
  .add {
    display: flex;
    gap: 8px;
    padding: 8px 16px 10px;
  }
  .grow {
    flex-grow: 1;
    min-width: 0;
  }
  .empty {
    padding: 10px 16px 12px;
    font-size: 12.5px;
    color: var(--muted-2);
  }
  .list {
    list-style: none;
    margin: 0;
    padding: 0 8px;
  }
  .row {
    min-height: 44px;
    padding: 6px 8px;
    border-radius: var(--radius-m);
    display: flex;
    align-items: center;
    gap: 10px;
  }
  .row:hover {
    background: var(--hover);
  }
  .col {
    flex-grow: 1;
    min-width: 0;
    display: flex;
    flex-direction: column;
    gap: 2px;
  }
  .name {
    font-size: 13.5px;
    font-weight: 600;
    color: var(--text);
  }
  .sub {
    font-size: 11.5px;
    color: var(--muted-2);
  }
</style>
