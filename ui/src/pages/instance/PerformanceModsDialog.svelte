<script lang="ts">
  import { onMount } from 'svelte';
  import Dialog from '../../lib/components/Dialog.svelte';
  import Icon from '../../lib/components/Icon.svelte';
  import Checkbox from '../../lib/components/Checkbox.svelte';
  import { app } from '../../lib/stores/app.svelte';
  import { call } from '../../lib/bridge/bridge';
  import { t, tr } from '../../lib/i18n';
  import type { PerformanceModOption, PerformanceModsPreview } from '../../lib/types';

  // Leistungspaket: bewährte Performance-Mods aus den großen Leistungs-Modpacks, passend zur Instanz geprüft
  let { instance, onclose }: { instance: { id: string }; onclose: () => void } = $props();

  const groups = ['core', 'extra', 'shaders'] as const;

  let preview = $state<PerformanceModsPreview | null>(null);
  let selected = $state<string[]>([]);
  let started = $state<string[] | null>(null);
  let result = $state<{ installed: string[]; failed: string[] } | null>(null);

  // Auch abgeschlossene Jobs bleiben kurz in der Liste: daran erkennen, wann es fertig ist
  const job = $derived(Object.values(app.jobs).find((j) => j.kind === 'performanceMods.install' && j.subject === instance.id));
  const running = $derived(job?.state === 'running');

  onMount(load);

  async function load() {
    try {
      preview = await call<PerformanceModsPreview>('performanceMods.preview', { id: instance.id });
      selected = preview.mods.filter((m) => m.group === 'core' && selectable(m)).map((m) => m.key);
    } catch (e) {
      app.error(e);
      onclose();
    }
  }

  // Fertig: neu laden und zeigen, was jetzt da ist
  $effect(() => {
    if (started && job && job.state !== 'running') {
      const chosen = started;
      started = null;
      finish(chosen, job.state === 'succeeded');
    }
  });

  async function finish(chosen: string[], succeeded: boolean) {
    const before = preview;
    await load();
    if (!succeeded || !before || !preview) return;
    const now = new Map(preview.mods.map((m) => [m.key, m]));
    const names = (keys: string[]) => keys.map((k) => now.get(k)?.name ?? k);
    result = {
      installed: names(chosen.filter((k) => now.get(k)?.state === 'installed')),
      failed: names(chosen.filter((k) => now.get(k)?.state !== 'installed'))
    };
  }

  function selectable(m: PerformanceModOption) {
    return m.state === 'available' || m.state === 'disabled';
  }

  function toggle(key: string, on: boolean) {
    selected = on ? [...selected, key] : selected.filter((k) => k !== key);
  }

  function setGroup(group: string, on: boolean) {
    const keys = (preview?.mods ?? []).filter((m) => m.group === group && selectable(m)).map((m) => m.key);
    selected = on ? [...new Set([...selected, ...keys])] : selected.filter((k) => !keys.includes(k));
  }

  async function install() {
    result = null;
    const keys = [...selected];
    try {
      await call('performanceMods.install', { id: instance.id, keys });
      started = keys;
    } catch (e) {
      app.error(e);
    }
  }

  function stateText(m: PerformanceModOption) {
    if (m.state === 'unavailable') return t('performanceMods.states.unavailable', { version: preview?.minecraftVersion ?? '' });
    if (m.state === 'conflict') return t('performanceMods.states.conflict', { name: m.conflict ?? '?' });
    return t(`performanceMods.states.${m.state}`);
  }

  const loaderName = $derived(preview ? t(`loader.${preview.loader}`) : '');
  const coreDone = $derived(!!preview && preview.mods.filter((m) => m.group === 'core').every((m) => !selectable(m)));
  const blocked = $derived(!preview || !preview.supported || preview.locked || running);
</script>

<Dialog title={t('performanceMods.title')} subtitle={t('performanceMods.subtitle')} icon="bolt" width={620} {onclose}>
  {#if !preview}
    <div class="row" style="justify-content: center; padding: 30px 0"><span class="spinner dark"></span></div>
  {:else if !preview.supported}
    <p class="note"><Icon name="info" size={14} />{t('performanceMods.unsupported')}</p>
  {:else}
    <p class="hint intro">{t('performanceMods.forVersion', { version: preview.minecraftVersion, loader: loaderName })}</p>
    {#if preview.locked}
      <p class="note"><Icon name="lock" size={14} />{t('performanceMods.locked')}</p>
    {/if}
    {#if result}
      <div class="result">
        <span class="ok-icon"><Icon name="check" size={16} stroke={2.2} /></span>
        <span class="col" style="gap: 2px">
          <strong>{result.installed.length === 1 ? t('performanceMods.doneOne') : t('performanceMods.done', { count: result.installed.length })}</strong>
          {#if result.failed.length}<span class="hint">{t('performanceMods.failed', { names: result.failed.join(', ') })}</span>{/if}
          <span class="hint">{t('performanceMods.tip')}</span>
        </span>
      </div>
    {:else if coreDone}
      <p class="note"><Icon name="check" size={14} />{t('performanceMods.allSet')}</p>
    {/if}

    {#each groups as group (group)}
      {@const mods = preview.mods.filter((m) => m.group === group)}
      {@const open = mods.filter(selectable)}
      {#if mods.length}
        <section class="group">
          <div class="group-head">
            <span class="col" style="gap: 2px">
              <h3>{t(`performanceMods.groups.${group}.name`)}</h3>
              <span class="hint">{t(`performanceMods.groups.${group}.text`)}</span>
            </span>
            {#if open.length > 1}
              {@const all = open.every((m) => selected.includes(m.key))}
              <button class="btn btn-flat sm" disabled={blocked} onclick={() => setGroup(group, !all)}>{all ? t('performanceMods.none') : t('performanceMods.all')}</button>
            {/if}
          </div>
          <div class="list">
            {#each mods as m (m.key)}
              <div class="item" class:off={!selectable(m)}>
                <Checkbox
                  checked={selectable(m) ? selected.includes(m.key) : m.state === 'installed'}
                  disabled={!selectable(m) || blocked}
                  label=""
                  onchange={(v) => toggle(m.key, v)} />
                {#if m.iconUrl}<img src={m.iconUrl} alt="" />{:else}<span class="blank"><Icon name="puzzle" size={14} /></span>{/if}
                <span class="col grow" style="min-width: 0; gap: 1px">
                  <span class="name truncate">{m.name}</span>
                  <span class="hint truncate">{t(`performanceMods.mods.${m.key}`)}</span>
                </span>
                {#if m.state !== 'available'}
                  <span class="state {m.state}">{stateText(m)}</span>
                {/if}
              </div>
            {/each}
          </div>
        </section>
      {/if}
    {/each}
  {/if}

  {#snippet footer()}
    {#if running && job?.status}
      <span class="hint status truncate"><span class="spinner dark"></span>{tr(job.status)}</span>
    {/if}
    <div class="grow"></div>
    <button class="btn btn-ghost" onclick={onclose}>{t('common.close')}</button>
    {#if preview?.supported}
      <button class="btn btn-grad" disabled={blocked || selected.length === 0} onclick={install}>
        {#if running}<span class="spinner"></span>{:else}<Icon name="bolt" size={14} />{/if}
        {selected.length === 0 ? t('performanceMods.nothingSelected') : selected.length === 1 ? t('performanceMods.installOne') : t('performanceMods.install', { count: selected.length })}
      </button>
    {/if}
  {/snippet}
</Dialog>

<style>
  .intro {
    margin: 0 0 12px;
  }
  .hint {
    font-size: 12.5px;
    color: var(--muted);
  }
  .note {
    display: flex;
    align-items: center;
    gap: 8px;
    margin: 0 0 12px;
    font-size: 13px;
    color: var(--text-2);
  }
  .result {
    display: flex;
    gap: 12px;
    padding: 12px 14px;
    margin-bottom: 14px;
    border-radius: var(--radius-l);
    background: var(--green-bg);
  }
  .ok-icon {
    color: var(--green);
    display: flex;
    padding-top: 1px;
  }
  .group + .group {
    margin-top: 18px;
  }
  .group-head {
    display: flex;
    align-items: flex-start;
    justify-content: space-between;
    gap: 12px;
    margin-bottom: 8px;
  }
  h3 {
    margin: 0;
    font-size: 13.5px;
    font-weight: 700;
    color: var(--text-strong);
  }
  .list {
    display: flex;
    flex-direction: column;
    gap: 4px;
  }
  .item {
    display: flex;
    align-items: center;
    gap: 10px;
    padding: 7px 10px;
    border-radius: var(--radius-m);
    background: var(--panel-2);
  }
  .item.off .name,
  .item.off img {
    opacity: 0.6;
  }
  .item img,
  .blank {
    width: 28px;
    height: 28px;
    flex-shrink: 0;
    border-radius: 6px;
  }
  .blank {
    display: flex;
    align-items: center;
    justify-content: center;
    background: var(--panel-3);
    color: var(--muted);
  }
  .name {
    font-size: 13px;
    font-weight: 600;
    color: var(--text-strong);
  }
  .state {
    flex-shrink: 0;
    padding: 2px 8px;
    border-radius: 5px;
    font-size: 11.5px;
    font-weight: 600;
    background: var(--panel-3);
    color: var(--muted);
  }
  .state.installed {
    background: var(--green-bg);
    color: var(--green);
  }
  .state.disabled {
    color: var(--yellow);
  }
  .state.conflict {
    background: var(--red-soft);
    color: var(--red);
  }
  .status {
    display: flex;
    align-items: center;
    gap: 8px;
    max-width: 280px;
  }
</style>
