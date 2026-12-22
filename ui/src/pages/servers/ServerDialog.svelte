<script lang="ts">
  import { untrack } from 'svelte';
  import Dialog from '../../lib/components/Dialog.svelte';
  import Icon from '../../lib/components/Icon.svelte';
  import Select from '../../lib/components/Select.svelte';
  import Checkbox from '../../lib/components/Checkbox.svelte';
  import MemorySlider from '../../lib/components/MemorySlider.svelte';
  import { app } from '../../lib/stores/app.svelte';
  import { call } from '../../lib/bridge/bridge';
  import { t } from '../../lib/i18n';
  import { expand } from '../../lib/util/motion';
  import ImageBox from '../../lib/components/ImageBox.svelte';
  import PairHostSteps from './PairHostSteps.svelte';
  import HostFolderDialog from './HostFolderDialog.svelte';
  import type { RemoteHost, ServerImportDraft, ServerSoftware } from '../../lib/types';

  let {
    draft = null,
    hosts = [],
    onpaired,
    onclose,
    onsaved
  }: { draft?: ServerImportDraft | null; hosts?: RemoteHost[]; onpaired: (host: RemoteHost) => Promise<boolean>; onclose: () => void; onsaved: () => void } = $props();

  // Wo der Server laufen soll: auf diesem PC oder auf einem gekoppelten Rechner.
  const HERE = '';
  let place = $state(HERE);
  // Statt der Angaben zum Server stehen hier dann die Schritte, um einen weiteren Rechner zu koppeln.
  let pairing = $state(false);
  const places = $derived([{ id: HERE, name: t('remote.thisPc'), icon: 'home' }, ...hosts.filter((h) => h.online).map((h) => ({ id: h.id, name: h.name, icon: 'globe' }))]);
  const host = $derived(hosts.find((h) => h.id === place) ?? null);
  const at = $derived(host ? { host: host.id } : {});
  let folder = $state<string | null>(null);
  let picking = $state(false);
  const placeFolder = $derived(folder ?? host?.info?.defaultFolder ?? '');

  const seed = untrack(() => draft?.info);

  let name = $state(untrack(() => seed?.name ?? ''));
  let software = $state<ServerSoftware>(untrack(() => seed?.software ?? 'paper'));
  let version = $state<string | null>(untrack(() => seed?.version ?? null));
  let port = $state(untrack(() => seed?.port ?? 25565));
  let maxPlayers = $state(untrack(() => seed?.maxPlayers ?? 10));
  let memory = $state(4096);
  let eula = $state(untrack(() => seed?.eulaAccepted ?? false));
  let snapshots = $state(false);
  let versions = $state<{ version: string; stable: boolean }[]>([]);
  let busy = $state(false);

  type PendingImage = { base64: string | null; url: string | null };
  let icon = $state<PendingImage | undefined>(undefined);
  const iconSrc = $derived(icon?.url ?? null);
  const pending = (base64: string | null, url: string | null): PendingImage => ({ base64, url });

  const softwares: { id: ServerSoftware; name: string; text: string }[] = [
    { id: 'vanilla', name: 'Vanilla', text: 'localServers.software.vanilla' },
    { id: 'paper', name: 'Paper', text: 'localServers.software.paper' },
    { id: 'fabric', name: 'Fabric', text: 'localServers.software.fabric' },
    { id: 'velocity', name: 'Velocity', text: 'localServers.software.velocity' }
  ];

  async function loadVersions() {
    const wanted = software;
    versions = [];
    try {
      const list = await call<typeof versions>('localServers.versions', { ...at, software: wanted });
      if (wanted !== software) {
        return;
      }
      versions = list;
      if (!version || !versions.some((v) => v.version === version)) {
        version = versions.find((v) => v.stable)?.version ?? versions[0]?.version ?? null;
      }
    } catch (e) {
      app.error(e);
    }
  }

  // Jeder Rechner hat eigene Server, Ordner und Grenzen.
  $effect(() => {
    void place;
    untrack(async () => {
      folder = null;
      memory = Math.min(memory, host?.info ? Math.max(2048, Math.floor((host.info.memoryMb * 0.5) / 1024) * 1024) : memory);
      if (!seed) {
        port = await call<number>('localServers.nextPort', { ...at }).catch(() => 25565);
      }
    });
  });

  $effect(() => {
    void software;
    void place;
    untrack(loadVersions);
  });

  const shown = $derived(versions.filter((v) => snapshots || v.stable));
  const needsEula = $derived(software !== 'velocity');
  const portOk = $derived(port >= 1024 && port <= 65535);
  // Port, Spielerzahl und Ordner sind schon passend vorbelegt. Stimmt der Port nicht, bleibt der Bereich offen.
  let more = $state(false);
  const showMore = $derived(more || !portOk);
  const valid = $derived(name.trim().length > 0 && !!version && portOk && (!needsEula || eula));

  async function paired(added: RemoteHost) {
    const online = await onpaired(added);
    if (online && pairing) {
      place = added.id;
      pairing = false;
    }
    return online;
  }

  async function save() {
    busy = true;
    try {
      const saved = await call<{ id: string }>('localServers.save', { id: null, name: name.trim(), software, version, port, maxPlayers, memoryMb: memory, eulaAccepted: eula, importRef: draft?.folderRef ?? null, folder, ...at });
      if (icon) {
        await call('localServers.setImage', { id: saved.id, banner: false, base64: icon.base64 });
      }
      onsaved();
      onclose();
    } catch (e) {
      app.error(e);
    } finally {
      busy = false;
    }
  }
</script>

<Dialog
  title={draft ? t('localServers.import.dialogTitle') : t('localServers.createTitle')}
  subtitle={draft ? t('localServers.import.dialogHint') : ''} icon="servers" width={540} {onclose}>
  <div class="form">
  {#if seed}
    <p class="import-note">
      <Icon name="import" size={14} />
      <span>
        {t('localServers.import.found', { worlds: seed.worlds, plugins: seed.plugins, mods: seed.mods })}
        {#if !seed.version}<strong> {t('localServers.import.noVersion')}</strong>{/if}
      </span>
    </p>
  {/if}
  {#if !draft}
    <div class="label">
      <span>{t('remote.place')}</span>
      <div class="places" role="group" aria-label={t('remote.place')}>
        {#each places as p (p.id)}
          <button class="opt place" class:on={!pairing && place === p.id} aria-pressed={!pairing && place === p.id} onclick={() => {
            place = p.id;
            pairing = false;
          }}><Icon name={p.icon} size={14} /><span class="truncate">{p.name}</span></button>
        {/each}
        <button class="opt place add" class:on={pairing} aria-pressed={pairing} onclick={() => (pairing = true)}><Icon name="plus" size={14} />{t('remote.pair.open')}</button>
      </div>
    </div>
  {/if}
  {#if pairing}
    <PairHostSteps onpaired={paired} />
  {:else}
    <div class="head">
      <div title={t('localServers.iconHint')}>
        <ImageBox url={iconSrc} fallbackIcon="image" width={60} radius={12} pixelated dashed editable removable
          outputWidth={64} cropTitle={t('localServers.icon')} editLabel={t('localServers.chooseIcon')}
          onchange={(b64, url) => (icon = pending(b64, url))} />
      </div>
      <label class="label grow">
        <span>{t('servers.name')}</span>
        <span class="field"><input bind:value={name} maxlength="60" placeholder={t('localServers.namePlaceholder')} data-autofocus /></span>
      </label>
    </div>
    <div class="label">
      <span>{t('localServers.softwareLabel')}</span>
      <div class="softwares" role="radiogroup" aria-label={t('localServers.softwareLabel')}>
        {#each softwares as s (s.id)}
          <button class="opt" class:on={software === s.id} role="radio" aria-checked={software === s.id} title={t(s.text)} onclick={() => (software = s.id)}>{s.name}</button>
        {/each}
      </div>
      <span class="hint">{t(`localServers.software.${software}`)}</span>
    </div>
    <div class="label">
      <span>{t('localServers.version')}</span>
      <div class="version">
        <Select bind:value={version} label={t('localServers.version')} placeholder={t('common.loading')} options={shown.map((v) => ({ value: v.version, label: v.version, hint: v.stable ? undefined : 'Snapshot' }))} />
        {#if software !== 'velocity'}<Checkbox bind:checked={snapshots} label={t('versions.snapshots')} small />{/if}
      </div>
    </div>
    <div class="label">
      <span>{t('memory.label')}</span>
      <MemorySlider bind:value={memory} total={host?.info?.memoryMb} />
    </div>
    <div class="more">
      <button class="more-head" aria-expanded={showMore} onclick={() => (more = !showMore)}>
        <span class="chev" class:up={showMore}><Icon name="chevronDown" size={14} /></span>
        {t('localServers.more')}
        {#if !showMore}<span class="summary truncate">{t('localServers.moreSummary', { port, players: maxPlayers })}{host ? ` · ${placeFolder}` : ''}</span>{/if}
      </button>
      {#if showMore}
        <div class="more-body" transition:expand>
          <div class="two">
            <label class="label"><span>{t('localServers.port')}</span><span class="field" class:invalid={!portOk}><input type="number" min="1024" max="65535" bind:value={port} /></span></label>
            <label class="label"><span>{t('localServers.maxPlayersLabel')}</span><span class="field"><input type="number" min="1" max="500" bind:value={maxPlayers} /></span></label>
          </div>
          {#if host}
            <div class="label">
              <span>{t('remote.folder.label')}</span>
              <button class="field folder" onclick={() => (picking = true)} title={placeFolder}>
                <Icon name="folder" size={15} /><span class="mono truncate grow">{placeFolder}</span><span class="change">{t('remote.folder.change')}</span>
              </button>
            </div>
          {/if}
        </div>
      {/if}
    </div>
    {#if needsEula}
      <div class="row">
        <Checkbox bind:checked={eula} label={t('localServers.eula')} small />
        <button class="link" onclick={() => call('shell.openUrl', { url: 'https://aka.ms/MinecraftEULA' })}>{t('localServers.eulaRead')}</button>
      </div>
    {/if}
  {/if}
  </div>
  {#snippet footer()}
    <button class="btn btn-secondary" onclick={onclose}>{t('common.cancel')}</button>
    {#if !pairing}<button class="btn btn-primary" disabled={!valid || busy} onclick={save}>{t('localServers.create')}</button>{/if}
  {/snippet}
</Dialog>

{#if picking && host}
  <HostFolderDialog {host} path={placeFolder} onclose={() => (picking = false)} onpick={(path) => {
    folder = path;
    picking = false;
  }} />
{/if}

<style>
  .folder {
    width: 100%;
    border: 0;
    color: var(--text);
    font-size: 13px;
    text-align: left;
    cursor: pointer;
  }
  .folder :global(svg) {
    flex-shrink: 0;
    color: var(--muted);
  }
  .change {
    flex-shrink: 0;
    font-size: 12.5px;
    color: var(--accent-text);
  }
  .form {
    display: flex;
    flex-direction: column;
    gap: 18px;
  }
  .head {
    display: flex;
    align-items: flex-end;
    gap: 14px;
  }
  .import-note {
    padding: 10px 12px;
    border-radius: 10px;
    background: var(--accent-soft);
    color: var(--accent-text);
    font-size: 12.5px;
    line-height: 1.45;
    display: flex;
    gap: 8px;
  }
  .places {
    display: flex;
    flex-wrap: wrap;
    gap: 8px;
  }
  .softwares {
    display: grid;
    grid-template-columns: repeat(4, minmax(0, 1fr));
    gap: 8px;
  }
  .opt {
    height: 36px;
    padding: 0 12px;
    border: 0;
    border-radius: var(--radius-m);
    background: var(--panel-2);
    box-shadow: inset 0 0 0 1px var(--line-2);
    color: var(--text);
    font-size: 13px;
    font-weight: 600;
    cursor: pointer;
  }
  .opt:not(.on):hover {
    background: var(--hover);
  }
  .opt.on {
    background: var(--accent-soft);
    box-shadow: inset 0 0 0 1.5px var(--accent-ring);
  }
  .place {
    max-width: 100%;
    display: flex;
    align-items: center;
    gap: 8px;
  }
  .place :global(svg) {
    flex-shrink: 0;
  }
  .add:not(.on) {
    color: var(--muted);
  }
  .version {
    display: grid;
    grid-template-columns: 1fr auto;
    align-items: center;
    gap: 14px;
  }
  .more-head {
    width: 100%;
    padding: 0;
    border: 0;
    background: none;
    color: var(--text-2);
    font-size: 13px;
    font-weight: 600;
    cursor: pointer;
    display: flex;
    align-items: center;
    gap: 8px;
  }
  .chev {
    display: flex;
    color: var(--muted);
    transition: transform 0.15s ease;
  }
  .chev.up {
    transform: rotate(180deg);
  }
  .summary {
    margin-left: auto;
    font-size: 12.5px;
    font-weight: 400;
    color: var(--muted-2);
  }
  .more-body {
    padding-top: 12px;
    display: flex;
    flex-direction: column;
    gap: 14px;
  }
  .two {
    display: grid;
    grid-template-columns: 1fr 1fr;
    gap: 12px;
  }
  .link {
    padding: 0;
    border: 0;
    background: transparent;
    color: var(--accent-text);
    font-size: 12.5px;
    cursor: pointer;
  }
</style>
