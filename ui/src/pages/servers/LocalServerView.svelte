<script lang="ts">
  import { onMount } from 'svelte';
  import { app } from '../../lib/stores/app.svelte';
  import { call, on } from '../../lib/bridge/bridge';
  import { t } from '../../lib/i18n';
  import Icon from '../../lib/components/Icon.svelte';
  import PageHeader from '../../lib/components/PageHeader.svelte';
  import Tabs from '../../lib/components/Tabs.svelte';
  import ImageBox from '../../lib/components/ImageBox.svelte';
  import EmptyState from '../../lib/components/EmptyState.svelte';
  import ServerDialog from './ServerDialog.svelte';
  import PlayersTab from './PlayersTab.svelte';
  import PropertiesTab from './PropertiesTab.svelte';
  import AddonsTab from './AddonsTab.svelte';
  import { megabytes } from '../../lib/util/format';
  import { fadeOnly } from '../../lib/util/motion';
  import type { ServerView } from '../../lib/types';

  let { id }: { id: string } = $props();

  type Tab = 'players' | 'properties' | 'addons';

  let server = $state<ServerView | null>(null);
  let missing = $state(false);
  let editing = $state(false);
  let addonCount = $state<number | null>(null);

  const proxy = $derived(server?.software === 'velocity');
  const addons = $derived(server ? server.software !== 'vanilla' : false);
  const tabs = $derived<{ value: Tab; label: string; count?: number | null; live?: boolean }[]>([
    ...(proxy ? [] : [{ value: 'players' as Tab, label: t('localServers.tabs.players'), count: server?.running ? server.onlinePlayers : null, live: !!server?.running && server.onlinePlayers > 0 }]),
    ...(proxy ? [] : [{ value: 'properties' as Tab, label: t('localServers.tabs.properties') }]),
    ...(addons ? [{ value: 'addons' as Tab, label: t(server?.software === 'fabric' ? 'localServers.tabs.mods' : 'localServers.tabs.plugins'), count: addonCount }] : [])
  ]);
  let tab = $state<Tab>((app.route.tab as Tab) ?? 'players');
  const current = $derived<Tab>(tabs.some((x) => x.value === tab) ? tab : (tabs[0]?.value ?? 'players'));

  const job = $derived(app.jobFor('server.start', id));
  const softwareName: Record<string, string> = { vanilla: 'Vanilla', paper: 'Paper', fabric: 'Fabric', velocity: 'Velocity' };

  async function load() {
    try {
      const list = await call<ServerView[]>('localServers.list');
      server = list.find((s) => s.id === id) ?? null;
      missing = server === null;
    } catch (e) {
      app.error(e);
    }
  }

  onMount(() => {
    load();
    const off = on('servers.changed', load);
    const timer = setInterval(() => server?.running && load(), 5000);
    return () => {
      off();
      clearInterval(timer);
    };
  });

  async function toggle() {
    if (!server) {
      return;
    }
    try {
      if (server.running) {
        await call('localServers.stop', { id });
      } else {
        if (!server.eulaAccepted && !proxy) {
          editing = true;
          app.toast(t('servers.eulaMissing'), 'error');
          return;
        }
        await call('localServers.start', { id });
      }
    } catch (e) {
      app.error(e);
    }
  }

  async function restart() {
    try {
      await call('localServers.stop', { id });
      await call('localServers.start', { id });
    } catch (e) {
      app.error(e);
    }
  }

  async function setImage(base64: string | null) {
    try {
      await call('localServers.setImage', { id, banner: false, base64 });
      await load();
    } catch (e) {
      app.error(e);
    }
  }
</script>

<div class="page">
  {#if server}
    <PageHeader title={server.name} large crumb={t('app.nav.localServers')} oncrumb={() => app.navigate({ page: 'localServers' })}>
      {#snippet tile()}
        <ImageBox url={server!.iconUrl} fallbackIcon="servers" width={72} radius={10} pixelated droppable editable outputWidth={64}
          cropTitle={t('localServers.icon')} onchange={(b64) => setImage(b64)} />
      {/snippet}
      {#snippet sub()}
        <span class="glass">{softwareName[server!.software]} {server!.version}</span>
        <span class="glass mono">localhost:{server!.port}</span>
        {#if server!.running}
          <span class="glass live"><i aria-hidden="true"></i>{t('common.running')}</span>
          {#if server!.memoryUsedMb}<span class="glass">{megabytes(server!.memoryUsedMb)} / {megabytes(server!.memoryMb)}</span>{/if}
        {/if}
        {#if server!.publicAddress}<span class="glass">{t('localServers.internet', { address: server!.publicAddress })}</span>{/if}
      {/snippet}
      {#snippet actions()}
        <button class="icon-btn md" aria-label={t('localServers.logs', { name: server!.name })} title={t('localServers.logsShort')} onclick={() => app.navigate({ page: 'console', id: `server:${id}` })}><Icon name="terminal" size={16} /></button>
        <button class="icon-btn md" aria-label={t('localServers.folder', { name: server!.name })} title={t('common.openFolder')} onclick={() => call('shell.openFolder', { kind: 'server', id })}><Icon name="folder" size={16} /></button>
        <button class="icon-btn md" aria-label={t('localServers.edit', { name: server!.name })} title={t('common.edit')} onclick={() => (editing = true)}><Icon name="settings" size={16} /></button>
        <button class="btn lg start {server!.running ? 'btn-secondary' : 'btn-primary'}" disabled={!!job} onclick={toggle}>
          {#if job}<span class="spinner dark"></span>{:else}<Icon name={server!.running ? 'stop' : 'play'} size={14} />{/if}
          {server!.running ? t('common.stop') : t('common.start')}
        </button>
      {/snippet}
    </PageHeader>

    {#if tabs.length > 1}
      <Tabs value={current} label={t('localServers.areas')} {tabs} onchange={(v) => (tab = v)} />
    {/if}

    {#key current}
      <div class="tab-body" in:fadeOnly={{ duration: 150 }}>
        {#if current === 'players'}
          <PlayersTab {server} />
        {:else if current === 'properties'}
          <PropertiesTab {server} onrestart={restart} />
        {:else if current === 'addons'}
          <AddonsTab {server} bind:count={addonCount} />
        {/if}
      </div>
    {/key}
  {:else if missing}
    <EmptyState icon="servers" title={t('servers.notFound')} text="">
      {#snippet action()}<button class="btn btn-secondary" onclick={() => app.navigate({ page: 'localServers' })}>{t('common.back')}</button>{/snippet}
    </EmptyState>
  {/if}
</div>

{#if editing && server}
  <ServerDialog {server} draft={null} onclose={() => (editing = false)} onsaved={load} />
{/if}

<style>
  .tab-body {
    flex-grow: 1;
    min-height: 0;
    display: flex;
    flex-direction: column;
  }
  .start {
    min-width: 150px;
  }
  .mono {
    font-family: var(--mono);
    font-size: 11.5px;
  }
  .live {
    display: inline-flex;
    align-items: center;
    gap: 6px;
    color: var(--green);
  }
  .live i {
    width: 6px;
    height: 6px;
    border-radius: 50%;
    background: currentColor;
  }
</style>
