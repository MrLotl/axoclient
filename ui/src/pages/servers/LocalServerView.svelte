<script lang="ts">
  import { onDestroy, onMount } from 'svelte';
  import { app } from '../../lib/stores/app.svelte';
  import { call, on } from '../../lib/bridge/bridge';
  import { t } from '../../lib/i18n';
  import Icon from '../../lib/components/Icon.svelte';
  import PageHeader from '../../lib/components/PageHeader.svelte';
  import Tabs from '../../lib/components/Tabs.svelte';
  import ImageBox from '../../lib/components/ImageBox.svelte';
  import EmptyState from '../../lib/components/EmptyState.svelte';
  import PowerButton from './PowerButton.svelte';
  import OverviewTab from './OverviewTab.svelte';
  import PlayersTab from './PlayersTab.svelte';
  import AddonsTab from './AddonsTab.svelte';
  import SettingsTab from './SettingsTab.svelte';
  import PropertiesTab from './PropertiesTab.svelte';
  import InviteDialog from './InviteDialog.svelte';
  import ServerNameDialog from './ServerNameDialog.svelte';
  import BackdropPicker from '../../lib/components/BackdropPicker.svelte';
  import { expand, fadeOnly } from '../../lib/util/motion';
  import { backdropSource, joinServer, phaseLabel, phaseOf, serverArt, softwareName } from '../../lib/util/localServer';
  import { remoteHostId } from '../../lib/util/remoteHost';
  import type { RemoteHost, ServerNameList, ServerView, TunnelView } from '../../lib/types';

  let { id }: { id: string } = $props();

  type Tab = 'overview' | 'players' | 'addons' | 'settings' | 'properties';

  let server = $state<ServerView | null>(null);
  let missing = $state(false);
  let unreachable = $state<RemoteHost | null>(null);
  let addonCount = $state<number | null>(null);
  let restarting = $state(false);

  const phase = $derived(server ? phaseOf(server) : 'stopped');
  const proxy = $derived(server?.software === 'velocity');
  const tabs = $derived<{ value: Tab; label: string; count?: number | null; live?: boolean }[]>([
    { value: 'overview', label: t('localServers.tabs.overview') },
    ...(proxy ? [] : [{ value: 'players' as Tab, label: t('localServers.tabs.players'), count: server?.running ? server.onlinePlayers : null, live: !!server?.running && server.onlinePlayers > 0 }]),
    ...(server && server.software !== 'vanilla' ? [{ value: 'addons' as Tab, label: t(server.software === 'fabric' ? 'localServers.tabs.mods' : 'localServers.tabs.plugins'), count: addonCount }] : []),
    { value: 'settings', label: t('localServers.tabs.settings') },
    ...(proxy ? [] : [{ value: 'properties' as Tab, label: t('localServers.tabs.properties') }])
  ]);
  let tab = $state<Tab>((app.route.tab as Tab) ?? 'overview');
  const current = $derived<Tab>(tabs.some((x) => x.value === tab) ? tab : 'overview');

  let dirty = $state(false);
  let backdropOpen = $state(false);
  let inviting = $state(false);
  let playersVersion = $state(0);
  let names = $state<ServerNameList | null>(null);
  let naming = $state(false);
  let tunnel = $state<TunnelView | null>(null);
  const named = $derived(names?.names.find((n) => n.server === id) ?? null);
  const address = $derived(named?.address ?? null);
  // Auf Server dieses PCs führt ein Name nur über AxoClient. Wer schon einen hat, kann ihn noch freigeben.
  const nameable = $derived(!!names?.available && (!!named || !!server?.host || (!proxy && !!tunnel?.supported)));

  function selectTab(next: Tab) {
    if (next === current) {
      return;
    }
    if (!dirty) {
      tab = next;
      return;
    }
    app.dialog = {
      kind: 'confirm',
      data: {
        title: t('modConfig.discardTitle'),
        text: t('localServers.discardText'),
        confirm: t('modConfig.discard'),
        danger: true,
        icon: 'warning',
        onconfirm: () => {
          dirty = false;
          tab = next;
        }
      }
    };
  }

  // Merkt sich, welcher Lauf noch mit den alten Einstellungen läuft. Nach einem Neustart ist der Hinweis von selbst weg.
  let outdatedRun = $state<string | null>(null);
  const restartNeeded = $derived(phase === 'running' && outdatedRun !== null && outdatedRun === server?.startedAt);
  const markChanged = () => (outdatedRun = server?.startedAt ?? null);

  const art = $derived(server ? serverArt(server) : null);
  $effect(() => {
    app.stageOverride = art;
  });
  onDestroy(() => (app.stageOverride = null));

  async function load() {
    // Beim Verlassen der Seite ist die id schon weg, während sie noch ausblendet.
    const wanted = id;
    if (!wanted) {
      return;
    }
    try {
      const list = await call<ServerView[]>('localServers.list');
      const found = list.find((s) => s.id === wanted) ?? null;
      const hostId = remoteHostId(wanted);
      const hosts = !found && hostId ? await call<RemoteHost[]>('remoteHosts.list') : [];
      if (wanted !== id) {
        return;
      }
      unreachable = hosts.find((h) => h.id === hostId && !h.online) ?? null;
      // Reißt nur die Verbindung ab, bleibt der letzte Stand stehen.
      if (!unreachable) {
        server = found;
      }
      missing = server === null;
    } catch (e) {
      app.error(e);
    }
  }

  async function loadNames() {
    try {
      names = await call<ServerNameList>('serverNames.list');
    } catch {
      // Ohne Online-Service geht alles außer den Namen.
    }
  }

  async function loadTunnel() {
    const wanted = id;
    if (!wanted) {
      return;
    }
    let view: TunnelView | null = null;
    try {
      view = await call<TunnelView>('localServers.tunnel', { id: wanted });
    } catch {
      // Ein älteres Server-Programm auf dem anderen Rechner kennt das noch nicht.
    }
    if (wanted === id) {
      tunnel = view;
    }
  }

  async function setTunnel(enabled: boolean) {
    const wasPublic = !!tunnel?.publicAddress;
    tunnel = await call<TunnelView>('localServers.setTunnel', { id, enabled });
    if (wasPublic && !enabled && named) {
      await call('serverNames.set', { id, name: named.name });
    }
    return tunnel;
  }

  // Für alle mit dem Namen, oder nur mit Einladung. Der Dienst muss das zum Namen wissen.
  async function setPublic(enabled: boolean) {
    tunnel = await call<TunnelView>('localServers.setTunnelPublic', { id, enabled });
    if (named) {
      await call('serverNames.set', { id, name: named.name });
    }
    return tunnel;
  }

  async function countAddons() {
    try {
      addonCount = (await call<unknown[]>('localServers.addons', { id })).length;
    } catch {
      addonCount = null;
    }
  }

  onMount(() => {
    load().then(() => {
      if (server && server.software !== 'vanilla') {
        countAddons();
      }
    });
    loadNames();
    loadTunnel();
    const off = on('servers.changed', load);
    const offTunnels = on('tunnels.changed', loadTunnel);
    const offNames = on('serverNames.changed', loadNames);
    const timer = setInterval(() => server?.running && load(), 5000);
    return () => {
      off();
      offNames();
      offTunnels();
      clearInterval(timer);
    };
  });

  async function restart() {
    restarting = true;
    try {
      await call('localServers.stop', { id });
      await call('localServers.start', { id });
    } catch (e) {
      app.error(e);
    } finally {
      restarting = false;
    }
  }

  async function setIcon(base64: string | null) {
    try {
      await call('localServers.setImage', { id, banner: false, base64 });
      await load();
    } catch (e) {
      app.error(e);
    }
  }

  async function changeBackdrop(type: string, data: object) {
    await call(type, { id, ...data });
    backdropOpen = false;
    await load();
    app.toast(t('backdrop.saved'), 'success');
  }
</script>

<div class="page">
  {#if server}
    <PageHeader title={server.name} large crumb={t('localServers.title')} oncrumb={() => app.navigate({ page: 'localServers' })}>
      {#snippet tile()}
        <ImageBox url={server!.iconUrl} fallbackIcon="servers" width={72} radius={10} pixelated droppable editable removable={!server!.iconUrl.endsWith('?v=0') && !!server!.iconUrl} outputWidth={64}
          cropTitle={t('localServers.icon')} editLabel={t('localServers.chooseIcon')} onchange={setIcon} />
      {/snippet}
      {#snippet sub()}
        <span class="glass state {phase}"><i aria-hidden="true"></i>{phaseLabel(phase)}</span>
        <span class="glass">{softwareName[server!.software]} {server!.version}</span>
        {#if server!.host}<span class="glass host"><Icon name="globe" size={12} />{server!.host.name}</span>{/if}
      {/snippet}
      {#snippet actions()}
        <div class="backdrop-area">
          <button
            class="icon-btn md"
            class:open={backdropOpen}
            aria-label={t('backdrop.change')}
            title={t('backdrop.change')}
            aria-haspopup="dialog"
            aria-expanded={backdropOpen}
            onclick={() => (backdropOpen = !backdropOpen)}>
            <Icon name="image" size={16} />
          </button>
          {#if backdropOpen}
            <BackdropPicker
              source={backdropSource(server!)}
              onclose={() => (backdropOpen = false)}
              onpick={(gradientOnly, panoramaView) => changeBackdrop('localServers.setBackdrop', { gradientOnly, panoramaView })}
              onimage={(base64) => changeBackdrop('localServers.setImage', { banner: true, base64 })} />
          {/if}
        </div>
        {#if !server!.host}
          <button class="icon-btn md" aria-label={t('localServers.folder', { name: server!.name })} title={t('common.openFolder')} onclick={() => call('shell.openFolder', { kind: 'server', id })}><Icon name="folder" size={16} /></button>
        {/if}
        {#if server!.running}
          <button class="icon-btn md" disabled={restarting || phase !== 'running'} aria-label={t('localServers.restart')} title={t('localServers.restart')} onclick={restart}><Icon name="refresh" size={16} /></button>
        {/if}
        <PowerButton server={server!} large />
        {#if phase === 'running' && !proxy}
          <button class="btn btn-primary lg join" onclick={() => joinServer(server!)}><Icon name="play" size={14} />{t('common.join')}</button>
        {/if}
      {/snippet}
    </PageHeader>

    <Tabs value={current} label={t('localServers.areas')} {tabs} onchange={selectTab} />

    {#if unreachable}
      <div class="notice" transition:expand>
        <Icon name="warning" size={15} />
        <span class="grow">{t('remote.unreachable', { name: unreachable.name })}</span>
      </div>
    {:else if server.detached && phase === 'running'}
      <div class="notice" transition:expand>
        <Icon name="info" size={15} />
        <span class="grow">{t('localServers.detached')}</span>
        <button class="btn btn-secondary sm" onclick={restart}><Icon name="refresh" size={13} />{t('localServers.restartNow')}</button>
      </div>
    {:else if restartNeeded}
      <div class="notice" transition:expand>
        <Icon name="info" size={15} />
        <span class="grow">{t('localServers.restartNeeded')}</span>
        <button class="btn btn-secondary sm" onclick={restart}><Icon name="refresh" size={13} />{t('localServers.restartNow')}</button>
      </div>
    {/if}

    {#key current}
      <div class="tab-body" in:fadeOnly={{ duration: 150 }}>
        {#if current === 'overview'}
          <OverviewTab {server} {address} {tunnel} ontunnel={setTunnel} onpublic={setPublic} onname={nameable ? () => (naming = true) : null} onplayers={() => (tab = 'players')} onsettings={() => (tab = 'settings')} oninvite={() => (inviting = true)} />
        {:else if current === 'players'}
          <PlayersTab {server} version={playersVersion} oninvite={() => (inviting = true)} />
        {:else if current === 'addons'}
          <AddonsTab {server} bind:count={addonCount} bind:dirty onchanged={markChanged} />
        {:else if current === 'properties'}
          <PropertiesTab {server} bind:dirty onsaved={load} onchanged={markChanged} />
        {:else}
          <SettingsTab {server} bind:dirty onsaved={load} onchanged={markChanged} />
        {/if}
      </div>
    {/key}

    {#if inviting}
      <InviteDialog {server} name={named && (named.ip || tunnel?.publicAddress) ? named.address : null} {tunnel} ontunnel={setTunnel} onclose={() => (inviting = false)} onsent={() => playersVersion++} />
    {/if}
    {#if naming && names}
      <ServerNameDialog {server} {names} {tunnel} onclose={() => (naming = false)} />
    {/if}
  {:else if missing}
    <EmptyState icon="servers" title={unreachable ? t('remote.unreachable', { name: unreachable.name }) : t('servers.notFound')}>
      {#snippet action()}<button class="btn btn-secondary" onclick={() => app.navigate({ page: 'localServers' })}>{t('common.back')}</button>{/snippet}
    </EmptyState>
  {/if}
</div>

<style>
  .backdrop-area {
    position: relative;
  }
  .backdrop-area .icon-btn.open {
    background: rgba(255, 255, 255, 0.22);
  }
  .tab-body {
    flex-grow: 1;
    min-height: 0;
    display: flex;
    flex-direction: column;
  }
  .join {
    min-width: 130px;
  }
  .state {
    display: inline-flex;
    align-items: center;
    gap: 7px;
    color: var(--muted);
  }
  .host {
    display: inline-flex;
    align-items: center;
    gap: 6px;
  }
  .state i {
    width: 7px;
    height: 7px;
    border-radius: 50%;
    background: currentColor;
  }
  .state.running {
    color: var(--green);
  }
  .state.starting {
    color: var(--accent-text);
  }
  .state.stopping {
    color: var(--yellow);
  }
  .state.starting i,
  .state.stopping i {
    animation: axo-pulse 1s ease-in-out infinite;
  }
  .notice {
    flex-shrink: 0;
    padding: 9px 10px 9px 14px;
    border-radius: var(--radius-l);
    background: var(--accent-soft);
    box-shadow: inset 0 0 0 1px var(--accent-ring);
    font-size: 13px;
    display: flex;
    align-items: center;
    gap: 10px;
  }
</style>
