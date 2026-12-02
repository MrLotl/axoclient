<script lang="ts">
  import Icon from './Icon.svelte';
  import Segmented from './Segmented.svelte';
  import Checkbox from './Checkbox.svelte';
  import { t } from '../i18n';
  import { pop, DUR } from '../util/motion';

  // Ansicht (Kacheln/Liste) und Größe: nicht dauerhaft in der Werkzeugleiste, sondern hinter einem Knopf
  let {
    view,
    size,
    sizeLabel,
    onview,
    onsize,
    recent = undefined,
    onrecent = undefined
  }: {
    view: 'grid' | 'list';
    size: number;
    sizeLabel: string;
    onview: (view: 'grid' | 'list') => void;
    onsize: (size: number) => void;
    /** Optional: zuletzt gespielte Instanzen oben zeigen (nur wo es das gibt) */
    recent?: boolean;
    onrecent?: (recent: boolean) => void;
  } = $props();

  let open = $state(false);
  let root: HTMLDivElement | undefined = $state();

  function onWindowDown(e: MouseEvent) {
    if (open && root && !root.contains(e.target as Node)) open = false;
  }

  function onKey(e: KeyboardEvent) {
    if (open && e.key === 'Escape') open = false;
  }
</script>

<svelte:window onmousedown={onWindowDown} onkeydown={onKey} />

<div class="view-menu" bind:this={root}>
  <button class="btn btn-tool" aria-haspopup="dialog" aria-expanded={open} aria-label={t('common.view')} title={t('common.view')} onclick={() => (open = !open)}>
    <Icon name={view === 'grid' ? 'grid' : 'list'} size={16} /><Icon name="chevronDown" size={14} />
  </button>
  {#if open}
    <div class="menu popup" in:pop={{ origin: 'top right', scale: 0.96, y: -6, duration: DUR.med }}>
      <Segmented
        value={view}
        label={t('common.view')}
        options={[
          { value: 'grid', icon: 'grid', aria: t('common.gridView') },
          { value: 'list', icon: 'list', aria: t('common.listView') }
        ]}
        onchange={(v) => onview(v as 'grid' | 'list')} />
      <label class="sizer" title={sizeLabel}>
        <i class="a"></i>
        <input type="range" min="0" max="1" step="0.01" value={size} oninput={(e) => onsize(parseFloat(e.currentTarget.value))} aria-label={sizeLabel} />
        <i class="b"></i>
      </label>
      {#if recent !== undefined}
        <Checkbox checked={recent} small label={t('instances.showRecent')} onchange={(v) => onrecent?.(v)} />
      {/if}
    </div>
  {/if}
</div>

<style>
  .view-menu {
    position: relative;
    flex-shrink: 0;
  }
  .menu {
    position: absolute;
    top: calc(100% + 6px);
    right: 0;
    z-index: 20;
    min-width: 190px;
    padding: 10px;
    display: grid;
    gap: 10px;
  }
  .sizer {
    display: flex;
    align-items: center;
    gap: 8px;
    color: var(--muted);
  }
  .sizer i {
    display: block;
    border: 1.5px solid currentColor;
    border-radius: 2px;
    flex-shrink: 0;
  }
  .sizer i.a {
    width: 8px;
    height: 8px;
  }
  .sizer i.b {
    width: 14px;
    height: 14px;
  }
  .sizer input {
    flex: 1;
    min-width: 76px;
    accent-color: var(--accent-light);
  }
</style>
