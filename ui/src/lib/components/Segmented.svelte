<script lang="ts" generics="T extends string">
  import Icon from './Icon.svelte';
  import { num } from '../util/format';
  let {
    value = $bindable(),
    options,
    label = '',
    onchange = undefined
  }: {
    value: T;
    options: { value: T; label?: string; icon?: string; aria?: string; count?: number | null }[];
    label?: string;
    onchange?: (v: T) => void;
  } = $props();

  let buttons: HTMLButtonElement[] = $state([]);
  let pill = $state<{ left: number; width: number } | null>(null);
  let animate = $state(false);

  function measure() {
    const index = options.findIndex((o) => o.value === value);
    const el = buttons[index];
    if (el) {
      pill = { left: el.offsetLeft, width: el.offsetWidth };
    }
  }

  $effect(() => {
    void value;
    void options.length;
    measure();
    if (!animate) {
      requestAnimationFrame(() => (animate = true));
    }
  });

  $effect(() => {
    const observer = new ResizeObserver(measure);
    buttons.forEach((b) => b && observer.observe(b));
    return () => observer.disconnect();
  });
</script>

<div class="seg" role="group" aria-label={label}>
  {#if pill}<span class="pill" class:animate style="transform: translateX({pill.left}px); width: {pill.width}px"></span>{/if}
  {#each options as opt, i (opt.value)}
    <button
      bind:this={buttons[i]}
      class="seg-btn"
      class:icon-only={!opt.label}
      aria-pressed={value === opt.value}
      aria-label={opt.aria ?? (opt.count != null ? `${opt.label ?? ''} (${opt.count})` : opt.label)}
      onclick={() => {
        value = opt.value;
        onchange?.(opt.value);
      }}>
      {#if opt.icon}<Icon name={opt.icon} />{/if}{opt.label ?? ''}
      {#if opt.count != null}<span class="seg-count">{num(opt.count)}</span>{/if}
    </button>
  {/each}
</div>

<style>
  .seg {
    position: relative;
    padding: 3px;
    border-radius: var(--radius-m);
    background: rgba(255, 255, 255, 0.06);
    display: flex;
    gap: 2px;
    flex-shrink: 0;
  }
  .pill {
    position: absolute;
    top: 3px;
    bottom: 3px;
    left: 0;
    border-radius: var(--radius-s);
    background: rgba(255, 255, 255, 0.16);
    pointer-events: none;
  }
  .pill.animate {
    transition:
      transform 0.25s cubic-bezier(0.3, 0.7, 0.2, 1),
      width 0.25s cubic-bezier(0.3, 0.7, 0.2, 1);
  }
  .seg-btn {
    position: relative;
    height: 30px;
    padding: 0 12px;
    border: 0;
    border-radius: var(--radius-s);
    background: transparent;
    color: var(--muted-2);
    font-size: 12.5px;
    font-weight: 600;
    display: flex;
    align-items: center;
    justify-content: center;
    gap: 6px;
    cursor: pointer;
    transition: color 0.2s ease;
  }
  .seg-btn.icon-only {
    width: 30px;
    padding: 0;
  }
  .seg-btn:not([aria-pressed='true']):hover {
    color: var(--text-2);
  }
  .seg-btn[aria-pressed='true'] {
    color: var(--text-strong);
  }
  .seg-count {
    min-width: 18px;
    height: 18px;
    padding: 0 5px;
    border-radius: var(--radius-s);
    background: rgba(255, 255, 255, 0.08);
    color: var(--muted-2);
    font-family: var(--mono);
    font-size: 10.5px;
    font-weight: 500;
    line-height: 18px;
    text-align: center;
    transition:
      background-color 0.2s ease,
      color 0.2s ease;
  }
  .seg-btn:not([aria-pressed='true']):hover .seg-count {
    color: var(--text-2);
  }
  .seg-btn[aria-pressed='true'] .seg-count {
    background: rgba(255, 255, 255, 0.12);
    color: var(--text-strong);
  }
  @media (prefers-reduced-motion: reduce) {
    .pill.animate {
      transition: none;
    }
  }
</style>
