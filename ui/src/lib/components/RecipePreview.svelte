<script lang="ts">
  import { onMount } from 'svelte';
  import Icon from './Icon.svelte';
  import { app } from '../stores/app.svelte';
  import { call } from '../bridge/bridge';
  import { t } from '../i18n';
  import { loaderName } from '../util/format';
  import { fadeSlide, DUR } from '../util/motion';
  import type { LoaderType, RecipePreview } from '../types';

  // Was ein Paket bzw. eine geteilte Instanz mitbringt, bevor man es annimmt
  let { source, id, onloaded = undefined }: { source: 'inbox' | 'pack'; id: string; onloaded?: (preview: RecipePreview | null) => void } = $props();
  let preview = $state<RecipePreview | null>(null);
  let failed = $state(false);

  onMount(async () => {
    try {
      preview = await call<RecipePreview>(source === 'inbox' ? 'inbox.preview' : 'packs.preview', { id });
      onloaded?.(preview);
    } catch (e) {
      failed = true;
      onloaded?.(null);
      app.error(e);
    }
  });

  const groups = $derived.by(() => {
    const result: { type: string; items: RecipePreview['content'] }[] = [];
    for (const item of preview?.content ?? []) {
      const group = result.find((g) => g.type === item.type);
      if (group) group.items.push(item);
      else result.push({ type: item.type, items: [item] });
    }
    return result;
  });
  const unknown = $derived(preview?.content.filter((item) => !item.known).length ?? 0);
</script>

<div class="preview" in:fadeSlide={{ y: -4, duration: DUR.med }}>
  {#if !preview}
    {#if !failed}<span class="loading"><span class="spinner dark"></span>{t('preview.loading')}</span>{/if}
  {:else}
    <div class="head">
      {#if preview.security === 'encrypted'}
        <span class="chip ok" title={t('preview.verifiedHint', { name: preview.sender.name })}><Icon name="shield" size={11} />{t('preview.verified', { name: preview.sender.name })}</span>
      {:else}
        <span class="chip" title={t('preview.plainHint')}>{t('preview.plain')}</span>
      {/if}
      {#if preview.minecraft}<span class="chip">Minecraft {preview.minecraft}</span>{/if}
      {#if preview.loader}<span class="chip">{loaderName(preview.loader as LoaderType)}{preview.loaderVersion ? ' ' + preview.loaderVersion : ''}</span>{/if}
      {#if preview.modLock}<span class="chip"><Icon name="lock" size={11} />{t(`modLock.levels.${preview.modLock}.name`)}</span>{/if}
    </div>

    {#if preview.image}
      <img class="shot" src={preview.image} alt={preview.title} />
      {#if preview.note}<span class="from-instance">{t('preview.fromInstance', { name: preview.note })}</span>{/if}
    {:else if preview.note}<p class="note-text">„{preview.note}“</p>{/if}

    {#each groups as group (group.type)}
      <span class="label">{t(`preview.types.${group.type}`, { count: group.items.length })}</span>
      <ul class="items">
        {#each group.items as item (item.source + item.projectId)}
          <li class:unknown={!item.known}>
            {#if item.iconUrl}<img src={item.iconUrl} alt="" loading="lazy" />{:else}<span class="ph"><Icon name="puzzle" size={12} /></span>{/if}
            {#if item.webUrl}
              <button class="link truncate" onclick={() => call('shell.openUrl', { url: item.webUrl })}>{item.name}</button>
            {:else}
              <span class="truncate">{item.name}</span>
            {/if}
            <span class="src">{item.source === 'curseforge' ? 'CurseForge' : 'Modrinth'}</span>
            {#if !item.known}<span class="warn-icon" title={t('preview.unknownHint')}><Icon name="warning" size={12} /></span>{/if}
          </li>
        {/each}
      </ul>
    {/each}

    {#if preview.servers.length > 0}
      <span class="label">{t('preview.servers', { count: preview.servers.length })}</span>
      <ul class="items">
        {#each preview.servers as server (server.address)}
          <li><span class="ph"><Icon name="servers" size={12} /></span><span class="truncate">{server.name}</span><span class="src mono">{server.address}</span></li>
        {/each}
      </ul>
    {/if}

    <div class="facts">
      {#if preview.includesOptions}<span><Icon name="settings" size={12} />{t('preview.options')}</span>{/if}
      {#if preview.kind !== 'screenshot' && unknown > 0}<span class="warn"><Icon name="warning" size={12} />{t('preview.unknown', { count: unknown })}</span>{/if}
      {#if preview.kind !== 'screenshot'}<span><Icon name="info" size={12} />{t('preview.trust', { name: preview.sender.name })}</span>{/if}
    </div>
  {/if}
</div>

<style>
  .preview {
    margin-top: 4px;
    padding: 12px;
    border-radius: 10px;
    background: rgba(0, 0, 0, 0.22);
    box-shadow: inset 0 0 0 1px var(--line);
    display: flex;
    flex-direction: column;
    gap: 8px;
  }
  .loading {
    display: flex;
    align-items: center;
    gap: 8px;
    font-size: 12.5px;
    color: var(--muted);
  }
  .head {
    display: flex;
    flex-wrap: wrap;
    gap: 6px;
  }
  .chip {
    display: inline-flex;
    align-items: center;
    gap: 5px;
    height: 22px;
    padding: 0 8px;
    border-radius: 6px;
    background: rgba(255, 255, 255, 0.07);
    font-size: 11.5px;
    color: var(--text);
  }
  .chip.ok {
    background: rgba(80, 200, 120, 0.14);
    color: #8fe0a8;
  }
  .shot {
    width: 100%;
    max-height: 260px;
    object-fit: contain;
    border-radius: 8px;
    background: #000;
  }
  .from-instance {
    font-size: 12px;
    color: var(--muted);
  }
  .note-text {
    font-size: 12.5px;
    font-style: italic;
    color: var(--muted);
  }
  .label {
    margin-top: 2px;
    font-size: 11px;
    font-weight: 600;
    letter-spacing: 0.08em;
    text-transform: uppercase;
    color: var(--muted-2);
  }
  .items {
    max-height: 168px;
    overflow-y: auto;
    margin: 0;
    padding: 0;
    list-style: none;
    display: flex;
    flex-direction: column;
    gap: 2px;
  }
  .items li {
    display: flex;
    align-items: center;
    gap: 8px;
    min-height: 26px;
    font-size: 12.5px;
    color: var(--text);
  }
  .items li.unknown {
    color: var(--yellow);
  }
  .items img,
  .ph {
    width: 20px;
    height: 20px;
    border-radius: 5px;
    flex-shrink: 0;
    object-fit: cover;
    background: var(--field);
    display: flex;
    align-items: center;
    justify-content: center;
    color: var(--muted-2);
  }
  .link {
    border: 0;
    background: none;
    padding: 0;
    font: inherit;
    color: inherit;
    text-align: left;
    cursor: pointer;
    min-width: 0;
  }
  .link:hover {
    text-decoration: underline;
  }
  .src {
    margin-left: auto;
    flex-shrink: 0;
    font-size: 11px;
    color: var(--muted-2);
  }
  .mono {
    font-family: var(--mono);
  }
  .warn-icon {
    display: flex;
    color: var(--yellow);
  }
  .facts {
    display: flex;
    flex-direction: column;
    gap: 4px;
    font-size: 11.5px;
    line-height: 1.45;
    color: var(--muted);
  }
  .facts span {
    display: flex;
    align-items: flex-start;
    gap: 6px;
  }
  .facts :global(svg) {
    flex-shrink: 0;
    margin-top: 2px;
  }
  .facts .warn {
    color: var(--yellow);
  }
</style>
