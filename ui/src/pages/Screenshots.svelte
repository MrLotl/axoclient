<script lang="ts">
  import { usePageSearch } from '../lib/stores/pageSearch.svelte';
  import { onMount } from 'svelte';
  import { app } from '../lib/stores/app.svelte';
  import { call, on } from '../lib/bridge/bridge';
  import { t } from '../lib/i18n';
  import Icon from '../lib/components/Icon.svelte';
  import Select from '../lib/components/Select.svelte';
  import Head from '../lib/components/Head.svelte';
  import { bytes } from '../lib/util/format';
  import type { ScreenshotInfo } from '../lib/types';
  import { fade } from 'svelte/transition';
  import { fadeOut, fadeLoad, pop, reducedMotion, DUR, fadeOnly } from '../lib/util/motion';
  import { portal } from '../lib/util/portal';

  let shots = $state<ScreenshotInfo[]>([]);
  let loaded = $state(false);
  let instanceFilter = $state<string>(app.route.id ?? '');
  const search = usePageSearch({ label: () => t('screenshots.title') });
  const query = $derived(search.query.trim().toLowerCase());
  let preview = $state<ScreenshotInfo | null>(null);
  let renaming = $state(false);
  let newName = $state('');

  async function load() {
    try {
      shots = await call<ScreenshotInfo[]>('screenshots.all');
    } catch (e) {
      app.error(e);
    } finally {
      loaded = true;
    }
  }

  onMount(() => {
    load();
    return on('game.exited', load);
  });

  const FRIENDS = 'friends';
  const sourceName = (s: ScreenshotInfo) => (s.instanceId === FRIENDS ? t('screenshots.fromFriends') : s.instanceName);

  const instances = $derived(
    [...new Map(shots.map((s) => [s.instanceId, sourceName(s)])).entries()].sort((a, b) =>
      a[0] === FRIENDS ? 1 : b[0] === FRIENDS ? -1 : a[1].localeCompare(b[1])
    )
  );
  const shown = $derived(
    shots.filter(
      (s) =>
        (!instanceFilter || s.instanceId === instanceFilter) &&
        (!query || s.file.toLowerCase().includes(query) || s.instanceName.toLowerCase().includes(query) || (s.fromName ?? '').toLowerCase().includes(query))
    )
  );
  const days = $derived.by(() => {
    const groups: { day: string; items: ScreenshotInfo[] }[] = [];
    for (const s of shown) {
      const day = new Date(s.takenAt).toLocaleDateString('de-DE', { weekday: 'long', day: '2-digit', month: 'long', year: 'numeric' });
      const last = groups.at(-1);
      if (last?.day === day) {
        last.items.push(s);
      } else {
        groups.push({ day, items: [s] });
      }
    }
    return groups;
  });
  const index = $derived(preview ? shown.findIndex((s) => s.file === preview!.file && s.instanceId === preview!.instanceId) : -1);

  function step(delta: number) {
    if (index < 0) {
      return;
    }
    const next = shown[(index + delta + shown.length) % shown.length];
    if (next) {
      preview = next;
    }
    renaming = false;
  }

  async function rename() {
    if (!preview || !newName.trim()) {
      return;
    }
    const instanceId = preview.instanceId;
    try {
      await call('screenshots.rename', { id: instanceId, file: preview.file, name: newName.trim() });
      await load();
      preview = shots.find((s) => s.instanceId === instanceId && s.file.startsWith(newName.trim())) ?? null;
      renaming = false;
    } catch (e) {
      app.error(e);
    }
  }

  async function remove(s: ScreenshotInfo) {
    try {
      await call('screenshots.delete', { id: s.instanceId, file: s.file });
      preview = null;
      await load();
    } catch (e) {
      app.error(e);
    }
  }

  async function copyImage(s: ScreenshotInfo) {
    try {
      const blob = await (await fetch(s.url)).blob();
      await navigator.clipboard.write([new ClipboardItem({ [blob.type]: blob })]);
      app.toast(t('screenshots.copied'), 'success');
    } catch {
      app.toast(t('screenshots.copyFailed'), 'error');
    }
  }
</script>

<svelte:window
  onkeydown={(e) => {
    if (!preview || renaming) {
      return;
    }
    if (e.key === 'Escape') {
      preview = null;
    }
    if (e.key === 'ArrowRight') {
      step(1);
    }
    if (e.key === 'ArrowLeft') {
      step(-1);
    }
  }} />

<div class="page">
  <div class="toolbar">
    <h1>{t('screenshots.title')}</h1>
    <span class="count-pill">{shown.length}</span>
    <div class="grow"></div>
    <Select
      value={instanceFilter}
      label={t('screenshots.filter')}
      size="sm"
      width="220px"
      options={[{ value: '', label: t('screenshots.allInstances') }, ...instances.map(([id, name]) => ({ value: id, label: name }))]}
      onchange={(value) => (instanceFilter = value ?? '')} />
    {#if instanceFilter}
      <button class="btn btn-tool" style="width: 36px; padding: 0" aria-label={t('screenshots.openFolder')} title={t('screenshots.openFolder')} onclick={() => call('shell.openFolder', instanceFilter === FRIENDS ? { kind: 'receivedScreenshots' } : { kind: 'instanceSub', id: instanceFilter, sub: 'screenshots' })}><Icon name="folder" /></button>
    {/if}
  </div>
  {#if loaded && shown.length === 0}
    <div class="empty"><Icon name="camera" size={24} /><span>{t('screenshots.empty')}</span></div>
  {:else if !loaded}
    <div class="scroll" aria-busy="true" aria-label={t('common.loading')}>
      {#each [6, 4] as count, g (g)}
        <span class="skeleton sk-day"></span>
        <div class="grid">
          {#each Array(count) as _, i (i)}<span class="shot skeleton" style="animation-delay: {(g * 6 + i) * 50}ms"></span>{/each}
        </div>
      {/each}
    </div>
  {:else}
    <div class="scroll">
      {#each days as group (group.day)}
        <h2>{group.day}</h2>
        <div class="grid">
          {#each group.items as s, i (s.instanceId + '/' + s.file)}
            <button class="shot" onclick={() => (preview = s)} aria-label={t('screenshots.open', { name: s.file })} in:fadeOnly|global={{ duration: DUR.med }}>
              <img src={s.url} alt="" loading="lazy" use:fadeLoad={s.url} />
              <span class="date">{s.fromUuid ? s.fromName : s.instanceName} · {new Date(s.takenAt).toLocaleTimeString('de-DE', { hour: '2-digit', minute: '2-digit' })}</span>
              {#if s.fromUuid}
                <span class="from" title={t('screenshots.from', { name: s.fromName ?? '' })}><Head uuid={s.fromUuid} size={30} radius={6} /></span>
              {/if}
            </button>
          {/each}
        </div>
      {/each}
    </div>
  {/if}
</div>

{#if preview}
  <div style="display: contents">
  <!-- svelte-ignore a11y_no_static_element_interactions -->
  <div use:portal class="lightbox" role="dialog" tabindex="-1" aria-modal="true" aria-label={t('screenshots.preview')} onmousedown={(e) => e.target === e.currentTarget && (preview = null)} in:fade={{ duration: reducedMotion() ? 0 : DUR.med }} out:fadeOut={{ duration: DUR.med }}>
    <button class="nav prev" aria-label={t('screenshots.prev')} onclick={() => step(-1)}><Icon name="chevronLeft" size={20} /></button>
    {#key preview.url}
      <img src={preview.url} alt={preview.file} in:pop={{ scale: 0.97, duration: DUR.med }} />
    {/key}
    <button class="nav next" aria-label={t('screenshots.next')} onclick={() => step(1)}><Icon name="chevronRight" size={20} /></button>
    <div class="bar">
      {#if renaming}
        <span class="field" style="height: 34px; flex-grow: 1"><input bind:value={newName} aria-label={t('screenshots.newName')} onkeydown={(e) => e.key === 'Enter' && rename()} /></span>
        <button class="btn btn-grad sm" onclick={rename}>{t('common.save')}</button>
        <button class="btn btn-ghost sm" onclick={() => (renaming = false)}>{t('common.cancel')}</button>
      {:else}
        <span class="grow truncate name">{preview.file}</span>
        {#if preview.fromUuid}
          <span class="from-chip"><Head uuid={preview.fromUuid} size={20} radius={4} />{t('screenshots.from', { name: preview.fromName ?? '' })}</span>
        {:else}
          <button class="btn btn-flat sm" onclick={() => { const id = preview!.instanceId; preview = null; app.navigate({ page: 'instance', id }); }}>{preview.instanceName}</button>
        {/if}
        <span class="hint">{preview.width && preview.height ? `${preview.width}×${preview.height} · ` : ''}{bytes(preview.sizeBytes)}</span>
        {#if app.social.available}
          <button class="icon-btn" aria-label={t('screenshots.share')} title={t('screenshots.share')} onclick={() => { const screenshot = $state.snapshot(preview); preview = null; app.dialog = { kind: 'share', data: { mode: 'screenshot', screenshot } }; }}><Icon name="send" size={14} /></button>
        {/if}
        <button class="icon-btn" aria-label={t('screenshots.copy')} title={t('screenshots.copy')} onclick={() => copyImage(preview!)}><Icon name="copy" size={14} /></button>
        <button class="icon-btn" aria-label={t('screenshots.rename')} title={t('screenshots.rename')} onclick={() => { renaming = true; newName = preview!.file.replace(/\.(png|jpg)$/i, ''); }}><Icon name="edit" size={14} /></button>
        <button class="icon-btn" aria-label={t('screenshots.reveal')} title={t('screenshots.reveal')} onclick={() => call('screenshots.reveal', { id: preview!.instanceId, file: preview!.file })}><Icon name="folder" size={14} /></button>
        <button class="icon-btn trash" aria-label={t('common.delete')} onclick={() => remove(preview!)}><Icon name="trash" size={14} /></button>
        <button class="icon-btn" aria-label={t('screenshots.close')} onclick={() => (preview = null)}><Icon name="x" size={14} /></button>
      {/if}
    </div>
  </div>
  </div>
{/if}

<style>
  .page {
    height: 100%;
    padding: 24px 28px;
    display: flex;
    flex-direction: column;
    gap: 16px;
  }
  h1 {
    font-family: var(--display);
    font-size: 40px;
    font-weight: 700;
    line-height: 0.95;
    letter-spacing: 0.01em;
    text-transform: uppercase;
    color: var(--text-strong);
  }
  h2 {
    margin: 6px 0 10px;
    font-size: 12px;
    font-weight: 700;
    letter-spacing: 0.06em;
    text-transform: uppercase;
    color: var(--muted-2);
  }
  .scroll {
    flex-grow: 1;
    min-height: 0;
    overflow-y: auto;
    overflow-x: hidden;
    display: flex;
    flex-direction: column;
    gap: 10px;
  }
  .toolbar {
    display: flex;
    align-items: center;
    gap: 10px;
  }
  .grid {
    display: grid;
    grid-template-columns: repeat(auto-fill, minmax(220px, 1fr));
    grid-auto-rows: max-content;
    gap: 12px;
    align-content: start;
  }
  .shot {
    position: relative;
    aspect-ratio: 16 / 9;
    padding: 0;
    border: 0;
    border-radius: 10px;
    overflow: hidden;
    background: var(--field);
    cursor: zoom-in;
  }
  .sk-day {
    width: 120px;
    height: 12px;
    margin: 7px 0 11px;
  }
  .shot.skeleton {
    cursor: default;
  }
  .shot img {
    width: 100%;
    height: 100%;
    object-fit: cover;
    transition: transform 0.3s var(--ease-out);
  }
  .shot:hover img {
    transform: scale(1.04);
  }
  .date {
    position: absolute;
    left: 8px;
    bottom: 8px;
    padding: 3px 7px;
    border-radius: 6px;
    background: rgba(0, 0, 0, 0.5);
    backdrop-filter: blur(6px);
    color: #f2f2f2;
    font-size: 11px;
    font-weight: 600;
  }
  .from {
    position: absolute;
    right: 8px;
    bottom: 8px;
    display: flex;
    border-radius: 7px;
    box-shadow: 0 0 0 2px rgba(0, 0, 0, 0.55), 0 4px 12px rgba(0, 0, 0, 0.5);
  }
  .from-chip {
    display: inline-flex;
    align-items: center;
    gap: 7px;
    padding: 0 8px;
    font-size: 12.5px;
    font-weight: 600;
    color: var(--text);
  }
  .empty {
    flex-grow: 1;
    display: flex;
    flex-direction: column;
    align-items: center;
    justify-content: center;
    gap: 10px;
    color: var(--muted-2);
    border-radius: 12px;
    box-shadow: inset 0 0 0 1.5px var(--panel-3);
  }
  .lightbox {
    position: fixed;
    inset: var(--titlebar-h) 0 0 0;
    z-index: 55;
    background: rgba(8, 8, 8, 0.9);
    display: flex;
    align-items: center;
    justify-content: center;
    padding: 40px 80px 90px;
  }
  .lightbox img {
    max-width: 100%;
    max-height: 100%;
    border-radius: 10px;
    box-shadow: 0 20px 60px rgba(0, 0, 0, 0.6);
  }
  .nav {
    position: absolute;
    top: 50%;
    transform: translateY(-50%);
    width: 44px;
    height: 44px;
    border: 0;
    border-radius: 22px;
    background: rgba(255, 255, 255, 0.08);
    color: #fff;
    display: flex;
    align-items: center;
    justify-content: center;
    cursor: pointer;
  }
  .nav:hover {
    background: rgba(255, 255, 255, 0.16);
  }
  .prev {
    left: 20px;
  }
  .next {
    right: 20px;
  }
  .bar {
    position: absolute;
    left: 50%;
    bottom: 22px;
    transform: translateX(-50%);
    width: min(720px, calc(100% - 40px));
    padding: 8px 8px 8px 14px;
    border-radius: 12px;
    background: var(--panel);
    box-shadow: 0 12px 30px rgba(0, 0, 0, 0.5);
    display: flex;
    align-items: center;
    gap: 8px;
  }
  .name {
    font-size: 13px;
    font-weight: 600;
  }
</style>
