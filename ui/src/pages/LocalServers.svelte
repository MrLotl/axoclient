<script lang="ts">
  import { onMount } from 'svelte';
  import { flip } from 'svelte/animate';
  import { pop, reducedMotion, DUR, fadeOnly } from '../lib/util/motion';

  const flipMs = reducedMotion() ? 0 : DUR.slow;
  import { app } from '../lib/stores/app.svelte';
  import { call, on } from '../lib/bridge/bridge';
  import { t, tr } from '../lib/i18n';
  import Icon from '../lib/components/Icon.svelte';
  import PageHeader from '../lib/components/PageHeader.svelte';
  import EmptyState from '../lib/components/EmptyState.svelte';
  import ServerDialog from './servers/ServerDialog.svelte';
  import PairHostDialog from './servers/PairHostDialog.svelte';
  import HostDialog from './servers/HostDialog.svelte';
  import PowerButton from './servers/PowerButton.svelte';
  import ImageBox from '../lib/components/ImageBox.svelte';
  import { duration, megabytes } from '../lib/util/format';
  import { deleteServer, joinServer, localAddress, phaseLabel, phaseOf, serverArt, softwareName } from '../lib/util/localServer';
  import { copyText } from '../lib/util/clipboard';
  import type { RemoteHost, ServerImportDraft, ServerView } from '../lib/types';

  let servers = $state<ServerView[]>([]);
  let loaded = $state(false);
  let creating = $state(false);
  let importDraft = $state<ServerImportDraft | null>(null);
  let copied = $state<string | null>(null);
  let tick = $state(0);
  let hosts = $state<RemoteHost[]>([]);
  let pairing = $state(false);
  let createAt = $state<string | null>(null);
  let openHost = $state<string | null>(null);
  const shownHost = $derived(hosts.find((h) => h.id === openHost) ?? null);

  async function loadHosts() {
    try {
      hosts = await call<RemoteHost[]>('remoteHosts.list');
    } catch (e) {
      app.error(e);
    }
  }

  // Direkt nach dem Koppeln steht die Verbindung erst nach einem Moment.
  async function afterPairing(host: RemoteHost) {
    for (let i = 0; i < 40 && !hosts.find((h) => h.id === host.id)?.online; i++) {
      await new Promise((done) => setTimeout(done, 250));
      await loadHosts();
    }
    if (hosts.find((h) => h.id === host.id)?.online) {
      create(host.id);
    }
  }

  async function load() {
    try {
      servers = await call<ServerView[]>('localServers.list');
    } catch (e) {
      app.error(e);
    } finally {
      loaded = true;
    }
  }

  onMount(() => {
    load();
    loadHosts();
    const off = on('servers.changed', load);
    const offHosts = on('remoteHosts.changed', loadHosts);
    const timer = setInterval(() => {
      tick++;
      if (servers.some((s) => s.running)) {
        load();
      }
    }, 5000);
    return () => {
      off();
      offHosts();
      clearInterval(timer);
    };
  });

  const running = $derived(servers.filter((s) => s.running).length);
  async function importServer() {
    try {
      const draft = await call<ServerImportDraft | null>('localServers.inspectFolder');
      if (draft) {
        importDraft = draft;
        creating = true;
      }
    } catch (e) {
      app.error(e);
    }
  }

  async function setImage(id: string, banner: boolean, base64: string | null) {
    try {
      await call('localServers.setImage', { id, banner, base64 });
      await load();
    } catch (e) {
      app.error(e);
    }
  }

  function create(host: string | null = null) {
    importDraft = null;
    createAt = host;
    creating = true;
  }

  async function copy(address: string) {
    await copyText(address);
    copied = address;
    setTimeout(() => (copied = null), 1500);
  }

  function uptime(s: ServerView) {
    tick;
    return s.startedAt ? duration((Date.now() - Date.parse(s.startedAt)) / 1000) : '–';
  }

  const open = (s: ServerView) => app.navigate({ page: 'localServer', id: s.id });

  // Die ganze Karte öffnet die Verwaltung, nur ihre Knöpfe und der Zuschneide-Dialog nicht.
  function cardClick(e: MouseEvent, s: ServerView) {
    if (!(e.target as Element).closest('button, input, [role="dialog"], [role="alertdialog"]')) {
      open(s);
    }
  }

</script>

<div class="page">
  <PageHeader title={t('localServers.title')}>
    {#snippet meta()}
      <span class="count-pill">{servers.length}</span>
      <span class="status-dot" class:ok={running > 0}>{running === 0 ? t('localServers.noneRunning') : t('localServers.running', { count: running })}</span>
    {/snippet}
    {#snippet actions()}
      <button class="icon-btn md" aria-label={t('localServers.openRoot')} title={t('localServers.openRoot')} onclick={() => call('shell.openFolder', { kind: 'servers' })}><Icon name="folder" size={16} /></button>
      <button class="icon-btn md" aria-label={t('localServers.import.button')} title={t('localServers.import.button')} onclick={importServer}><Icon name="import" size={16} /></button>
      <button class="btn btn-secondary" onclick={() => (pairing = true)}><Icon name="globe" size={15} />{t('remote.pair.open')}</button>
      <button class="btn btn-primary" onclick={() => create()}><Icon name="plus" size={15} stroke={2} />{t('localServers.create')}</button>
    {/snippet}
  </PageHeader>

  {#if hosts.length}
    <div class="hosts">
      {#each hosts as h (h.id)}
        <button class="stat-pill host" title={t('remote.host.open', { name: h.name })} onclick={() => (openHost = h.id)}>
          <Icon name="globe" size={14} /><span class="truncate">{h.name}</span>
          <span class="status-dot" class:ok={h.online} class:warn={!h.online}>{h.online ? t('remote.host.online') : t('remote.host.offline')}</span>
        </button>
      {/each}
    </div>
  {/if}

  {#if loaded && servers.length === 0}
    <EmptyState icon="servers" title={t('localServers.emptyTitle')} text={t('localServers.emptyText')}>
      {#snippet action()}<button class="btn btn-secondary" onclick={importServer}><Icon name="import" size={15} />{t('localServers.import.button')}</button>{/snippet}
    </EmptyState>
  {:else}
  <div class="grid scroll">
    {#each servers as s (s.id)}
      {@const phase = phaseOf(s)}
      {@const job = app.jobFor('server.start', s.id)}
      {@const address = localAddress(s)}
      <!-- svelte-ignore a11y_click_events_have_key_events, a11y_no_noninteractive_element_interactions -->
      <article class="server {phase}" onclick={(e) => cardClick(e, s)} animate:flip={{ duration: flipMs }} in:fadeOnly|global={{ duration: DUR.med }} out:pop={{ scale: 0.95, duration: DUR.med }}>
        <div class="cover" style:background-image={serverArt(s)}>
          <span class="cover-img">
            <ImageBox url={s.bannerUrl} width="100%" height="100%" radius={0} droppable aspect={16 / 9} outputWidth={1920}
              cropTitle={t('backdrop.cropTitle')} onchange={(b64) => setImage(s.id, true, b64)} />
          </span>
          {#if s.host}<span class="glass host-badge"><Icon name="globe" size={12} />{s.host.name}</span>{/if}
          <span class="icon">
            <ImageBox url={s.iconUrl} fallbackIcon="servers" width={64} radius={14} pixelated droppable outputWidth={64}
              cropTitle={t('localServers.icon')} onchange={(b64) => setImage(s.id, false, b64)} />
          </span>
        </div>

        <div class="body">
          <div class="head">
            <div class="col grow" style="gap: 2px; min-width: 0">
              <h2 class="truncate"><button class="title-link" onclick={() => open(s)}>{s.name}</button></h2>
              <span class="sub truncate">{softwareName[s.software]} {s.version}{#if s.modCount !== null}{' · '}{t('instances.mods', { count: s.modCount })}{/if}</span>
            </div>
            <span class="status {phase}"><span class="dot"></span>{phaseLabel(phase)}</span>
          </div>

          <div class="tiles">
            <button class="tile addr" onclick={() => copy(address)} title={t('localServers.copyAddress', { address })}>
              <span class="tile-head"><Icon name="globe" size={12} />{t('localServers.tiles.address')}<Icon name={copied === address ? 'check' : 'copy'} size={11} /></span>
              <span class="tile-value mono">{address}</span>
            </button>
            <div class="tile">
              <span class="tile-head"><Icon name="user" size={12} />{t('localServers.tiles.players')}</span>
              <span class="tile-value">{s.running ? `${s.onlinePlayers} / ${s.maxPlayers}` : `– / ${s.maxPlayers}`}</span>
            </div>
            <div class="tile">
              <span class="tile-head"><Icon name="memory" size={12} />{t('localServers.tiles.ramShort')}</span>
              <span class="tile-value">{s.running && s.memoryUsedMb ? `${megabytes(s.memoryUsedMb)} / ${megabytes(s.memoryMb)}` : megabytes(s.memoryMb)}</span>
              <div class="ram"><span style="width: {s.running && s.memoryUsedMb ? Math.min(100, (s.memoryUsedMb / s.memoryMb) * 100) : 0}%"></span></div>
            </div>
            <div class="tile">
              <span class="tile-head"><Icon name="clock" size={12} />{s.running || !s.totalUptimeSeconds ? t('localServers.tiles.uptime') : t('localServers.tiles.uptimeTotal')}</span>
              <span class="tile-value">{s.running ? uptime(s) : s.totalUptimeSeconds ? duration(s.totalUptimeSeconds) : '–'}</span>
            </div>
          </div>

          {#if job}
            <div class="progress">
              <span class="truncate">{job.status ? tr(job.status) : t('servers.starting')}</span>
              <div class="bar"><span style="width: {job.progress === null ? 30 : Math.max(3, job.progress * 100)}%" class:indeterminate={job.progress === null}></span></div>
            </div>
          {:else if phase === 'stopping'}
            <div class="progress stopping">
              <span class="truncate">{t('servers.stoppingHint')}</span>
              <div class="bar"><span style="width: 30%" class="indeterminate"></span></div>
            </div>
          {:else if s.publicAddress}
            <button class="addr-line" onclick={() => copy(s.publicAddress!)}><Icon name={copied === s.publicAddress ? 'check' : 'globe'} size={12} />{t('localServers.internet', { address: s.publicAddress })}</button>
          {:else if s.internetProblem}
            <span class="problem"><Icon name="warning" size={12} />{tr(s.internetProblem)}</span>
          {/if}
          {#if s.players.length}<div class="players">{#each s.players as p (p)}<span class="chip">{p}</span>{/each}</div>{/if}

          <div class="actions">
            <PowerButton server={s} />
            {#if phase === 'running' && s.software !== 'velocity'}
              <button class="btn btn-primary sm" onclick={() => joinServer(s)}><Icon name="play" size={12} />{t('common.join')}</button>
            {/if}
            <div class="grow"></div>
            <button class="icon-btn small" aria-label={t('localServers.logs', { name: s.name })} title={t('localServers.logsShort')} onclick={() => app.navigate({ page: 'console', id: `server:${s.id}` })}><Icon name="terminal" size={14} /></button>
            {#if !s.host}
              <button class="icon-btn small" aria-label={t('localServers.folder', { name: s.name })} title={t('common.openFolder')} onclick={() => call('shell.openFolder', { kind: 'server', id: s.id })}><Icon name="folder" size={14} /></button>
            {/if}
            <button class="icon-btn small trash" aria-label={t('localServers.delete', { name: s.name })} disabled={s.running} onclick={() => deleteServer(s, load)}><Icon name="trash" size={14} /></button>
          </div>
        </div>
      </article>
    {/each}
  </div>
  {/if}
</div>

{#if creating}
  <ServerDialog
    draft={importDraft}
    {hosts}
    hostId={createAt}
    onclose={() => {
      creating = false;
      importDraft = null;
    }}
    onsaved={load} />
{/if}
{#if pairing}
  <PairHostDialog onclose={() => (pairing = false)} onpaired={afterPairing} />
{/if}
{#if shownHost}
  <HostDialog host={shownHost} onclose={() => (openHost = null)} />
{/if}


<style>
  .hosts {
    flex-shrink: 0;
    display: flex;
    flex-wrap: wrap;
    gap: 10px;
  }
  .host {
    border: 0;
    cursor: pointer;
    transition: background-color var(--dur-fast) ease;
  }
  .host:hover {
    background: rgba(255, 255, 255, 0.09);
  }
  .host-badge {
    position: absolute;
    top: 10px;
    right: 10px;
    display: inline-flex;
    align-items: center;
    gap: 6px;
    pointer-events: none;
  }
  .scroll {
    flex-grow: 1;
    min-height: 0;
    overflow-y: auto;
    overflow-x: hidden;
    align-content: start;
  }
  .grid {
    display: grid;
    grid-template-columns: repeat(auto-fill, minmax(min(560px, 100%), 1fr));
    grid-auto-rows: max-content;
    gap: 14px;
  }
  .server {
    border-radius: 14px;
    background: var(--panel);
    box-shadow: 0 0 0 1px var(--line);
    overflow: hidden;
    display: flex;
    flex-direction: column;
    cursor: pointer;
    transition: background-color var(--dur-fast) ease, box-shadow var(--dur-fast) ease;
  }
  .server.running {
    box-shadow: 0 0 0 1px color-mix(in srgb, var(--green) 30%, transparent);
  }
  .server.stopping {
    box-shadow: 0 0 0 1px color-mix(in srgb, var(--yellow) 35%, transparent);
  }
  .server:hover {
    box-shadow: 0 0 0 1px var(--accent-ring);
  }
  .server:hover .title-link {
    color: var(--accent-text);
  }

  .cover {
    position: relative;
    flex-shrink: 0;
    height: 116px;
    margin-bottom: 26px;
    background-color: var(--panel-2);
    background-size: cover;
    background-position: center 60%;
  }
  .cover-img {
    position: absolute;
    inset: 0;
    width: 100%;
    height: 100%;
  }
  .icon {
    position: absolute;
    left: 18px;
    bottom: -26px;
    width: 64px;
    height: 64px;
    border-radius: 14px;
    overflow: hidden;
    background: var(--panel-3);
    color: var(--muted-2);
    display: flex;
    align-items: center;
    justify-content: center;
    box-shadow: 0 0 0 4px var(--panel), 0 8px 18px rgba(0, 0, 0, 0.35);
  }

  .body {
    flex-grow: 1;
    min-width: 0;
    padding: 0 18px 16px;
    display: flex;
    flex-direction: column;
    gap: 12px;
  }
  .grid .head {
    padding-left: 76px;
    margin-top: -22px;
  }
  .head {
    display: flex;
    align-items: center;
    gap: 12px;
    min-height: 44px;
  }
  h2 {
    font-family: var(--display);
    font-size: 24px;
    font-weight: 700;
    line-height: 1.1;
    letter-spacing: 0.01em;
    text-transform: uppercase;
    color: var(--text-strong);
  }
  .title-link {
    padding: 0;
    border: 0;
    background: none;
    color: inherit;
    font: inherit;
    letter-spacing: inherit;
    text-transform: inherit;
    cursor: pointer;
    transition: color var(--dur-fast) ease;
  }
  .sub {
    font-size: 12.5px;
    color: var(--muted-2);
  }
  .status {
    color: var(--muted);
    font-size: 12px;
    font-weight: 600;
    display: flex;
    align-items: center;
    gap: 6px;
    flex-shrink: 0;
  }
  .status .dot {
    width: 7px;
    height: 7px;
    border-radius: 50%;
    background: currentColor;
  }
  .status.running {
    color: var(--green);
  }
  .status.starting {
    color: var(--accent-text);
  }
  .status.stopping {
    color: var(--yellow);
  }
  .status.starting .dot,
  .status.stopping .dot {
    animation: axo-pulse 1s ease-in-out infinite;
  }

  .tiles {
    display: grid;
    grid-template-columns: minmax(0, 1.4fr) repeat(3, minmax(0, 1fr));
    gap: 8px;
  }
  .tile {
    min-height: 70px;
    padding: 11px 13px;
    border: 0;
    border-radius: 10px;
    background: var(--panel-2);
    box-shadow: inset 0 0 0 1px rgba(255, 255, 255, 0.04);
    color: var(--text);
    display: flex;
    flex-direction: column;
    justify-content: space-between;
    gap: 7px;
    text-align: left;
    min-width: 0;
  }
  .tile.addr {
    cursor: pointer;
    transition: background-color 0.12s ease;
  }
  .tile.addr:hover {
    background: #313131;
  }
  .tile-head {
    font-size: 11.5px;
    font-weight: 500;
    color: var(--muted-2);
    display: flex;
    align-items: center;
    gap: 6px;
    white-space: nowrap;
    overflow: hidden;
  }
  .tile.addr .tile-head :global(svg:last-child) {
    margin-left: auto;
    opacity: 0.7;
  }
  .tile-value {
    font-size: 15px;
    font-weight: 600;
    display: flex;
    align-items: center;
    gap: 6px;
    white-space: nowrap;
    overflow: hidden;
    text-overflow: ellipsis;
  }
  .mono {
    font-family: var(--mono);
    font-size: 13px;
  }
  .ram {
    height: 5px;
    border-radius: 3px;
    background: var(--line-2);
    overflow: hidden;
  }
  .ram span {
    display: block;
    height: 100%;
    background: var(--accent);
    transition: width 0.4s ease;
  }

  .progress {
    display: flex;
    flex-direction: column;
    gap: 6px;
    font-size: 12px;
    color: var(--accent-text);
  }
  .bar {
    height: 4px;
    border-radius: 2px;
    background: var(--line-2);
    overflow: hidden;
  }
  .bar span {
    display: block;
    height: 100%;
    background: var(--accent);
    transition: width 0.25s ease;
  }
  .bar span.indeterminate {
    animation: axo-indeterminate 1.2s ease-in-out infinite;
  }
  .progress.stopping {
    color: var(--yellow);
  }
  .progress.stopping .bar span {
    background: var(--yellow);
  }
  .addr-line {
    align-self: flex-start;
    padding: 0;
    border: 0;
    background: none;
    color: var(--green);
    font-size: 12px;
    display: flex;
    align-items: center;
    gap: 6px;
    cursor: pointer;
  }
  .problem {
    display: flex;
    align-items: center;
    gap: 6px;
    font-size: 12px;
    color: var(--yellow);
  }
  .players {
    display: flex;
    flex-wrap: wrap;
    gap: 6px;
  }
  .actions {
    margin-top: auto;
    display: flex;
    align-items: center;
    gap: 6px;
  }
  .icon-btn.small {
    width: 30px;
    height: 30px;
    color: var(--muted);
  }

</style>
