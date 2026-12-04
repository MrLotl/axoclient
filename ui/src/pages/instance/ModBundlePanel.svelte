<script lang="ts">
  import { onMount } from 'svelte';
  import Icon from '../../lib/components/Icon.svelte';
  import Checkbox from '../../lib/components/Checkbox.svelte';
  import { app } from '../../lib/stores/app.svelte';
  import { call } from '../../lib/bridge/bridge';
  import { t, tr } from '../../lib/i18n';
  import type { BundleModOption, ModBundleId, ModBundlePreview } from '../../lib/types';

  // Mod-Bündel (Leistung oder Empfohlen): nur Client-Mods, passend zur Instanz geprüft, mit einem Klick installiert
  // Steht als eigener Tab im Mods-Tab der Instanz und als Fenster im Leistungsbereich
  let { instance, bundle, fill = false, onfailed = undefined }: { instance: { id: string }; bundle: ModBundleId; fill?: boolean; onfailed?: () => void } = $props();

  const groupsOf: Record<ModBundleId, string[]> = {
    performance: ['core', 'extra'],
    recommended: ['comfort', 'looks', 'distance', 'tools']
  };
  const groups = $derived(groupsOf[bundle]);
  const base = $derived(`modBundles.${bundle}`);

  let preview = $state<ModBundlePreview | null>(null);
  let selected = $state<string[]>([]);
  let started = $state<string[] | null>(null);
  let result = $state<{ installed: string[]; failed: string[] } | null>(null);

  // Auch abgeschlossene Jobs bleiben kurz in der Liste: daran erkennen, wann es fertig ist
  const job = $derived(Object.values(app.jobs).find((j) => j.kind === 'modBundles.install' && j.subject === instance.id));
  const running = $derived(job?.state === 'running');

  onMount(load);

  async function load() {
    try {
      preview = await call<ModBundlePreview>('modBundles.preview', { id: instance.id, bundle });
      selected = [];
      for (const m of preview.mods) if (m.preselected && selectable(m)) select(m.key, true);
    } catch (e) {
      app.error(e);
      onfailed?.();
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
    await load();
    if (!succeeded || !preview) return;
    const now = new Map(preview.mods.map((m) => [m.key, m]));
    const names = (keys: string[]) => keys.map((k) => now.get(k)?.name ?? k);
    result = {
      installed: names(chosen.filter((k) => now.get(k)?.state === 'installed')),
      failed: names(chosen.filter((k) => now.get(k)?.state !== 'installed'))
    };
  }

  function selectable(m: BundleModOption) {
    return m.state === 'available' || m.state === 'disabled';
  }

  /** Beim Anhaken fliegt heraus, was sich mit dieser Mod nicht verträgt (z. B. Voxy bei Distant Horizons) */
  function select(key: string, on: boolean) {
    const option = preview?.mods.find((m) => m.key === key);
    selected = on ? [...selected.filter((k) => !option?.excludes.includes(k)), key] : selected.filter((k) => k !== key);
  }

  function setGroup(group: string, on: boolean) {
    for (const m of (preview?.mods ?? []).filter((m) => m.group === group && selectable(m))) {
      // Von zwei Mods, die sich ausschließen, nur die erste
      if (on && m.excludes.some((k) => selected.includes(k))) continue;
      select(m.key, on);
    }
  }

  async function install() {
    result = null;
    const keys = [...selected];
    try {
      await call('modBundles.install', { id: instance.id, bundle, keys });
      started = keys;
    } catch (e) {
      app.error(e);
    }
  }

  function stateText(m: BundleModOption) {
    if (m.state === 'unavailable') return t('modBundles.states.unavailable', { version: preview?.minecraftVersion ?? '' });
    if (m.state === 'conflict') return t('modBundles.states.conflict', { name: m.conflict ?? '?' });
    return t(`modBundles.states.${m.state}`);
  }

  /** Andere Mod im Bündel, die gerade gewählt ist und diese ausschließt */
  function excludedBy(m: BundleModOption) {
    const other = m.excludes.find((k) => selected.includes(k));
    return other ? preview?.mods.find((x) => x.key === other) : undefined;
  }

  const loaderName = $derived(preview ? t(`loader.${preview.loader}`) : '');
  const nothingLeft = $derived(!!preview && preview.mods.filter((m) => m.preselected).every((m) => !selectable(m)));
  const blocked = $derived(!preview || !preview.supported || preview.locked || running);
</script>

<div class="panel" class:fill>
  <div class="scroll">
    {#if !preview}
      <div class="row" style="justify-content: center; padding: 30px 0"><span class="spinner dark"></span></div>
    {:else if !preview.supported}
      <p class="note"><Icon name="info" size={14} />{t('modBundles.unsupported')}</p>
    {:else}
      <p class="hint intro">{t('modBundles.clientOnly')} {t('modBundles.forVersion', { version: preview.minecraftVersion, loader: loaderName })}</p>
      {#if preview.locked}
        <p class="note"><Icon name="lock" size={14} />{t('modBundles.locked')}</p>
      {/if}
      {#if result}
        <div class="result">
          <span class="ok-icon"><Icon name="check" size={16} stroke={2.2} /></span>
          <span class="col" style="gap: 2px">
            <strong>{result.installed.length === 1 ? t('modBundles.doneOne') : t('modBundles.done', { count: result.installed.length })}</strong>
            {#if result.failed.length}<span class="hint">{t('modBundles.failed', { names: result.failed.join(', ') })}</span>{/if}
            <span class="hint">{t(`${base}.tip`)}</span>
          </span>
        </div>
      {:else if nothingLeft}
        <p class="note"><Icon name="check" size={14} />{t('modBundles.allSet')}</p>
      {/if}
  
      {#each groups as group (group)}
        {@const mods = preview.mods.filter((m) => m.group === group)}
        {@const open = mods.filter(selectable)}
        {#if mods.length}
          <section class="group">
            <div class="group-head">
              <span class="col" style="gap: 2px">
                <h3>{t(`${base}.groups.${group}.name`)}</h3>
                <span class="hint">{t(`${base}.groups.${group}.text`)}</span>
              </span>
              {#if open.length > 1 && open.every((m) => m.excludes.length === 0)}
                {@const all = open.every((m) => selected.includes(m.key))}
                <button class="btn btn-flat sm" disabled={blocked} onclick={() => setGroup(group, !all)}>{all ? t('modBundles.none') : t('modBundles.all')}</button>
              {/if}
            </div>
            <div class="list">
              {#each mods as m (m.key)}
                {@const other = selectable(m) && !selected.includes(m.key) ? excludedBy(m) : undefined}
                <div class="item" class:off={!selectable(m)}>
                  <Checkbox
                    checked={selectable(m) ? selected.includes(m.key) : m.state === 'installed'}
                    disabled={!selectable(m) || blocked}
                    label=""
                    onchange={(v) => select(m.key, v)} />
                  {#if m.iconUrl}<img src={m.iconUrl} alt="" />{:else}<span class="blank"><Icon name="puzzle" size={14} /></span>{/if}
                  <span class="col grow" style="min-width: 0; gap: 1px">
                    <span class="name truncate">{m.name}</span>
                    <span class="hint truncate">{t(`${base}.mods.${m.key}`)}</span>
                  </span>
                  {#if m.state !== 'available'}
                    <span class="state {m.state}">{stateText(m)}</span>
                  {:else if other}
                    <span class="state">{t('modBundles.excludedBy', { name: other.name })}</span>
                  {/if}
                </div>
              {/each}
            </div>
          </section>
        {/if}
      {/each}
    {/if}
  </div>

  {#if preview?.supported}
    <div class="actions">
      {#if running && job?.status}
        <span class="hint status truncate"><span class="spinner dark"></span>{tr(job.status)}</span>
      {/if}
      <div class="grow"></div>
      <button class="btn btn-grad" disabled={blocked || selected.length === 0} onclick={install}>
        {#if running}<span class="spinner"></span>{:else}<Icon name={bundle === 'performance' ? 'bolt' : 'download'} size={14} />{/if}
        {selected.length === 0 ? t('modBundles.nothingSelected') : selected.length === 1 ? t('modBundles.installOne') : t('modBundles.install', { count: selected.length })}
      </button>
    </div>
  {/if}
</div>

<style>
  .panel {
    display: flex;
    flex-direction: column;
    gap: 12px;
  }
  .panel.fill {
    flex-grow: 1;
    min-height: 0;
  }
  .scroll {
    max-height: 60vh;
    overflow-y: auto;
  }
  .fill .scroll {
    flex-grow: 1;
    min-height: 0;
    max-height: none;
    padding-right: 4px;
  }
  .actions {
    flex-shrink: 0;
    display: flex;
    align-items: center;
    gap: 10px;
    padding-top: 12px;
    border-top: 1px solid var(--line);
  }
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
