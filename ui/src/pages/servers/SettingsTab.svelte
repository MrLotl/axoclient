<script lang="ts">
  import { onDestroy, onMount, untrack } from 'svelte';
  import { app } from '../../lib/stores/app.svelte';
  import { call } from '../../lib/bridge/bridge';
  import { t } from '../../lib/i18n';
  import Icon from '../../lib/components/Icon.svelte';
  import Toggle from '../../lib/components/Toggle.svelte';
  import Select from '../../lib/components/Select.svelte';
  import Checkbox from '../../lib/components/Checkbox.svelte';
  import MemorySlider from '../../lib/components/MemorySlider.svelte';
  import { expand } from '../../lib/util/motion';
  import { softwareName } from '../../lib/util/localServer';
  import type { RemoteHost, ServerSoftware, ServerView } from '../../lib/types';

  // Grunddaten des Servers, mit einer Speicherleiste. Die Spielregeln stehen im Reiter "server.properties".
  // Velocity hat diese Datei nicht, dort gehören Port und Spielerzahl hierher.
  let {
    server,
    dirty = $bindable(false),
    onsaved,
    onchanged
  }: { server: ServerView; dirty?: boolean; onsaved: () => Promise<void>; onchanged: () => void } = $props();

  const baseOf = (s: ServerView) => ({
    name: s.name,
    software: s.software,
    version: s.version as string | null,
    port: s.port as number | null,
    maxPlayers: s.maxPlayers as number | null,
    memoryMb: s.memoryMb,
    openToInternet: s.openToInternet
  });
  type Base = ReturnType<typeof baseOf>;

  let base = $state<Base>(untrack(() => baseOf(server)));
  let saving = $state(false);
  let snapshots = $state(false);
  let versions = $state<{ version: string; stable: boolean }[]>([]);

  const proxy = $derived(server.software === 'velocity');
  const changedBase = $derived.by(() => {
    const now = baseOf(server);
    return (Object.keys(now) as (keyof Base)[]).filter((k) => now[k] !== base[k]);
  });
  $effect(() => {
    dirty = changedBase.length > 0;
  });
  onDestroy(() => (dirty = false));

  const inRange = (v: unknown, min: number, max: number) => v !== '' && v != null && Number.isInteger(Number(v)) && Number(v) >= min && Number(v) <= max;
  const nameOk = $derived(base.name.trim().length > 0);
  const portOk = $derived(inRange(base.port, 1024, 65535));
  const maxPlayersOk = $derived(inRange(base.maxPlayers, 1, 500));

  const software = $derived(base.software);
  $effect(() => {
    void software;
    untrack(loadVersions);
  });

  async function loadVersions() {
    const wanted = base.software;
    versions = [];
    try {
      const list = await call<typeof versions>('localServers.versions', { software: wanted });
      if (wanted !== base.software) {
        return;
      }
      versions = list;
      // Nur nach einem Wechsel der Software eine passende Version vorschlagen, sonst bleibt die eingestellte stehen.
      if (wanted === server.software) {
        base.version = server.version;
      } else if (!list.some((v) => v.version === base.version)) {
        base.version = list.find((v) => v.stable)?.version ?? list[0]?.version ?? null;
      }
    } catch (e) {
      app.error(e);
    }
  }

  const versionOptions = $derived.by(() => {
    const list = versions
      .filter((v) => snapshots || v.stable || v.version === base.version)
      .map((v) => ({ value: v.version, label: v.version, hint: v.stable ? undefined : 'Snapshot' }));
    return base.version && !list.some((v) => v.value === base.version) ? [{ value: base.version, label: base.version, hint: undefined }, ...list] : list;
  });

  function reset() {
    base = baseOf(server);
  }

  async function save() {
    saving = true;
    // Der Name wirkt sofort, alles andere erst beim nächsten Start.
    const needsRestart = changedBase.some((k) => k !== 'name');
    try {
      await call('localServers.save', { id: server.id, ...base, name: base.name.trim(), eulaAccepted: server.eulaAccepted });
      await onsaved();
      base = baseOf(server);
      if (needsRestart) {
        onchanged();
      }
      app.toast(t('localServers.settings.saved'), 'success');
    } catch (e) {
      app.error(e);
    } finally {
      saving = false;
    }
  }

  // Wie viel Speicher es zu verteilen gibt, weiß nur der andere Rechner.
  let hostMemory = $state<number | undefined>(untrack(() => (server.host ? server.memoryMb : undefined)));
  onMount(async () => {
    if (server.host) {
      const hosts = await call<RemoteHost[]>('remoteHosts.list').catch(() => []);
      hostMemory = hosts.find((h) => h.id === server.host?.id)?.info?.memoryMb ?? hostMemory;
    }
  });

  const softwares = Object.keys(softwareName) as ServerSoftware[];
  const valid = $derived(nameOk && portOk && maxPlayersOk && !!base.version);
</script>

{#snippet head(title: string, text: string)}
  <header>
    <h2 class="panel-title">{title}</h2>
    <p class="panel-hint">{text}</p>
  </header>
{/snippet}

<div class="settings">
  <div class="scroll">
    <div class="layout">
      <section class="group">
        {@render head(t('localServers.settings.general'), t('localServers.settings.generalHint'))}
        <label class="item column">
          <span class="name">{t('servers.name')}</span>
          <span class="field" class:invalid={!nameOk}><input bind:value={base.name} maxlength="60" /></span>
        </label>
        <div class="item column">
          <span class="name">{t('localServers.softwareLabel')}</span>
          <div class="softwares" role="radiogroup" aria-label={t('localServers.softwareLabel')}>
            {#each softwares as s (s)}
              <button class="sw" class:on={base.software === s} role="radio" aria-checked={base.software === s} onclick={() => (base.software = s)}>
                <span class="name">{softwareName[s]}</span>
                <span class="desc">{t(`localServers.software.${s}`)}</span>
              </button>
            {/each}
          </div>
        </div>
        <div class="item">
          <div class="text">
            <span class="name">{t('localServers.version')}</span>
            {#if base.software !== 'velocity'}<Checkbox bind:checked={snapshots} label={t('versions.snapshots')} small />{/if}
          </div>
          <Select bind:value={base.version} label={t('localServers.version')} width="200px" placeholder={t('common.loading')} options={versionOptions} />
        </div>
        {#if base.software !== server.software || base.version !== server.version}
          <p class="note" transition:expand><Icon name="warning" size={14} />{t('localServers.settings.versionNote')}</p>
        {/if}
      </section>

      <div class="side" class:single={!proxy && !!server.host}>
        {#if proxy || !server.host}
        <section class="group">
          {@render head(t('localServers.settings.access'), t('localServers.settings.accessHint'))}
          {#if proxy}
            <label class="item">
              <span class="text">
                <span class="name">{t('localServers.port')}</span>
                <span class="desc">{t('localServers.settings.portHint')}</span>
              </span>
              <span class="field num" class:invalid={!portOk}><input type="number" min="1024" max="65535" bind:value={base.port} /></span>
            </label>
            <label class="item">
              <span class="text">
                <span class="name">{t('localServers.maxPlayersLabel')}</span>
                <span class="desc">{t('localServers.settings.maxPlayersHint')}</span>
              </span>
              <span class="field num" class:invalid={!maxPlayersOk}><input type="number" min="1" max="500" bind:value={base.maxPlayers} /></span>
            </label>
          {/if}
          {#if !server.host}
          <div class="item">
            <div class="text">
              <span class="name">{t('localServers.openToInternet')}</span>
              <span class="desc">{t('localServers.openToInternetHint')}</span>
            </div>
            <Toggle bind:checked={base.openToInternet} label={t('localServers.openToInternet')} />
          </div>
          {#if base.openToInternet}<p class="note" transition:expand><Icon name="shield" size={14} />{t('localServers.internetWarning')}</p>{/if}
          {/if}
        </section>
        {/if}

        <section class="group">
          {@render head(t('localServers.settings.performance'), server.host ? t('remote.performanceHint', { name: server.host.name }) : t('localServers.settings.performanceHint'))}
          <div class="item column">
            <span class="name">{t('memory.label')}</span>
            <MemorySlider bind:value={base.memoryMb} total={hostMemory} />
          </div>
        </section>
      </div>
    </div>
  </div>

  <div class="savebar" class:visible={dirty} inert={!dirty}>
    <span class="grow">{server.running ? t('localServers.settings.unsavedRunning') : t('instance.settings.unsaved')}</span>
    <button class="btn btn-secondary" disabled={saving} onclick={reset}>{t('common.cancel')}</button>
    <button class="btn btn-primary" disabled={saving || !valid} onclick={save}>{#if saving}<span class="spinner dark"></span>{/if}{t('common.save')}</button>
  </div>
</div>

<style>
  .settings {
    position: relative;
    flex-grow: 1;
    min-height: 0;
    overflow: hidden;
    display: flex;
    flex-direction: column;
  }
  .scroll {
    flex-grow: 1;
    min-height: 0;
    overflow-y: auto;
    padding-bottom: 76px;
  }
  .layout {
    display: grid;
    grid-template-columns: repeat(2, minmax(0, 1fr));
    gap: 16px;
  }
  @media (max-width: 1000px) {
    .layout {
      grid-template-columns: minmax(0, 1fr);
    }
  }
  .side {
    min-width: 0;
    display: flex;
    flex-direction: column;
    gap: 16px;
  }
  .group {
    min-width: 0;
    padding: 16px 20px 6px;
    border-radius: var(--radius-l);
    background: var(--glass);
    border: 1px solid var(--line);
    display: flex;
    flex-direction: column;
  }
  /* Die rechte Spalte endet genau auf Höhe der linken Karte, der Inhalt bleibt dabei mittig. */
  .side .group {
    flex-grow: 1;
  }
  .side .item {
    flex-grow: 1;
  }
  .side .item.column {
    justify-content: center;
  }
  .side.single .group,
  .side.single .item {
    flex-grow: 0;
  }
  header {
    padding-bottom: 6px;
    display: flex;
    flex-direction: column;
    gap: 4px;
  }
  .item {
    min-height: 60px;
    padding: 12px 0;
    border-top: 1px solid var(--line);
    display: flex;
    align-items: center;
    gap: 16px;
  }
  header + .item {
    border-top: 0;
  }
  .item.column {
    flex-direction: column;
    align-items: stretch;
    gap: 9px;
  }
  .text {
    flex-grow: 1;
    min-width: 0;
    display: flex;
    flex-direction: column;
    gap: 3px;
  }
  .name {
    font-size: 14px;
    font-weight: 600;
    color: var(--text);
  }
  .desc {
    font-size: 12.5px;
    line-height: 1.45;
    color: var(--muted-2);
  }
  .num {
    width: 96px;
    flex-shrink: 0;
  }
  .softwares {
    display: grid;
    grid-template-columns: repeat(2, minmax(0, 1fr));
    gap: 8px;
  }
  .sw {
    padding: 10px 12px;
    border: 0;
    border-radius: var(--radius-m);
    background: rgba(255, 255, 255, 0.03);
    box-shadow: inset 0 0 0 1px var(--line);
    text-align: left;
    cursor: pointer;
    display: flex;
    flex-direction: column;
    gap: 2px;
    transition: background-color var(--dur-fast) ease, box-shadow var(--dur-fast) ease;
  }
  .sw:not(.on):hover {
    background: rgba(255, 255, 255, 0.06);
  }
  .sw.on {
    background: var(--accent-soft);
    box-shadow: inset 0 0 0 1.5px var(--accent-ring);
  }
  .sw .desc {
    font-size: 12px;
  }
  .note {
    padding: 0 0 12px;
    font-size: 12.5px;
    line-height: 1.45;
    color: var(--yellow);
    display: flex;
    gap: 8px;
  }
  .note :global(svg) {
    flex-shrink: 0;
    margin-top: 2px;
  }
  .savebar {
    position: absolute;
    left: 0;
    right: 0;
    bottom: 0;
    z-index: 5;
    padding: 10px 12px 10px 18px;
    border-radius: var(--radius-l);
    background: var(--glass-strong);
    backdrop-filter: blur(14px);
    box-shadow: 0 16px 40px rgba(0, 0, 0, 0.45), inset 0 0 0 1px var(--line-2);
    font-size: 13px;
    display: flex;
    align-items: center;
    gap: 8px;
    transform: translateY(calc(100% + 24px));
    opacity: 0;
    transition: transform var(--dur-med) ease, opacity var(--dur-med) ease;
  }
  .savebar.visible {
    transform: none;
    opacity: 1;
  }
</style>
