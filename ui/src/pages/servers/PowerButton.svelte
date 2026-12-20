<script lang="ts">
  import Icon from '../../lib/components/Icon.svelte';
  import { t } from '../../lib/i18n';
  import { phaseOf, toggleServer } from '../../lib/util/localServer';
  import type { ServerView } from '../../lib/types';

  let { server, large = false }: { server: ServerView; large?: boolean } = $props();

  const phase = $derived(phaseOf(server));
  const busy = $derived(phase === 'starting' || phase === 'stopping');
</script>

<button class="btn power {large ? 'lg' : 'sm'} {phase === 'stopped' ? 'btn-primary' : 'btn-secondary'}" class:stop={phase === 'running'} disabled={busy} aria-busy={busy} onclick={() => toggleServer(server)}>
  {#if busy}<span class="spinner"></span>{:else}<Icon name={phase === 'running' ? 'stop' : 'play'} size={large ? 14 : 12} />{/if}
  {phase === 'running' ? t('common.stop') : phase === 'stopping' ? t('servers.stopping') : phase === 'starting' ? t('servers.startingShort') : t('common.start')}
</button>

<style>
  .power {
    min-width: 104px;
  }
  .power.lg {
    min-width: 150px;
  }
  .power:disabled {
    opacity: 0.75;
  }
  .stop:not(:disabled):hover {
    background: var(--red-soft);
    color: var(--red);
  }
  .spinner {
    width: 14px;
    height: 14px;
    border-width: 2px;
  }
</style>
