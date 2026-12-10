<script lang="ts">
  import { tick } from 'svelte';
  import { call } from '../lib/bridge/bridge';
  import DropZone from '../lib/components/DropZone.svelte';
  import Icon from '../lib/components/Icon.svelte';
  import Select from '../lib/components/Select.svelte';
  import { t } from '../lib/i18n';
  import { app } from '../lib/stores/app.svelte';
  import type { AccountView, FileRef, Instance, LoaderType } from '../lib/types';
  import { isImportArchive, uploadImportDrop } from '../lib/util/importDrop';

  type FirstInstance = Pick<Instance, 'id' | 'name'>;
  type Version = { id: string; type: string };

  let step = $state<'choose' | 'create' | 'ready'>('choose');
  let name = $state(t('welcome.firstInstance'));
  let versions = $state<Version[]>([]);
  let minecraft = $state<string | null>(null);
  let loader = $state<LoaderType | null>('vanilla');
  let first = $state<FirstInstance | null>(null);
  let loadingVersions = $state(false);
  let busy = $state(false);
  let dropping = $state(false);
  let nameInput: HTMLInputElement | undefined = $state();
  let createButton: HTMLButtonElement | undefined = $state();
  let devName = $state('');

  const loaders: LoaderType[] = ['vanilla', 'fabric', 'forge', 'neoforge', 'quilt'];
  const versionOptions = $derived(versions.map((version, index) => ({
    value: version.id,
    label: index === 0 ? t('welcome.stableVersion', { version: version.id }) : version.id
  })));

  async function loadVersions() {
    if (loadingVersions || versions.length) {
      return;
    }
    loadingVersions = true;
    try {
      const available = await call<Version[]>('versions.list', { snapshots: false, old: false });
      versions = available.filter((version) => version.type === 'release');
      minecraft = versions[0]?.id ?? null;
    } catch (e) {
      app.error(e);
    } finally {
      loadingVersions = false;
    }
  }

  async function showCreate() {
    step = 'create';
    await tick();
    nameInput?.focus();
    await loadVersions();
  }

  async function back() {
    step = 'choose';
    await tick();
    createButton?.focus();
  }

  async function remember(instance: FirstInstance) {
    first = instance;
    step = 'ready';
    try {
      await app.completeSetup();
    } catch (e) {
      app.error(e);
    }
  }

  async function create(event: SubmitEvent) {
    event.preventDefault();
    if (busy || !minecraft || !name.trim()) {
      return;
    }
    busy = true;
    try {
      const instance = await call<Instance>('instances.create', {
        name: name.trim(), minecraft, loader, loaderVersion: null, memoryMb: null, iconRef: null
      });
      await app.refreshInstances();
      await remember(instance);
    } catch (e) {
      app.error(e);
    } finally {
      busy = false;
    }
  }

  function openImport(file?: FileRef) {
    app.dialog = { kind: 'import', data: { file, onimported: remember } };
  }

  async function drop(files: File[], directories: FileSystemDirectoryEntry[]) {
    if (dropping || app.dialog) {
      return;
    }
    dropping = true;
    try {
      openImport(await uploadImportDrop(files, directories));
    } catch (e) {
      app.error(e);
    } finally {
      dropping = false;
    }
  }

  async function enter(play = false) {
    if (busy) {
      return;
    }
    busy = true;
    try {
      await app.completeSetup();
      app.route = first ? { page: 'instance', id: first.id } : { page: 'instances' };
      if (play && first) {
        await app.launch(first.id);
      }
    } catch (e) {
      app.error(e);
    } finally {
      busy = false;
    }
  }

  async function devLogin() {
    if (busy || devName.trim().length < 3) {
      return;
    }
    busy = true;
    try {
      const result = await call<{ accounts: AccountView[] }>('accounts.login', { type: 'dev', devName: devName.trim() });
      app.accounts = result.accounts;
      app.refreshSocial();
    } catch (e) {
      app.error(e);
    } finally {
      busy = false;
    }
  }
</script>

<main class="welcome">
  {#if step === 'choose'}
    <section class="choice-screen" aria-labelledby="welcome-title">
      <img class="logo" src="/img/logo.svg" alt="" width="68" height="68" />
      <h1 id="welcome-title">{t('welcome.title')} <span>AxoClient</span></h1>
      <p class="lead">{t('welcome.chooseLead')}</p>
      <div class="choices">
        <button class="choice primary" bind:this={createButton} disabled={dropping || busy} onclick={showCreate}>
          <span class="choice-top"><span class="choice-icon"><Icon name="instances" size={19} /></span><Icon name="arrowRight" size={17} /></span>
          <strong>{t('welcome.createTitle')}</strong>
          <span class="hint">{t('welcome.createText')}</span>
        </button>
        <button class="choice" disabled={dropping || busy} onclick={() => openImport()}>
          <span class="choice-top"><span class="choice-icon"><Icon name="import" size={19} /></span><Icon name="arrowRight" size={17} /></span>
          <strong>{t('welcome.importTitle')}</strong>
          <span class="hint">{t('welcome.importText')}</span>
        </button>
      </div>
      <div class="drop-area">
        <DropZone accept={isImportArchive} directories disabled={dropping || busy || !!app.dialog} padding={12} ondrop={drop}>
          <span class="drop-hint" aria-live="polite">
            {#if dropping}<span class="spinner dark"></span>{:else}<Icon name="upload" size={15} />{/if}
            {t(dropping ? 'welcome.preparingImport' : 'welcome.dropHint')}
          </span>
        </DropZone>
      </div>
      {#if !app.activeAccount}<p class="fine">{t('welcome.loginAtPlay')}</p>{/if}
      {#if app.instances.length}
        <button class="btn btn-flat sm" disabled={busy || dropping} onclick={() => enter()}>{t('welcome.toInstances')}</button>
      {/if}
    </section>
  {:else if step === 'create'}
    <section class="detail" aria-labelledby="welcome-create">
      <button class="btn btn-flat back" disabled={busy} onclick={back}><Icon name="chevronLeft" size={15} />{t('common.back')}</button>
      <h2 id="welcome-create">{t('welcome.createTitle')}</h2>
      <form class="card" onsubmit={create}>
        <label class="col" for="first-instance-name">
          <span>{t('create.name')}</span>
          <input class="field" id="first-instance-name" bind:this={nameInput} bind:value={name} maxlength="64" required disabled={busy} />
        </label>
        <div class="fields">
          <div class="col">
            <span>{t('versions.minecraft')}</span>
            <Select bind:value={minecraft} options={versionOptions} label={t('versions.minecraft')}
              disabled={busy || !versions.length} placeholder={t(loadingVersions ? 'common.loading' : 'welcome.noVersions')} />
          </div>
          <div class="col">
            <span>{t('versions.loader')}</span>
            <Select bind:value={loader} options={loaders.map((value) => ({ value, label: t(`loader.${value}`) }))}
              label={t('versions.loader')} disabled={busy} />
          </div>
        </div>
        {#if !loadingVersions && !versions.length}
          <button type="button" class="btn btn-second" onclick={loadVersions}>{t('common.retry')}</button>
        {:else}
          <button type="submit" class="btn btn-grad" disabled={busy || !minecraft || !name.trim()}>
            {#if busy}<span class="spinner"></span>{/if}{t('create.create')}<Icon name="arrowRight" size={15} />
          </button>
        {/if}
      </form>
    </section>
  {:else if first}
    <section class="choice-screen ready" aria-labelledby="welcome-ready">
      <span class="choice-icon done-icon"><Icon name="check" size={23} /></span>
      <h2 id="welcome-ready" aria-live="polite">{t('create.created', { name: first.name })}</h2>
      {#if !app.activeAccount}<p class="lead">{t('welcome.loginAtPlay')}</p>{/if}
      <div class="ready-actions">
        <button class="btn btn-second lg" disabled={busy} onclick={() => enter()}>{t('create.openInstance')}</button>
        <button class="btn btn-grad lg" disabled={busy} onclick={() => enter(true)}><Icon name="play" size={14} />{t('common.play')}</button>
      </div>
      {#if app.devAuth && !app.activeAccount}
        <div class="ready-actions">
          <input class="field" bind:value={devName} aria-label={t('welcome.devName')} placeholder={t('welcome.devName')} maxlength="16" disabled={busy} />
          <button class="btn btn-flat" disabled={busy || devName.trim().length < 3} onclick={devLogin}>{t('welcome.devLogin')}</button>
        </div>
      {/if}
    </section>
  {/if}
</main>

<style>
  .welcome {
    position: relative;
    flex-grow: 1;
    overflow: auto;
    display: grid;
    place-items: center;
    padding: 28px clamp(16px, 5vw, 48px);
  }
  .choice-screen, .detail { width: min(100%, 692px); display: grid; gap: 12px; }
  .choice-screen { justify-items: center; text-align: center; }
  .logo { margin-bottom: 2px; }
  h1, h2 { font-family: var(--display); text-transform: uppercase; line-height: 1; overflow-wrap: anywhere; }
  h1 { font-size: clamp(36px, 7vw, 68px); }
  h1 span { color: var(--accent-text); }
  h2 { font-size: clamp(28px, 5vw, 46px); }
  .lead { color: var(--muted); font-size: 15px; }
  .fine { color: var(--muted); font-size: 13px; }
  .choices { display: grid; width: 100%; gap: 12px; grid-template-columns: repeat(2, minmax(0, 1fr)); margin-top: 12px; }
  .choice {
    display: grid; align-content: start; text-align: left; gap: 7px; padding: 18px 20px;
    border-radius: var(--radius-xl); border: 1px solid var(--line-2);
    background: var(--panel); color: var(--text-strong); cursor: pointer;
  }
  .choice.primary { border-color: var(--accent-ring); background: color-mix(in srgb, var(--panel), var(--accent-from) 10%); }
  .choice:hover:not(:disabled) { background: var(--panel-3); border-color: var(--accent-text); }
  .choice:disabled { opacity: 0.6; cursor: default; }
  .choice-top { display: flex; justify-content: space-between; align-items: center; color: var(--accent-text); }
  .choice-icon { display: grid; place-items: center; width: 38px; height: 38px; border-radius: 8px; background: var(--accent-soft); color: var(--accent-text); }
  .choice strong { font-size: 19px; }
  .choice .hint { font-size: 14px; color: var(--muted); }
  .drop-area { width: 100%; background: var(--glass); border-radius: 12px; }
  .drop-hint { display: inline-flex; gap: 8px; align-items: center; }
  .detail { width: min(100%, 470px); }
  .back, .card button { justify-self: start; }
  .card {
    display: grid; gap: 14px; padding: 18px; border-radius: var(--radius-xl);
    background: var(--panel); border: 1px solid var(--line-2);
  }
  .card .col { gap: 5px; }
  .fields { display: grid; grid-template-columns: minmax(0, 1.65fr) minmax(0, 1fr); gap: 12px; }
  input.field { padding-inline: 10px; }
  .done-icon { background: var(--green-bg); color: var(--green); }
  .ready-actions { display: flex; justify-content: center; flex-wrap: wrap; gap: 10px; margin-top: 6px; }
  @media (max-width: 580px) {
    .choices { grid-template-columns: 1fr; }
    .choice { padding: 12px 15px; }
  }
</style>
