<script lang="ts">
  import { onMount, untrack } from 'svelte';
  import { app } from '../../lib/stores/app.svelte';
  import { call } from '../../lib/bridge/bridge';
  import { t, tr } from '../../lib/i18n';
  import Icon from '../../lib/components/Icon.svelte';
  import Head from '../../lib/components/Head.svelte';
  import Segmented from '../../lib/components/Segmented.svelte';
  import Toggle from '../../lib/components/Toggle.svelte';
  import ServerConsole from './ServerConsole.svelte';
  import PerformancePanel from './PerformancePanel.svelte';
  import { duration, megabytes } from '../../lib/util/format';
  import { copyText } from '../../lib/util/clipboard';
  import { localAddress, softwareName } from '../../lib/util/localServer';
  import type { ServerSample, ServerView, TunnelView } from '../../lib/types';

  let { server, address: named, tunnel, ontunnel, onpublic, onname, onplayers, onsettings, oninvite }: { server: ServerView; address: string | null; tunnel: TunnelView | null; ontunnel: (enabled: boolean) => Promise<TunnelView>; onpublic: (enabled: boolean) => Promise<TunnelView>; onname: (() => void) | null; onplayers: () => void; onsettings: () => void; oninvite: () => void } = $props();

  let panel = $state<'console' | 'performance'>('console');
  let samples = $state<ServerSample[]>([]);

  async function loadSamples() {
    try {
      samples = await call<ServerSample[]>('localServers.performance', { id: server.id });
    } catch {
      // Beim nächsten Takt wieder, die Übersicht funktioniert auch ohne Verlauf.
    }
  }

  const session = $derived(server.startedAt);
  $effect(() => {
    void session;
    untrack(loadSamples);
  });
  onMount(() => {
    const timer = setInterval(() => server.running && loadSamples(), 10_000);
    return () => clearInterval(timer);
  });

  // Kleine Kurve der letzten Minuten in der RAM-Kachel.
  const spark = $derived.by(() => {
    const recent = samples.slice(-60).map((s) => s.memoryMb);
    if (!server.running || recent.length < 3) {
      return null;
    }
    const max = Math.max(server.memoryMb, ...recent);
    return recent.map((v, i) => `${((i / (recent.length - 1)) * 70 + 1).toFixed(1)},${(25 - (v / max) * 24).toFixed(1)}`).join(' ');
  });

  const proxy = $derived(server.software === 'velocity');
  const address = $derived(localAddress(server));
  const ram = $derived(server.running && server.memoryUsedMb ? Math.min(100, (server.memoryUsedMb / server.memoryMb) * 100) : 0);
  const uptime = $derived(server.startedAt ? duration((Date.now() - Date.parse(server.startedAt)) / 1000) : '–');

  // Der Schalter kippt beim Klick von selbst. Wer abbricht, soll ihn wieder so sehen, wie er wirklich steht.
  let resets = $state(0);

  async function share(enabled: boolean) {
    try {
      await ontunnel(enabled);
    } catch (e) {
      resets++;
      app.error(e);
    }
  }

  function toggleShare() {
    if (!tunnel?.address || tunnel.friends === 0) {
      share(!tunnel?.address);
      return;
    }
    resets++;
    app.dialog = {
      kind: 'confirm',
      data: { title: t('tunnel.offTitle'), text: t('tunnel.offText'), confirm: t('tunnel.offConfirm'), danger: true, icon: 'warning', onconfirm: () => share(false) }
    };
  }

  async function inviteOnly(only: boolean) {
    if (!only && !named) {
      // Ohne Namen findet niemand den Server. Der Dialog stellt beides zusammen ein.
      resets++;
      onname?.();
      return;
    }
    try {
      await onpublic(!only);
    } catch (e) {
      resets++;
      app.error(e);
    }
  }

  let copied = $state<string | null>(null);
  async function copy(value: string) {
    await copyText(value);
    copied = value;
    setTimeout(() => (copied = null), 1500);
  }
</script>

<div class="overview">
  <div class="stats">
    <button class="stat" onclick={() => copy(address)} title={t('localServers.copyAddress', { address })}>
      <span class="stat-head"><span class="stat-icon"><Icon name="globe" size={15} /></span>{t('localServers.tiles.address')}<span class="copy"><Icon name={copied === address ? 'check' : 'copy'} size={13} /></span></span>
      <span class="big mono truncate">{address}</span>
      <span class="small">{copied === address ? t('common.copied') : server.host ? t('remote.addressHint', { name: server.host.name }) : t('localServers.overview.addressHint')}</span>
    </button>
    {#if !proxy}
      <button class="stat" onclick={onplayers}>
        <span class="stat-head"><span class="stat-icon"><Icon name="party" size={15} /></span>{t('localServers.tiles.players')}</span>
        <span class="big">{server.running ? server.onlinePlayers : '–'}<span class="of">/ {server.maxPlayers}</span></span>
        <span class="small">{server.running ? t('localServers.overview.playersOnline') : t('localServers.overview.playersMax')}</span>
      </button>
    {/if}
    <button class="stat" title={t('localServers.performance.open')} onclick={() => (panel = 'performance')}>
      <span class="stat-head"><span class="stat-icon"><Icon name="memory" size={15} /></span>{t('localServers.tiles.ramShort')}{#if spark}<svg class="spark" width="72" height="26" aria-hidden="true"><polyline points={spark} /></svg>{/if}</span>
      <span class="big">{server.running && server.memoryUsedMb ? megabytes(server.memoryUsedMb) : '–'}<span class="of">/ {megabytes(server.memoryMb)}</span></span>
      <span class="bar" aria-hidden="true"><span class:hot={ram > 90} style="width: {ram}%"></span></span>
    </button>
    <div class="stat">
      <span class="stat-head"><span class="stat-icon"><Icon name="clock" size={15} /></span>{t('localServers.tiles.uptime')}</span>
      <span class="big">{uptime}</span>
      <span class="small">{server.totalUptimeSeconds ? t('localServers.overview.uptimeTotal', { value: duration(server.totalUptimeSeconds) }) : t('localServers.overview.uptimeNever')}</span>
    </div>
  </div>

  <div class="lower">
    {#snippet panelHead()}
      <Segmented bind:value={panel} label={t('localServers.performance.views')}
        options={[{ value: 'console', label: t('localServers.overview.console') }, { value: 'performance', label: t('localServers.performance.title') }]} />
    {/snippet}
    {#if panel === 'console'}
      <ServerConsole {server} head={panelHead} />
    {:else}
      <PerformancePanel {server} {samples} head={panelHead} />
    {/if}

    <div class="side">
      {#if !proxy}
        <section class="card players">
          <header class="panel-head">
            <h2 class="panel-title">{t('localServers.players.online')}</h2>
            <div class="end"><button class="btn btn-secondary sm" onclick={oninvite}><Icon name="addUser" size={13} />{t('localServers.invite.open')}</button><button class="btn btn-quiet sm" onclick={onplayers}>{t('localServers.overview.managePlayers')}</button></div>
          </header>
          {#if server.players.length}
            <ul>
              {#each server.players as name (name)}
                <li><Head size={24} /><span class="truncate">{name}</span></li>
              {/each}
            </ul>
          {:else}
            <p class="none">{server.running ? t('localServers.players.nobodyOnline') : t('localServers.overview.serverOff')}</p>
          {/if}
        </section>
      {/if}

      <section class="card">
        <header class="panel-head">
          <h2 class="panel-title">{t('localServers.overview.details')}</h2>
          <div class="end"><button class="btn btn-quiet sm" onclick={onsettings}>{t('localServers.overview.change')}</button></div>
        </header>
        <dl>
          <div><dt>{t('localServers.softwareLabel')}</dt><dd>{softwareName[server.software]}</dd></div>
          <div><dt>{t('localServers.version')}</dt><dd>{server.version}</dd></div>
          <div><dt>{t('localServers.port')}</dt><dd class="mono">{server.port}</dd></div>
          {#if named || onname}
            <div class="named">
              <dt>{t('serverNames.row')}</dt>
              <dd>{#if onname}<button class="btn btn-quiet sm" onclick={onname}>{named ? t('localServers.overview.change') : t('serverNames.choose')}</button>{/if}</dd>
              {#if named}<button class="link mono" title={t('localServers.copyAddress', { address: named })} onclick={() => copy(named)}><span class="truncate">{named}</span><Icon name={copied === named ? 'check' : 'copy'} size={12} /></button>{/if}
            </div>
          {/if}
          {#if tunnel && !proxy}
            <div class="tunnel">
              <dt>{t('tunnel.row')}</dt>
              <dd>
                {#if tunnel.supported}
                  {#key `${tunnel.address} ${resets}`}<Toggle checked={!!tunnel.address} label={t('tunnel.toggle')} onchange={toggleShare} />{/key}
                {:else}
                  {t('tunnel.missing')}
                {/if}
              </dd>
              <span class="state" class:ready={tunnel.address && tunnel.online}>
                {#if !tunnel.supported}
                  {t('tunnel.unsupported')}
                {:else if !tunnel.address}
                  {t('tunnel.off')}
                {:else if !server.running}
                  {t('tunnel.waiting')}
                {:else if !tunnel.online}
                  {t('tunnel.connecting')}
                {:else}
                  {tunnel.friends ? t('tunnel.connected', { count: tunnel.friends }) : t(tunnel.publicAddress && named ? 'tunnel.readyAll' : 'tunnel.ready')}
                {/if}
              </span>
            </div>
            {#if tunnel.address && tunnel.publicAddress !== undefined && (named || onname)}
              <div>
                <dt>{t('tunnel.inviteOnly')}</dt>
                <dd>{#key `${tunnel.publicAddress} ${resets}`}<Toggle checked={!tunnel.publicAddress} label={t('tunnel.inviteOnly')} onchange={inviteOnly} />{/key}</dd>
              </div>
            {/if}
          {/if}
          {#if server.host}
            <div><dt>{t('remote.label')}</dt><dd>{server.host.name}</dd></div>
          {:else}
          <div>
            <dt>{t('localServers.overview.internet')}</dt>
            <dd>
              {#if server.publicAddress}
                <button class="link mono" title={t('localServers.copyAddress', { address: server.publicAddress })} onclick={() => copy(server.publicAddress!)}>{server.publicAddress}<Icon name={copied === server.publicAddress ? 'check' : 'copy'} size={12} /></button>
              {:else}
                {server.openToInternet ? (server.running && !server.internetProblem ? t('localServers.overview.internetOpening') : t('localServers.overview.internetOn')) : t('localServers.overview.internetOff')}
              {/if}
            </dd>
          </div>
          {/if}
        </dl>
        {#if server.internetProblem}
          {#if tunnel?.address && tunnel.supported && !proxy}
            <p class="problem calm" title={tr(server.internetProblem)}><Icon name="info" size={14} />{t('tunnel.portNotNeeded')}</p>
          {:else}
            <p class="problem"><Icon name="warning" size={14} />{tr(server.internetProblem)}</p>
          {/if}
        {/if}
      </section>
    </div>
  </div>
</div>

<style>
  .overview {
    flex-grow: 1;
    min-height: 0;
    overflow-y: auto;
    display: flex;
    flex-direction: column;
    gap: 16px;
  }
  .stats {
    flex-shrink: 0;
    display: grid;
    grid-template-columns: repeat(auto-fit, minmax(200px, 1fr));
    gap: 16px;
  }
  .stat,
  .card {
    border-radius: var(--radius-l);
    background: var(--glass);
    border: 1px solid var(--line);
    min-width: 0;
  }
  .stat {
    padding: 15px 16px;
    color: var(--text);
    text-align: left;
    display: flex;
    flex-direction: column;
    gap: 8px;
    transition: background-color var(--dur-fast) ease, border-color var(--dur-fast) ease;
  }
  button.stat {
    cursor: pointer;
  }
  button.stat:hover {
    background: var(--glass-strong);
    border-color: var(--line-2);
  }
  .stat-head {
    display: flex;
    align-items: center;
    gap: 10px;
    font-size: 13px;
    color: var(--muted);
  }
  .stat-icon {
    width: 30px;
    height: 30px;
    border-radius: 8px;
    background: var(--accent-soft-strong);
    color: var(--accent-text);
    display: flex;
    align-items: center;
    justify-content: center;
  }
  .spark {
    margin-left: auto;
  }
  .spark polyline {
    fill: none;
    stroke: var(--accent-light);
    stroke-width: 2;
    stroke-linejoin: round;
    stroke-linecap: round;
  }
  .copy {
    margin-left: auto;
    display: flex;
    color: var(--muted-2);
  }
  .big {
    font-size: 24px;
    font-weight: 700;
    line-height: 30px;
    color: var(--text-strong);
    font-variant-numeric: tabular-nums;
  }
  .big.mono {
    font-size: 18px;
    font-weight: 500;
  }
  .of {
    margin-left: 6px;
    font-size: 15px;
    font-weight: 600;
    color: var(--muted-2);
  }
  .small {
    font-size: 12px;
    color: var(--muted-2);
  }
  .mono {
    font-family: var(--mono);
  }
  .bar {
    height: 6px;
    margin: 5px 0;
    border-radius: 3px;
    background: var(--line-2);
    overflow: hidden;
  }
  .bar span {
    display: block;
    height: 100%;
    border-radius: 3px;
    background: linear-gradient(90deg, var(--accent-from), var(--accent-to));
    transition: width 0.4s ease;
  }
  .bar .hot {
    background: var(--yellow);
  }
  .lower {
    flex: 1 0 320px;
    min-height: 0;
    display: grid;
    grid-template-columns: minmax(0, 1fr) 320px;
    gap: 16px;
  }
  .side {
    min-height: 0;
    display: flex;
    flex-direction: column;
    gap: 16px;
  }
  .players {
    flex: 1 1 120px;
    min-height: 120px;
    display: flex;
    flex-direction: column;
  }
  ul {
    flex-grow: 1;
    min-height: 0;
    overflow-y: auto;
    margin: 0;
    padding: 0 16px 12px;
    list-style: none;
  }
  li {
    height: 36px;
    font-size: 13.5px;
    font-weight: 600;
    display: flex;
    align-items: center;
    gap: 10px;
  }
  .none {
    margin: auto;
    padding: 0 16px 24px;
    font-size: 13px;
    color: var(--muted-2);
    text-align: center;
  }
  dl {
    margin: 0;
    padding: 0 16px 8px;
  }
  dl > div {
    min-height: 36px;
    border-top: 1px solid var(--line);
    font-size: 13px;
    display: flex;
    align-items: center;
    justify-content: space-between;
    gap: 12px;
  }
  dt {
    color: var(--muted-2);
  }
  dd {
    min-width: 0;
    margin: 0;
    font-weight: 600;
    color: var(--text);
  }
  dd.mono,
  .link.mono {
    font-size: 12px;
    font-weight: 500;
  }
  dl > .tunnel {
    flex-wrap: wrap;
    row-gap: 2px;
    padding: 9px 0;
  }
  .tunnel .state {
    flex-basis: 100%;
    font-size: 12px;
    line-height: 1.4;
    color: var(--muted-2);
  }
  .tunnel .ready {
    color: var(--green);
  }
  dl > .named {
    flex-wrap: wrap;
    row-gap: 0;
  }
  .named .btn {
    margin-right: -10px;
  }
  .named .link {
    flex-basis: 100%;
    padding-bottom: 10px;
  }
  .link {
    min-width: 0;
    padding: 0;
    border: 0;
    background: none;
    color: var(--green);
    cursor: pointer;
    display: flex;
    align-items: center;
    gap: 6px;
  }
  .problem {
    padding: 0 16px 14px;
    font-size: 12.5px;
    line-height: 1.45;
    color: var(--yellow);
    display: flex;
    gap: 8px;
  }
  .problem.calm {
    color: var(--muted);
  }
  .problem :global(svg) {
    flex-shrink: 0;
    margin-top: 2px;
  }
  @media (max-width: 1000px) {
    .lower {
      grid-template-columns: minmax(0, 1fr);
    }
  }
</style>
