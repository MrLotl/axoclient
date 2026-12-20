<script lang="ts">
  import { onMount, untrack } from 'svelte';
  import { app } from '../../lib/stores/app.svelte';
  import { call } from '../../lib/bridge/bridge';
  import { t } from '../../lib/i18n';
  import Icon from '../../lib/components/Icon.svelte';
  import ConfigEditor from '../../lib/components/ConfigEditor.svelte';
  import { adaptProperties, encodeProperty } from '../../lib/util/serverProperties';
  import type { ConfigSource, ModConfigBackup, ModConfigDocument, ServerView } from '../../lib/types';

  let {
    server,
    dirty = $bindable(false),
    onsaved,
    onchanged
  }: { server: ServerView; dirty?: boolean; onsaved: () => Promise<void>; onchanged: () => void } = $props();

  let doc = $state<ModConfigDocument | null>(null);
  let query = $state('');
  let mode = $state<'smart' | 'form' | 'text'>('smart');

  const source: ConfigSource = {
    read: () => call<ModConfigDocument>('localServers.propertiesFile', { id: server.id }),
    save: (text, version) => call<ModConfigDocument>('localServers.savePropertiesFile', { id: server.id, text, version }),
    backups: () => call<ModConfigBackup[]>('localServers.propertiesBackups', { id: server.id }),
    restore: (backup) => call<ModConfigDocument>('localServers.restoreProperties', { id: server.id, backup }),
    reveal: untrack(() => server.host) ? undefined : () => call('shell.openFolder', { kind: 'server', id: server.id })
  };

  onMount(async () => {
    try {
      doc = await source.read();
    } catch (e) {
      app.error(e);
    }
  });

  async function saved() {
    onchanged();
    await onsaved();
  }
</script>

<section class="file" aria-label="server.properties">
  {#if doc}
    <ConfigEditor bind:doc bind:dirty bind:mode {source} title={t('localServers.file.title')} query={query.trim().toLowerCase()} onclearquery={() => (query = '')} adapt={adaptProperties} encode={encodeProperty} onsaved={saved}>
      {#snippet toolbar()}
        <span class="field filter">
          <Icon name="search" size={14} />
          <input bind:value={query} spellcheck="false" placeholder={t('localServers.file.filter')} aria-label={t('localServers.file.filter')} />
        </span>
      {/snippet}
    </ConfigEditor>
  {:else}
    <div class="wait"><span class="spinner"></span></div>
  {/if}
</section>

<style>
  .file {
    flex-grow: 1;
    min-height: 0;
    border-radius: var(--radius-l);
    background: var(--panel);
    overflow: hidden;
    display: flex;
    flex-direction: column;
  }
  .filter {
    width: 240px;
    min-width: 120px;
    height: 34px;
  }
  .wait {
    margin: auto;
  }
</style>
