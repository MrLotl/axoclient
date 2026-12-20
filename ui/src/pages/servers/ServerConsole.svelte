<script lang="ts">
  import { onMount, type Snippet } from 'svelte';
  import { app } from '../../lib/stores/app.svelte';
  import { call, on } from '../../lib/bridge/bridge';
  import { t } from '../../lib/i18n';
  import Icon from '../../lib/components/Icon.svelte';
  import LogView from '../../lib/components/LogView.svelte';
  import type { LogLine, ServerView } from '../../lib/types';

  let { server, head }: { server: ServerView; head: Snippet } = $props();

  const key = $derived(`server:${server.id}`);
  const usable = $derived(server.running && !server.stopping && !server.detached);
  let lines = $state<LogLine[]>([]);
  let command = $state('');
  let history: string[] = [];
  let historyIndex = -1;

  async function load() {
    try {
      lines = await call<LogLine[]>('console.lines', { key, max: 1000 });
    } catch (e) {
      app.error(e);
    }
  }

  // Ein Neustart beginnt ein neues Log.
  const session = $derived(server.startedAt);
  $effect(() => {
    void session;
    load();
  });

  onMount(() =>
    on<{ key: string; line: LogLine }[]>('console.lines', (batch) => {
      const mine = batch.filter((b) => b.key === key).map((b) => b.line);
      if (mine.length) {
        lines = [...lines, ...mine].slice(-2000);
      }
    })
  );

  async function send() {
    const text = command.trim();
    if (!text || !usable) {
      return;
    }
    try {
      await call('console.command', { id: server.id, command: text });
      history = [text, ...history].slice(0, 50);
      historyIndex = -1;
      command = '';
    } catch (e) {
      app.error(e);
    }
  }

  function onkeydown(e: KeyboardEvent) {
    if (e.key === 'Enter') {
      send();
    } else if (e.key === 'ArrowUp' && history.length) {
      historyIndex = Math.min(history.length - 1, historyIndex + 1);
      command = history[historyIndex];
      e.preventDefault();
    } else if (e.key === 'ArrowDown') {
      historyIndex = Math.max(-1, historyIndex - 1);
      command = historyIndex >= 0 ? history[historyIndex] : '';
      e.preventDefault();
    }
  }
</script>

<section class="console">
  <header class="panel-head">
    {@render head()}
    <div class="end">
      <button class="icon-btn" aria-label={t('localServers.logs', { name: server.name })} title={t('localServers.overview.openConsole')} onclick={() => app.navigate({ page: 'console', id: key })}><Icon name="expand" size={14} /></button>
    </div>
  </header>
  {#if lines.length}
    <div class="log"><LogView {lines} /></div>
  {:else}
    <div class="empty">
      <Icon name="terminal" size={20} />
      <p>{server.detached ? t('localServers.detached') : server.running ? t('localServers.overview.consoleWaiting') : t('localServers.overview.consoleEmpty')}</p>
    </div>
  {/if}
  <div class="field command" class:off={!usable}>
    <span class="prompt" aria-hidden="true">&gt;</span>
    <input bind:value={command} {onkeydown} disabled={!usable} spellcheck="false" aria-label={t('console.command')} placeholder={usable ? t('console.commandPlaceholder') : t('servers.notRunning')} />
    <button class="icon-btn flat" disabled={!usable || !command.trim()} aria-label={t('common.send')} title={t('common.send')} onclick={send}><Icon name="send" size={14} /></button>
  </div>
</section>

<style>
  .console {
    min-width: 0;
    min-height: 320px;
    border-radius: var(--radius-l);
    background: var(--glass);
    border: 1px solid var(--line);
    overflow: hidden;
    display: flex;
    flex-direction: column;
  }
  .log {
    position: relative;
    flex-grow: 1;
    min-height: 0;
    display: flex;
  }
  .log :global(.log) {
    border-radius: 0;
    box-shadow: none;
    background: rgba(0, 0, 0, 0.22);
  }
  .empty {
    flex-grow: 1;
    padding: 24px;
    background: rgba(0, 0, 0, 0.22);
    color: var(--faint);
    font-size: 13px;
    display: flex;
    flex-direction: column;
    align-items: center;
    justify-content: center;
    gap: 10px;
    text-align: center;
  }
  .command {
    flex-shrink: 0;
    height: 44px;
    padding-right: 7px;
    border-radius: 0;
    border-top: 1px solid var(--line);
    background: transparent;
  }
  .command input {
    font-family: var(--mono);
    font-size: 12.5px;
  }
  .command.off {
    opacity: 0.6;
  }
  .prompt {
    font-family: var(--mono);
    font-weight: 700;
    color: var(--accent-text);
  }
</style>
