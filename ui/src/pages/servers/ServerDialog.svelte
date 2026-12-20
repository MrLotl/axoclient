<script lang="ts">
  import { untrack } from 'svelte';
  import Dialog from '../../lib/components/Dialog.svelte';
  import Icon from '../../lib/components/Icon.svelte';
  import Select from '../../lib/components/Select.svelte';
  import Checkbox from '../../lib/components/Checkbox.svelte';
  import Toggle from '../../lib/components/Toggle.svelte';
  import MemorySlider from '../../lib/components/MemorySlider.svelte';
  import { app } from '../../lib/stores/app.svelte';
  import { call } from '../../lib/bridge/bridge';
  import { t } from '../../lib/i18n';
  import ImageBox from '../../lib/components/ImageBox.svelte';
  import HostFolderDialog from './HostFolderDialog.svelte';
  import type { RemoteHost, ServerImportDraft, ServerSoftware } from '../../lib/types';

  let {
    draft = null,
    hosts = [],
    hostId = null,
    onclose,
    onsaved
  }: { draft?: ServerImportDraft | null; hosts?: RemoteHost[]; hostId?: string | null; onclose: () => void; onsaved: () => void } = $props();

  // Wo der Server laufen soll: auf diesem PC oder auf einem gekoppelten Rechner.
  const HERE = '';
  let place = $state(untrack(() => hostId ?? HERE));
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
  let openToInternet = $state(false);
  let eula = $state(untrack(() => seed?.eulaAccepted ?? false));
  let snapshots = $state(false);
  let versions = $state<{ version: string; stable: boolean }[]>([]);
  let busy = $state(false);

  type PendingImage = { base64: string | null; url: string | null };
  let icon = $state<PendingImage | undefined>(undefined);
  let banner = $state<PendingImage | undefined>(undefined);
  const iconSrc = $derived(icon?.url ?? null);
  const bannerSrc = $derived(banner?.url ?? null);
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
  const valid = $derived(name.trim().length > 0 && !!version && port >= 1024 && port <= 65535 && (!needsEula || eula));

  async function save() {
    busy = true;
    try {
      const saved = await call<{ id: string }>('localServers.save', { id: null, name: name.trim(), software, version, port, maxPlayers, memoryMb: memory, openToInternet: !host && openToInternet, eulaAccepted: eula, importRef: draft?.folderRef ?? null, folder, ...at });
      if (icon) {
        await call('localServers.setImage', { id: saved.id, banner: false, base64: icon.base64 });
      }
      if (banner) {
        await call('localServers.setImage', { id: saved.id, banner: true, base64: banner.base64 });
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
  subtitle={draft ? t('localServers.import.dialogHint') : ''} icon="servers" width={860} {onclose}>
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
  {#if hosts.length && !draft}
    <div class="two">
      <div class="label">
        <span>{t('remote.place')}</span>
        <Select bind:value={place} label={t('remote.place')} options={[{ value: HERE, label: t('remote.thisPc') }, ...hosts.filter((h) => h.online).map((h) => ({ value: h.id, label: h.name, hint: h.address ?? undefined }))]} />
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
  <div class="head">
    <div class="label icon-col">
      <span>{t('localServers.icon')}</span>
      <div title={t('localServers.iconHint')}>
        <ImageBox url={iconSrc} fallbackIcon="image" width={144} radius={22} pixelated dashed editable removable
          outputWidth={64} cropTitle={t('localServers.icon')} editLabel={t('localServers.chooseIcon')}
          onchange={(b64, url) => (icon = pending(b64, url))} />
      </div>
    </div>
    <div class="head-main">
      <label class="label">
        <span>{t('servers.name')}</span>
        <span class="field"><input bind:value={name} maxlength="60" placeholder={t('localServers.namePlaceholder')} data-autofocus /></span>
      </label>
      <div class="label">
        <span>{t('backdrop.title')}</span>
        <ImageBox url={bannerSrc} placeholder={t('localServers.bannerHint')} width="100%" height={63} radius={12} dashed editable removable
          aspect={16 / 9} outputWidth={1920} cropTitle={t('backdrop.cropTitle')} editLabel={t('backdrop.change')}
          onchange={(b64, url) => (banner = pending(b64, url))} />
      </div>
    </div>
  </div>
  <div class="label">
    <span>{t('localServers.softwareLabel')}</span>
    <div class="softwares" role="radiogroup" aria-label={t('localServers.softwareLabel')}>
      {#each softwares as s (s.id)}
        <button class="sw" class:on={software === s.id} role="radio" aria-checked={software === s.id} onclick={() => (software = s.id)}>
          <span class="sw-name">{s.name}</span>
          <span class="sw-text">{t(s.text)}</span>
        </button>
      {/each}
    </div>
  </div>
  <div class="two">
    <div class="label">
      <span>{t('localServers.version')}</span>
      <Select bind:value={version} label={t('localServers.version')} placeholder={t('common.loading')} options={shown.map((v) => ({ value: v.version, label: v.version, hint: v.stable ? undefined : 'Snapshot' }))} />
      {#if software !== 'velocity'}<Checkbox bind:checked={snapshots} label={t('versions.snapshots')} small />{/if}
    </div>
    <div class="two inner">
      <label class="label"><span>{t('localServers.port')}</span><span class="field"><input type="number" min="1024" max="65535" bind:value={port} /></span></label>
      <label class="label"><span>{t('localServers.maxPlayersLabel')}</span><span class="field"><input type="number" min="1" max="500" bind:value={maxPlayers} /></span></label>
    </div>
  </div>
  <div class="label">
    <span>{t('memory.label')}</span>
    <MemorySlider bind:value={memory} total={host?.info?.memoryMb} />
  </div>
  {#if !host}
  <div class="internet">
    <div class="row" style="justify-content: space-between">
      <span class="col" style="gap: 3px">
        <span class="strong">{t('localServers.openToInternet')}</span>
        <span class="hint">{t('localServers.openToInternetHint')}</span>
      </span>
      <Toggle bind:checked={openToInternet} label={t('localServers.openToInternet')} />
    </div>
    {#if openToInternet}<p class="warn"><Icon name="shield" size={14} />{t('localServers.internetWarning')}</p>{/if}
  </div>
  {/if}
  {#if needsEula}
    <div class="row">
      <Checkbox bind:checked={eula} label={t('localServers.eula')} small />
      <button class="link" onclick={() => call('shell.openUrl', { url: 'https://aka.ms/MinecraftEULA' })}>{t('localServers.eulaRead')}</button>
    </div>
  {/if}
  </div>
  {#snippet footer()}
    <button class="btn btn-ghost" onclick={onclose}>{t('common.cancel')}</button>
    <button class="btn btn-grad" disabled={!valid || busy} onclick={save}>{t('localServers.create')}</button>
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
    gap: 22px;
  }
  .head {
    display: flex;
    gap: 20px;
  }
  .head .label > span:first-child {
    line-height: 16px;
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
  .icon-col {
    flex-shrink: 0;
  }
  .head-main {
    flex-grow: 1;
    min-width: 0;
    display: flex;
    flex-direction: column;
    gap: 16px;
  }
  .softwares {
    display: grid;
    grid-template-columns: repeat(4, minmax(0, 1fr));
    gap: 8px;
  }
  .sw {
    padding: 12px;
    border: 0;
    border-radius: 10px;
    background: var(--panel-2);
    box-shadow: inset 0 0 0 1px var(--line-2);
    display: flex;
    flex-direction: column;
    gap: 3px;
    text-align: left;
    cursor: pointer;
    color: var(--text);
  }
  .sw.on {
    background: var(--accent-soft);
    box-shadow: inset 0 0 0 1.5px var(--accent-ring);
  }
  .sw-name {
    font-size: 13.5px;
    font-weight: 600;
  }
  .sw-text {
    font-size: 12px;
    color: var(--muted-2);
    line-height: 1.4;
  }
  .two {
    display: grid;
    grid-template-columns: 1fr 1fr;
    gap: 12px;
  }
  .two.inner {
    gap: 10px;
  }
  .internet {
    padding: 12px 14px;
    border-radius: 10px;
    background: var(--panel-2);
    display: flex;
    flex-direction: column;
    gap: 10px;
  }
  .strong {
    font-size: 13.5px;
    font-weight: 600;
  }
  .warn {
    display: flex;
    gap: 8px;
    font-size: 12.5px;
    line-height: 1.45;
    color: var(--yellow);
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
