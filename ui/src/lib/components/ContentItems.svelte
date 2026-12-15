<script module lang="ts">
  export interface ItemInfo {
    name: string;
    version?: string | null;
    iconUrl: string | null;
    fallbackIcon?: string;
    cardSub: string;
    rowSub: string;
    off?: boolean;
    picked?: boolean;
    opens?: boolean;
    removable?: boolean;
  }
</script>

<script lang="ts" generics="T">
  import type { Snippet } from 'svelte';
  import { flip } from 'svelte/animate';
  import Icon from './Icon.svelte';
  import { t } from '../i18n';
  import { fadeOut, pop, fadeLoad, fadeOnly, reducedMotion, DUR } from '../util/motion';

  // Installierte Inhalte als Karten oder Liste. Wird von den Mods/Packs/Shadern einer Instanz und den Plugins eines Servers genutzt,
  // damit beide Seiten gleich aussehen. Seitenspezifisches (Badges, Knöpfe) kommt über die Snippets.

  let {
    items,
    key,
    info,
    view,
    size,
    loading = false,
    selecting = false,
    onopen = undefined,
    onclick = undefined,
    onpick = undefined,
    onremove = undefined,
    removeLabel = undefined,
    pickLabel = undefined,
    actions,
    badge = undefined
  }: {
    items: T[];
    key: (item: T) => string;
    info: (item: T) => ItemInfo;
    view: 'grid' | 'list';
    size: number;
    loading?: boolean;
    selecting?: boolean;
    onopen?: (item: T) => void;
    onclick?: (event: MouseEvent, item: T) => void;
    onpick?: (item: T, event: MouseEvent) => void;
    onremove?: (item: T) => void;
    removeLabel?: (item: T) => string;
    pickLabel?: (item: T) => string;
    actions: Snippet<[T, 'grid' | 'list']>;
    badge?: Snippet<[T, 'grid' | 'list']>;
  } = $props();

  const flipMs = $derived(reducedMotion() || items.length > 120 ? 0 : DUR.slow);

  function click(event: MouseEvent, item: T) {
    if ((event.target as HTMLElement).closest('button, input, label, a')) {
      return;
    }
    if (onclick) {
      onclick(event, item);
    } else if (info(item).opens) {
      onopen?.(item);
    }
  }
</script>

{#snippet name(item: T, i: ItemInfo, cls: string)}
  {#if i.opens && onopen}
    <button class="{cls} name-link truncate" title={t('profile.openNamed', { name: i.name })} onclick={() => onopen(item)}>{i.name}</button>
  {:else}
    <span class="{cls} truncate">{i.name}</span>
  {/if}
{/snippet}

{#snippet controls(item: T, i: ItemInfo)}
  {#if i.removable && onpick}
    <button
      class="pick"
      role="checkbox"
      aria-checked={!!i.picked}
      aria-label={pickLabel?.(item) ?? t('content.selection.selectNamed', { name: i.name })}
      title={pickLabel?.(item) ?? t('content.selection.selectNamed', { name: i.name })}
      onclick={(e) => onpick(item, e)}>
      {#if i.picked}<Icon name="check" size={12} stroke={2.6} />{/if}
    </button>
  {/if}
  {#if i.removable && onremove}
    <button class="remove" aria-label={removeLabel?.(item) ?? i.name} title={t('common.remove')} onclick={() => onremove(item)}><Icon name="x" size={12} /></button>
  {/if}
{/snippet}

{#if loading}
  <div class="items {view} skel" aria-busy="true" aria-label={t('common.loading')} style="--k: {size}">
    {#each Array(8) as _, i (i)}
      {#if view === 'grid'}
        <div class="card">
          <span class="skeleton skel-thumb" style="animation-delay: {i * 60}ms"></span>
          <span class="meta">
            <span class="skeleton skel-line" style="width: {[62, 48, 70, 54][i % 4]}%"></span>
            <span class="skeleton skel-line short"></span>
          </span>
        </div>
      {:else}
        <div class="row">
          <span class="skeleton row-icon" style="animation-delay: {i * 60}ms"></span>
          <span class="meta grow">
            <span class="skeleton skel-line" style="width: {[34, 26, 40, 30][i % 4]}%"></span>
            <span class="skeleton skel-line short"></span>
          </span>
        </div>
      {/if}
    {/each}
  </div>
{:else if view === 'grid'}
  <div class="items grid" class:selecting style="--k: {size}">
    {#each items as item (key(item))}
      {@const i = info(item)}
      <div class="cell" animate:flip={{ duration: flipMs }} in:fadeOnly|global={{ duration: DUR.med }} out:pop={{ scale: 0.94, duration: DUR.med }}>
        <!-- svelte-ignore a11y_click_events_have_key_events, a11y_no_noninteractive_element_interactions -->
        <article class="card" class:opens={i.opens} class:off={i.off} class:picked={i.picked} onclick={(e) => click(e, item)}>
          {@render controls(item, i)}
          <div class="thumb">
            {#if i.iconUrl}
              <img class="blur" src={i.iconUrl} alt="" aria-hidden="true" use:fadeLoad={i.iconUrl} />
              <img class="icon" src={i.iconUrl} alt="" use:fadeLoad={i.iconUrl} />
            {:else}
              <span class="icon no-icon"><Icon name={i.fallbackIcon ?? 'puzzle'} size={26} /></span>
            {/if}
            {@render badge?.(item, 'grid')}
          </div>
          <div class="meta">
            <h3 class="truncate">{@render name(item, i, 'card-name')}</h3>
            <span class="sub truncate">{i.cardSub}</span>
          </div>
          <div class="actions">{@render actions(item, 'grid')}</div>
        </article>
      </div>
    {/each}
  </div>
{:else}
  <div class="items list" class:selecting style="--k: {size}">
    {#each items as item (key(item))}
      {@const i = info(item)}
      <div class="cell" animate:flip={{ duration: flipMs }} in:fadeOnly|global={{ duration: DUR.med }} out:fadeOut={{ duration: DUR.med }}>
        <!-- svelte-ignore a11y_click_events_have_key_events, a11y_no_static_element_interactions -->
        <div class="row" class:opens={i.opens} class:off={i.off} class:picked={i.picked} onclick={(e) => click(e, item)}>
          {@render controls(item, i)}
          {#if i.iconUrl}<img class="row-icon" src={i.iconUrl} alt="" use:fadeLoad={i.iconUrl} />{:else}<span class="row-icon no-icon"><Icon name={i.fallbackIcon ?? 'puzzle'} size={18} /></span>{/if}
          <div class="row-text">
            <span class="row-title">
              {@render name(item, i, 'row-name')}
              {#if i.version}<span class="row-ver truncate" title={i.version}>{i.version}</span>{/if}
              {@render badge?.(item, 'list')}
            </span>
            <span class="sub truncate">{i.rowSub}</span>
          </div>
          <div class="row-actions">{@render actions(item, 'list')}</div>
        </div>
      </div>
    {/each}
  </div>
{/if}

<style>
  .items {
    flex-grow: 1;
    min-height: 0;
    overflow-y: auto;
    overflow-x: hidden;
  }
  .grid {
    margin-right: -8px;
    padding-right: 8px;
    display: grid;
    grid-template-columns: repeat(auto-fill, minmax(calc(150px + var(--k) * 410px), 1fr));
    grid-auto-rows: max-content;
    gap: 16px;
    align-content: start;
  }
  .grid > .cell {
    min-width: 0;
    display: flex;
    flex-direction: column;
  }
  .list {
    margin: -8px -10px 0 -10px;
    padding: 8px 10px 0 10px;
    display: flex;
    flex-direction: column;
    gap: calc(6px + var(--k) * 4px);
  }
  .list > .cell {
    flex-shrink: 0;
  }
  .selecting {
    padding-bottom: 72px;
  }
  .skel {
    overflow: hidden;
    pointer-events: none;
  }
  .skel-thumb {
    aspect-ratio: 16 / 9;
    border-radius: 8px;
  }
  .skel-line {
    height: 12px;
    margin: 3px 0;
    border-radius: 4px;
  }
  .skel-line.short {
    width: 30%;
    height: 10px;
  }
  .card {
    position: relative;
    flex-grow: 1;
    padding: 10px;
    border-radius: 12px;
    background: var(--panel);
    display: flex;
    flex-direction: column;
    gap: 10px;
    transition: background-color 0.12s ease, opacity 0.12s ease;
  }
  .card:hover {
    background: var(--panel-3);
  }
  .card:hover .icon {
    transform: scale(1.05);
  }
  .card.opens,
  .row.opens,
  .selecting .card,
  .selecting .row {
    cursor: pointer;
  }
  .card.off,
  .row.off {
    opacity: 0.55;
  }
  .card.picked,
  .row.picked {
    background: var(--accent-soft);
    box-shadow: inset 0 0 0 1.5px var(--accent-ring);
  }
  .thumb {
    position: relative;
    aspect-ratio: 16 / 9;
    border-radius: 8px;
    overflow: hidden;
    background: var(--field);
    display: flex;
    align-items: center;
    justify-content: center;
  }
  .blur {
    position: absolute;
    inset: -20%;
    width: 140%;
    height: 140%;
    object-fit: cover;
    filter: blur(22px) saturate(1.3);
    opacity: 0.45;
  }
  .icon {
    position: relative;
    height: calc(100% - 36px);
    aspect-ratio: 1 / 1;
    border-radius: 18px;
    object-fit: cover;
    transition: transform 0.3s var(--ease-out);
  }
  .no-icon {
    display: flex;
    align-items: center;
    justify-content: center;
    background: var(--accent-soft-strong);
    color: var(--accent-text);
  }
  .meta {
    display: flex;
    flex-direction: column;
    gap: 2px;
    padding: 0 2px;
  }
  h3 {
    font-size: calc(13px + var(--k) * 5px);
    font-weight: 600;
    margin: 0;
  }
  .sub {
    font-size: 12px;
    color: var(--muted-2);
  }
  .actions {
    display: flex;
    align-items: center;
    gap: 6px;
    padding: 0 2px;
    min-height: 30px;
  }
  .name-link {
    max-width: 100%;
    padding: 0;
    border: 0;
    background: transparent;
    color: inherit;
    font: inherit;
    text-align: left;
    cursor: pointer;
  }
  .name-link:hover {
    color: var(--accent-text);
    text-decoration: underline;
    text-underline-offset: 3px;
  }
  .card-name {
    display: block;
  }
  .row {
    position: relative;
    padding: calc(6px + var(--k) * 6px) calc(10px + var(--k) * 4px);
    border-radius: 10px;
    background: var(--panel);
    display: flex;
    align-items: center;
    gap: calc(10px + var(--k) * 6px);
    transition: background-color 0.12s ease, opacity 0.12s ease;
  }
  .row:hover {
    background: var(--panel-3);
  }
  .row-icon {
    width: calc(32px + var(--k) * 64px);
    height: calc(32px + var(--k) * 64px);
    border-radius: calc(7px + var(--k) * 5px);
    object-fit: cover;
    flex-shrink: 0;
  }
  .row-text {
    flex-grow: 1;
    min-width: 0;
    display: flex;
    flex-direction: column;
    gap: calc(2px + var(--k) * 3px);
  }
  .row-title {
    min-width: 0;
    display: flex;
    align-items: center;
    gap: 8px;
  }
  .row-name {
    flex-shrink: 0;
    max-width: 60%;
    font-size: calc(13.5px + var(--k) * 3.5px);
    font-weight: 600;
  }
  .row-ver {
    min-width: 0;
    font-size: calc(12px + var(--k) * 1.5px);
    color: var(--muted);
  }
  .row .sub {
    font-size: calc(11.5px + var(--k) * 1.5px);
  }
  .row-actions {
    flex-shrink: 0;
    display: flex;
    align-items: center;
    justify-content: flex-end;
    gap: 8px;
  }
  .remove,
  .pick {
    position: absolute;
    width: 22px;
    height: 22px;
    padding: 0;
    border: none;
    display: flex;
    align-items: center;
    justify-content: center;
    cursor: pointer;
    opacity: 0;
    transform: scale(0.85);
  }
  .remove {
    z-index: 1;
    border-radius: 11px;
    background: var(--line-2);
    color: var(--text);
    box-shadow: 0 2px 6px rgba(0, 0, 0, 0.45);
    transition: opacity 0.12s ease, transform 0.12s ease, background-color 0.12s ease;
  }
  .row .remove {
    top: -7px;
    right: -7px;
  }
  .card .remove {
    top: 16px;
    right: 16px;
  }
  .remove:hover {
    background: var(--red);
    color: #fff;
  }
  .pick {
    z-index: 2;
    border-radius: 6px;
    background: rgba(10, 11, 13, 0.6);
    backdrop-filter: blur(6px);
    box-shadow: inset 0 0 0 1.5px rgba(255, 255, 255, 0.55), 0 2px 6px rgba(0, 0, 0, 0.4);
    color: #fff;
    transition: opacity 0.12s ease, transform 0.12s ease, background-color 0.12s ease, box-shadow 0.12s ease;
  }
  .card .pick {
    top: 16px;
    left: 16px;
  }
  .row .pick {
    top: -7px;
    left: -7px;
  }
  .pick:hover {
    box-shadow: inset 0 0 0 1.5px #fff, 0 2px 6px rgba(0, 0, 0, 0.4);
  }
  .pick[aria-checked='true'] {
    background: var(--accent);
    box-shadow: 0 2px 6px rgba(0, 0, 0, 0.4);
  }
  .card:hover .remove,
  .row:hover .remove,
  .remove:focus-visible,
  .card:hover .pick,
  .row:hover .pick,
  .selecting .pick,
  .pick:focus-visible {
    opacity: 1;
    transform: none;
  }
</style>
