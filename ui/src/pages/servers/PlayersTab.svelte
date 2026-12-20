<script lang="ts">
  import { untrack } from 'svelte';
  import { app } from '../../lib/stores/app.svelte';
  import { call } from '../../lib/bridge/bridge';
  import { t } from '../../lib/i18n';
  import Icon from '../../lib/components/Icon.svelte';
  import Head from '../../lib/components/Head.svelte';
  import Toggle from '../../lib/components/Toggle.svelte';
  import type { ServerPlayers, ServerPlayerEntry, ServerView } from '../../lib/types';

  let { server, version, oninvite }: { server: ServerView; version: number; oninvite: () => void } = $props();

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
  const busy = $derived(!!pending || server.stopping);

  async function load() {
    try {
      players = await call<ServerPlayers>('localServers.players', { id: server.id });
    } catch (e) {
      app.error(e);
    }
  }

  // "version" zählt hoch, wenn eine Einladung die Whitelist geändert hat.
  $effect(() => {
    void version;
    untrack(load);
  });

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

  const same = (a: string, b: string) => a.toLowerCase() === b.toLowerCase();
  const uuidOf = (name: string) => (players ? [...players.whitelist, ...players.ops, ...players.banned].find((p) => same(p.name, name))?.uuid : null) ?? null;
  const isOp = (name: string) => players?.ops.some((p) => same(p.name, name)) ?? false;

  function submit(list: (typeof lists)[number]) {
    const name = names[list.key].trim();
    if (namePattern.test(name)) {
      act(list.add, name, list.key);
    }
  }
</script>

<div class="players">
  {#if players && (!server.running || !players.onlineMode)}
    <p class="note"><Icon name="info" size={14} />{t(players.onlineMode ? 'localServers.players.stoppedNote' : 'localServers.players.offlineNote')}</p>
  {/if}

  <div class="grid">
    <section class="box">
      <header>
        <span class="box-icon live" class:off={!server.running}><Icon name="party" size={15} /></span>
        <div class="titles">
          <h2 class="panel-title">{t('localServers.players.online')}</h2>
          <p class="panel-hint">{t('localServers.players.onlineHint')}</p>
        </div>
        <span class="count-pill">{server.running ? server.players.length : 0} / {server.maxPlayers}</span>
        <button class="btn btn-secondary sm" onclick={oninvite}><Icon name="addUser" size={13} />{t('localServers.invite.open')}</button>
      </header>
      {#if server.running && server.players.length}
        <ul>
          {#each server.players as name (name)}
            <li>
              <Head uuid={uuidOf(name)} size={30} />
              <span class="name truncate">{name}</span>
              {#if isOp(name)}<span class="chip">{t('localServers.players.opBadge')}</span>{/if}
              <span class="spacer"></span>
              {#if !isOp(name)}
                <button class="btn btn-quiet sm" disabled={busy} onclick={() => act('op', name)}>{t('localServers.players.makeOp')}</button>
              {/if}
              <button class="btn btn-quiet sm" disabled={busy} onclick={() => act('kick', name)}>{t('localServers.players.kick')}</button>
              <button class="btn btn-danger sm" disabled={busy} onclick={() => act('ban', name)}>{t('localServers.players.ban')}</button>
            </li>
          {/each}
        </ul>
      {:else}
        <p class="empty">{server.running ? t('localServers.players.nobodyOnline') : t('localServers.overview.serverOff')}</p>
      {/if}
    </section>

    {#each lists as list (list.key)}
      {@const entries = (players?.[list.key] ?? []) as ServerPlayerEntry[]}
      {@const typed = names[list.key].trim()}
      <section class="box">
        <header>
          <span class="box-icon"><Icon name={list.icon} size={15} /></span>
          <div class="titles">
            <h2 class="panel-title">{t(`localServers.players.${list.key}`)}</h2>
            <p class="panel-hint">{t(`localServers.players.${list.key}Hint`)}</p>
          </div>
          {#if list.key === 'whitelist' && players}
            <Toggle checked={players.whitelistOn} label={t('localServers.players.whitelistToggle')} disabled={busy} onchange={(v) => act(v ? 'whitelistOn' : 'whitelistOff', null)} />
          {:else}
            <span class="count-pill">{entries.length}</span>
          {/if}
        </header>
        {#if entries.length}
          <ul>
            {#each entries as p (p.name)}
              <li>
                <Head uuid={p.uuid} size={30} />
                <span class="who">
                  <span class="name truncate">{p.name}</span>
                  {#if list.key === 'banned' && p.reason}<span class="sub truncate">{p.reason}</span>{/if}
                </span>
                <button class="icon-btn flat" disabled={busy} aria-label={t(`localServers.players.${list.key}Remove`, { name: p.name })} title={t(`localServers.players.${list.key}Remove`, { name: p.name })} onclick={() => act(list.remove, p.name)}>
                  {#if pending === `${list.remove}:${p.name}`}<span class="spinner small"></span>{:else}<Icon name="x" size={13} />{/if}
                </button>
              </li>
            {/each}
          </ul>
        {:else}
          <p class="empty">{players ? t(`localServers.players.${list.key}Empty`) : ''}</p>
        {/if}
        <form onsubmit={(e) => { e.preventDefault(); submit(list); }}>
          <span class="field grow" class:invalid={typed.length > 0 && !namePattern.test(typed)}>
            <input bind:value={names[list.key]} maxlength="16" spellcheck="false" placeholder={t('localServers.players.namePlaceholder')} aria-label={t(`localServers.players.${list.key}Add`)} />
          </span>
          <button class="btn btn-secondary" type="submit" disabled={busy || !namePattern.test(typed)}>
            {#if pending?.startsWith(list.add + ':')}<span class="spinner small"></span>{:else}<Icon name="plus" size={14} />{/if}{t(`localServers.players.${list.key}Add`)}
          </button>
        </form>
      </section>
    {/each}
  </div>
</div>

<style>
  .players {
    flex-grow: 1;
    min-height: 0;
    overflow-y: auto;
    display: flex;
    flex-direction: column;
    gap: 12px;
  }
  .note {
    flex-shrink: 0;
    font-size: 12.5px;
    color: var(--muted);
    display: flex;
    align-items: center;
    gap: 8px;
  }
  .grid {
    flex-grow: 1;
    display: grid;
    grid-template-columns: repeat(2, minmax(0, 1fr));
    grid-auto-rows: minmax(260px, 1fr);
    gap: 16px;
  }
  @media (max-width: 900px) {
    .grid {
      grid-template-columns: minmax(0, 1fr);
    }
  }
  .box {
    min-width: 0;
    min-height: 0;
    border-radius: var(--radius-l);
    background: var(--glass);
    border: 1px solid var(--line);
    overflow: hidden;
    display: flex;
    flex-direction: column;
  }
  header {
    flex-shrink: 0;
    padding: 14px 16px 12px;
    display: flex;
    align-items: center;
    gap: 12px;
  }
  .box-icon {
    width: 34px;
    height: 34px;
    flex-shrink: 0;
    border-radius: 8px;
    background: var(--accent-soft-strong);
    color: var(--accent-text);
    display: flex;
    align-items: center;
    justify-content: center;
  }
  .box-icon.live {
    background: var(--green-bg);
    color: var(--green);
  }
  .box-icon.off {
    background: rgba(255, 255, 255, 0.07);
    color: var(--muted);
  }
  .titles {
    flex-grow: 1;
    min-width: 0;
    display: flex;
    flex-direction: column;
    gap: 3px;
  }
  ul {
    flex: 1 1 0;
    min-height: 88px;
    overflow-y: auto;
    margin: 0;
    padding: 0 8px 8px;
    list-style: none;
  }
  li {
    min-height: 44px;
    padding: 6px 8px;
    border-radius: var(--radius-m);
    display: flex;
    align-items: center;
    gap: 10px;
  }
  li:hover {
    background: var(--hover);
  }
  .who {
    flex-grow: 1;
    min-width: 0;
    display: flex;
    flex-direction: column;
    gap: 2px;
  }
  .name {
    font-size: 13.5px;
    font-weight: 600;
  }
  .sub {
    font-size: 11.5px;
    color: var(--muted-2);
  }
  .spacer {
    flex-grow: 1;
  }
  .empty {
    margin: auto;
    padding: 16px;
    font-size: 13px;
    color: var(--muted-2);
    text-align: center;
  }
  form {
    flex-shrink: 0;
    padding: 12px 16px;
    border-top: 1px solid var(--line);
    display: flex;
    gap: 8px;
  }
  form .field {
    min-width: 0;
  }
  .spinner.small {
    width: 14px;
    height: 14px;
    border-width: 2px;
  }
</style>
