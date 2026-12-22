<script lang="ts">
  import { untrack } from 'svelte';
  import { app } from '../../lib/stores/app.svelte';
  import { call } from '../../lib/bridge/bridge';
  import { t } from '../../lib/i18n';
  import Icon from '../../lib/components/Icon.svelte';
  import VersionPicker from '../../lib/components/VersionPicker.svelte';
  import MemorySlider from '../../lib/components/MemorySlider.svelte';
  import Toggle from '../../lib/components/Toggle.svelte';
  import Checkbox from '../../lib/components/Checkbox.svelte';
  import PerformancePanel from './PerformancePanel.svelte';
  import SnapshotsPanel from './SnapshotsPanel.svelte';
  import type { FileRef, InstanceDetails, LoaderType, ModLockLevel } from '../../lib/types';
  import { expand } from '../../lib/util/motion';
  import { num } from '../../lib/util/format';

  let { details, onsaved, onrefresh }: { details: InstanceDetails; onsaved: () => void; onrefresh?: () => void } = $props();

  const original = untrack(() => details.instance);
  const initialMemory = untrack(() => details.effectiveMemoryMb);
  const initialAxoMod = untrack(() => details.axoModSupported);
  let name = $state(original.name);
  let loader = $state<LoaderType>(original.loader.type);
  let minecraft = $state<string | null>(original.minecraft.version);
  let loaderVersion = $state<string | null>(original.loader.version);
  let ownMemory = $state(original.memoryMb !== null);
  let memory = $state(original.memoryMb ?? initialMemory);
  let javaArgs = $state(original.javaArgs);
  let axoMod = $state(original.axoMod && initialAxoMod);
  let syncSettings = $state(original.syncSettings ?? true);
  const axoSupported = $derived(
    minecraft === original.minecraft.version && loader === original.loader.type
      ? details.axoModSupported
      : !!minecraft && app.axoVersionsFor(loader).includes(minecraft)
  );
  $effect(() => {
    if (!axoSupported) {
      axoMod = false;
    }
  });
  let saving = $state(false);
  let adaptMods = $state(true);
  let backupWorlds = $state(true);
  const setupChanged = $derived(minecraft !== original.minecraft.version || loader !== original.loader.type);
  const canAdapt = $derived(loader !== 'vanilla' && original.loader.type !== 'vanilla' && (details.instance.modLock?.level ?? 'off') !== 'full');

  async function adapt() {
    try {
      const r = await call<{ updated: number; disabled: string[]; failed: number }>('instances.adaptMods', { id: original.id });
      if (r.updated === 0 && r.disabled.length === 0 && r.failed === 0) {
        app.toast(t('instance.settings.adaptNothing'), 'success');
        return;
      }
      app.toast(t('instance.settings.adaptDone', { updated: r.updated, disabled: r.disabled.length }), 'success');
      if (r.disabled.length > 0) {
        app.toast(t('instance.settings.adaptDisabledNames', { names: r.disabled.slice(0, 5).join(', ') + (r.disabled.length > 5 ? ' …' : '') }));
      }
      if (r.failed > 0) {
        app.toast(t('instance.settings.adaptFailed', { count: r.failed }), 'error');
      }
    } catch (e) {
      app.error(e);
    }
  }

  const dirty = $derived(
    name !== original.name ||
      loader !== original.loader.type ||
      minecraft !== original.minecraft.version ||
      (loader !== 'vanilla' && loaderVersion !== original.loader.version) ||
      ownMemory !== (original.memoryMb !== null) ||
      (ownMemory && memory !== original.memoryMb) ||
      javaArgs !== original.javaArgs ||
      axoMod !== (original.axoMod && details.axoModSupported) ||
      syncSettings !== (original.syncSettings ?? true)
  );

  async function save() {
    saving = true;
    const adaptAfter = setupChanged && canAdapt && adaptMods;
    try {
      if (setupChanged && backupWorlds && details.worlds > 0) {
        const count = await call<number>('worlds.backupAll', { id: original.id });
        if (count > 0) {
          app.toast(t('instance.settings.backedUp', { count }), 'success');
        }
      }
      await call('instances.update', {
        id: original.id,
        name,
        minecraft,
        loader,
        loaderVersion: loader === 'vanilla' ? null : loaderVersion,
        memoryMb: ownMemory ? memory : null,
        resetMemory: !ownMemory,
        javaArgs,
        bannerAuto: null,
        axoMod: axoSupported ? axoMod : original.axoMod,
        syncSettings
      });
      app.toast(t('instance.settings.saved'), 'success');
      onsaved();
    } catch (e) {
      app.error(e);
      return;
    } finally {
      saving = false;
    }
    if (adaptAfter) {
      void adapt();
    }
  }

  let lockLevel = $state<ModLockLevel>(original.modLock?.level ?? 'off');
  let lockBusy = $state(false);
  const lockLevels: ModLockLevel[] = ['off', 'pack', 'full'];

  async function setLock(level: ModLockLevel, adoptCurrent = false) {
    lockBusy = true;
    try {
      await call('instances.setModLock', { id: original.id, level, adoptCurrent });
      lockLevel = level;
      if (adoptCurrent) {
        app.toast(t('modLock.adopted'), 'success');
      }
      (onrefresh ?? onsaved)();
    } catch (e) {
      app.error(e);
    } finally {
      lockBusy = false;
    }
  }

  async function exportAs(format: 'mrpack' | 'backup') {
    try {
      const target = await call<FileRef | null>('dialog.saveFile', {
        purpose: format,
        name: `${original.name}.${format === 'mrpack' ? 'mrpack' : 'zip'}`
      });
      if (!target) {
        return;
      }
      await call('instances.export', { id: original.id, format, fileRef: target.id });
      app.toast(t('instance.settings.exportStarted', { file: target.name }), 'success');
    } catch (e) {
      app.error(e);
    }
  }

  function copy() {
    app.dialog = {
      kind: 'confirm',
      data: {
        title: t('instance.settings.copyTitle', { name: original.name }),
        text: t('instance.settings.copyText'),
        confirm: t('instance.settings.copy'),
        icon: 'copy',
        onconfirm: () => call('instances.copy', { id: original.id, name: t('instance.settings.copyName', { name: original.name }) }).catch((e) => app.error(e))
      }
    };
  }

  function remove() {
    app.dialog = {
      kind: 'confirm',
      data: {
        title: t('instance.settings.deleteTitle', { name: original.name }),
        text: t('instance.settings.deleteText'),
        confirm: t('instance.settings.delete'),
        danger: true,
        icon: 'trash',
        onconfirm: async () => {
          try {
            await call('instances.delete', { id: original.id });
            await app.refreshInstances();
            app.navigate({ page: 'instances' });
          } catch (e) {
            app.error(e);
          }
        }
      }
    };
  }
</script>

{#snippet groupHead(title: string, hint: string = '')}
  <header class="group-head">
    <h2>{title}</h2>
    {#if hint}<p>{hint}</p>{/if}
  </header>
{/snippet}

<div class="settings">
  <div class="scroll">
    <div class="layout">
      <div class="stack">
        <section class="group">
          {@render groupHead(t('instance.settings.general'), t('instance.settings.generalHint'))}
          <label class="item column">
            <span class="name">{t('instance.settings.name')}</span>
            <span class="field"><input bind:value={name} maxlength="60" /></span>
          </label>
          <div class="item column">
            <VersionPicker bind:loader bind:minecraft bind:loaderVersion />
          </div>
          {#if setupChanged}
            <div class="item column adapt" transition:expand>
              {#if details.worlds > 0}
                <Checkbox bind:checked={backupWorlds} label={t('instance.settings.backupWorlds', { count: details.worlds })} />
                {#if backupWorlds}<p class="note calm"><Icon name="info" size={14} />{t('instance.settings.backupWorldsHint')}</p>{/if}
              {/if}
              {#if canAdapt}
                <Checkbox bind:checked={adaptMods} label={t('instance.settings.adaptMods')} />
              {/if}
              <p class="note" class:calm={canAdapt && adaptMods}><Icon name={canAdapt && adaptMods ? 'info' : 'warning'} size={14} />{canAdapt && adaptMods ? t('instance.settings.adaptModsHint') : t('instance.settings.versionChangeNote')}</p>
            </div>
          {/if}
          <div class="item" class:off={!axoSupported}>
            <div class="text">
              <span class="name">{t('instance.settings.axoMod')}</span>
              <span class="desc">{axoSupported ? t('instance.settings.axoHint') : t('versions.axoUnsupported')}</span>
            </div>
            <Toggle bind:checked={axoMod} label={t('instance.settings.axoMod')} disabled={!axoSupported} />
          </div>
          {#if app.settings?.sync.enabled}
            <div class="item">
              <div class="text">
                <span class="name">{t('instance.settings.sync')}</span>
                <span class="desc">{t('instance.settings.syncHint')}</span>
              </div>
              <Toggle bind:checked={syncSettings} label={t('instance.settings.sync')} />
            </div>
          {/if}
        </section>
      </div>

      <div class="stack">
        <section class="group">
          {@render groupHead(t('instance.settings.performance'), t('instance.settings.performanceHint'))}
          <div class="item">
            <div class="text">
              <span class="name">{t('instance.settings.ownMemory')}</span>
              {#if !ownMemory}<span class="desc">{t('instance.settings.memoryDefault', { gb: num(details.effectiveMemoryMb / 1024) })}</span>{/if}
            </div>
            <Toggle bind:checked={ownMemory} label={t('instance.settings.ownMemory')} />
          </div>
          {#if ownMemory}
            <div class="item column slider" transition:expand><MemorySlider bind:value={memory} mods={details.summary.modCount} /></div>
          {/if}
          <label class="item column">
            <span class="text">
              <span class="name">{t('instance.settings.javaArgs')}</span>
              <span class="desc">{t('instance.settings.javaArgsHint')}</span>
            </span>
            <span class="field mono"><input bind:value={javaArgs} placeholder="-XX:+UseG1GC" spellcheck="false" /></span>
          </label>
        </section>

        <section class="group">
          {@render groupHead(t('modLock.title'), t('modLock.subtitle'))}
          <div class="locks" role="radiogroup" aria-label={t('modLock.title')}>
            {#each lockLevels as level (level)}
              <button class="lock-opt" class:on={lockLevel === level} role="radio" aria-checked={lockLevel === level} disabled={lockBusy} onclick={() => level !== lockLevel && setLock(level)}>
                <span class="lock-icon"><Icon name={level === 'off' ? 'puzzle' : level === 'pack' ? 'shield' : 'lock'} size={15} /></span>
                <span class="text">
                  <span class="name small">{t(`modLock.levels.${level}.name`)}</span>
                  <span class="desc">{t(`modLock.levels.${level}.text`)}</span>
                </span>
                <span class="radio" aria-hidden="true"></span>
              </button>
            {/each}
          </div>
          {#if lockLevel === 'pack'}
            <div class="item compact" transition:expand>
              <span class="desc grow">{t('modLock.packCount', { count: details.instance.modLock?.packMods.length ?? 0 })}</span>
              <button class="btn btn-secondary sm" disabled={lockBusy} onclick={() => setLock('pack', true)}>{t('modLock.adopt')}</button>
            </div>
          {/if}
          {#if lockLevel !== 'off'}<p class="desc foot" transition:expand>{t('modLock.shareNote')}</p>{/if}
        </section>
      </div>

      <section class="group wide">
        {@render groupHead(t('performance.title'), t('performance.subtitle'))}
        <div class="panel"><PerformancePanel instanceId={original.id} blocked={dirty} onapplied={onsaved} /></div>
      </section>

      <section class="group wide">
        {@render groupHead(t('instance.snapshots.title'), t('instance.snapshots.hint'))}
        <SnapshotsPanel instanceId={original.id} blocked={dirty} onrestored={onsaved} />
      </section>

      <section class="group wide">
        {@render groupHead(t('instance.settings.manage'), t('instance.settings.manageHint'))}
        <div class="item">
          <div class="text">
            <span class="name">{t('instance.settings.manageExport')}</span>
            <span class="desc">{t('instance.settings.manageExportHint')}</span>
          </div>
          <div class="actions">
            <button class="btn btn-secondary" onclick={() => exportAs('mrpack')}><Icon name="download" />{t('instance.settings.exportMrpack')}</button>
            <button class="btn btn-secondary" onclick={() => exportAs('backup')}><Icon name="archive" />{t('instance.settings.exportBackup')}</button>
          </div>
        </div>
        <div class="item">
          <div class="text">
            <span class="name">{t('instance.settings.manageInstance')}</span>
            <span class="desc">{t('instance.settings.manageInstanceHint')}</span>
          </div>
          <div class="actions">
            <button class="btn btn-secondary" onclick={() => (app.dialog = { kind: 'import', data: { target: { id: original.id, name: original.name, loader: original.loader.type, minecraftVersion: original.minecraft.version } } })}>
              <Icon name="import" />{t('transfer.button')}
            </button>
            <button class="btn btn-secondary" onclick={copy}><Icon name="copy" />{t('instance.settings.copy')}</button>
          </div>
        </div>
        <div class="item">
          <div class="text">
            <span class="name danger-text">{t('instance.settings.manageDanger')}</span>
            <span class="desc">{t('instance.settings.deleteHint')}</span>
          </div>
          <div class="actions">
            <button class="btn btn-danger outline" onclick={remove}><Icon name="trash" />{t('instance.settings.delete')}</button>
          </div>
        </div>
      </section>
    </div>
  </div>

  <div class="savebar" class:visible={dirty}>
    <span class="grow">{t('instance.settings.unsaved')}</span>
    <button class="btn btn-secondary" onclick={() => onsaved()}>{t('common.cancel')}</button>
    <button class="btn btn-primary" disabled={saving || !name.trim()} onclick={save}>{t('common.save')}</button>
  </div>
</div>

<style>
  .settings {
    position: relative;
    flex-grow: 1;
    min-height: 0;
    display: flex;
    flex-direction: column;
  }
  .scroll {
    flex-grow: 1;
    min-height: 0;
    overflow-y: auto;
    padding-bottom: 84px;
  }
  .layout {
    display: grid;
    grid-template-columns: minmax(0, 1fr) minmax(0, 1fr);
    gap: 16px;
    align-items: stretch;
  }
  .stack {
    min-width: 0;
    display: flex;
    flex-direction: column;
    gap: 16px;
  }
  .stack > .group:last-child {
    flex-grow: 1;
  }
  .wide {
    grid-column: 1 / -1;
  }
  @media (max-width: 1000px) {
    .layout {
      grid-template-columns: minmax(0, 1fr);
    }
  }
  .group {
    padding: 16px 20px 6px;
    border-radius: var(--radius-l);
    background: var(--glass);
    border: 1px solid var(--line);
    display: flex;
    flex-direction: column;
    min-width: 0;
  }
  .group-head {
    padding-bottom: 6px;
    display: flex;
    flex-direction: column;
    gap: 4px;
  }
  .group-head h2 {
    font-family: var(--display);
    font-size: 16px;
    font-weight: 700;
    line-height: 1.1;
    letter-spacing: 0.1em;
    text-transform: uppercase;
    color: var(--text-strong);
  }
  .group-head p {
    font-size: 12.5px;
    line-height: 1.45;
    color: var(--muted-2);
  }
  .item {
    min-height: 58px;
    padding: 12px 0;
    border-top: 1px solid var(--line);
    display: flex;
    align-items: center;
    gap: 16px;
  }
  .group-head + .item {
    border-top: 0;
  }
  .item.column {
    flex-direction: column;
    align-items: stretch;
    gap: 10px;
  }
  .item.compact {
    min-height: 44px;
    padding: 8px 0;
  }
  .item.slider {
    padding-top: 0;
    border-top: 0;
  }
  .item.off .name {
    color: var(--muted);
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
  .name.small {
    font-size: 13.5px;
  }
  .desc {
    font-size: 12.5px;
    color: var(--muted-2);
    line-height: 1.45;
  }
  .foot {
    padding: 4px 0 12px;
  }
  .danger-text {
    color: var(--red);
  }
  .actions {
    flex-shrink: 0;
    display: flex;
    flex-wrap: wrap;
    justify-content: flex-end;
    gap: 8px;
  }
  .btn-danger.outline {
    box-shadow: inset 0 0 0 1px color-mix(in srgb, var(--red) 40%, transparent);
  }
  .panel {
    padding: 6px 0 14px;
    display: flex;
    flex-direction: column;
    gap: 14px;
  }
  .mono input {
    font-family: var(--mono);
    font-size: 12.5px;
  }
  .note {
    display: flex;
    gap: 8px;
    font-size: 12.5px;
    line-height: 1.45;
    color: var(--yellow);
  }
  .note.calm {
    color: var(--muted);
  }
  .adapt {
    gap: 8px;
  }
  .locks {
    padding: 4px 0 14px;
    display: flex;
    flex-direction: column;
    gap: 8px;
  }
  .lock-opt {
    padding: 12px 14px;
    border: 0;
    border-radius: var(--radius-m);
    background: rgba(255, 255, 255, 0.03);
    box-shadow: inset 0 0 0 1px var(--line);
    color: var(--text);
    display: flex;
    align-items: center;
    gap: 12px;
    text-align: left;
    cursor: pointer;
    transition: background-color 0.15s ease, box-shadow 0.15s ease;
  }
  .lock-opt:not(.on):not(:disabled):hover {
    background: rgba(255, 255, 255, 0.06);
  }
  .lock-opt.on {
    background: var(--accent-soft);
    box-shadow: inset 0 0 0 1.5px var(--accent-ring);
  }
  .lock-icon {
    width: 32px;
    height: 32px;
    border-radius: var(--radius-s);
    background: rgba(255, 255, 255, 0.06);
    color: var(--muted);
    display: flex;
    align-items: center;
    justify-content: center;
    flex-shrink: 0;
  }
  .lock-opt.on .lock-icon {
    background: var(--accent-soft-strong);
    color: var(--accent-text);
  }
  .radio {
    width: 16px;
    height: 16px;
    border-radius: 50%;
    box-shadow: inset 0 0 0 1.5px var(--line-2);
    flex-shrink: 0;
    transition: box-shadow 0.15s ease;
  }
  .lock-opt.on .radio {
    box-shadow: inset 0 0 0 5px var(--accent-text);
  }
  .savebar {
    position: absolute;
    left: 0;
    right: 0;
    bottom: 8px;
    z-index: 5;
    padding: 12px 14px 12px 18px;
    border-radius: 12px;
    background: var(--panel-2);
    box-shadow: 0 12px 32px rgba(0, 0, 0, 0.45), inset 0 0 0 1px var(--accent-ring);
    display: flex;
    align-items: center;
    gap: 10px;
    font-size: 13px;
    color: var(--accent-text);
    transform: translateY(120%);
    opacity: 0;
    transition: transform 0.18s ease, opacity 0.18s ease;
    pointer-events: none;
  }
  .savebar.visible {
    transform: none;
    opacity: 1;
    pointer-events: auto;
  }
</style>
