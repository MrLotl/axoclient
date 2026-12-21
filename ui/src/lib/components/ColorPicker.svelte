<script lang="ts">
  import { untrack } from 'svelte';
  import { pop, DUR } from '../util/motion';

  let { value, label, onchange }: { value: string; label: string; onchange: (hex: string) => void } = $props();

  type Hsv = { h: number; s: number; v: number };

  const SWATCHES = ['#db2777', '#7c3aed', '#2563eb', '#0891b2', '#059669', '#65a30d', '#eab308', '#ea580c', '#dc2626', '#f472b6', '#a78bfa', '#94a3b8'];

  let open = $state(false);
  let root = $state<HTMLElement | null>(null);
  let alignRight = $state(false);
  let above = $state(false);
  const GAP = 8;
  const EDGE_GAP = 12;

  function toggle() {
    open = !open;
  }

  // Liegt über allem und bleibt im Launcher-Fenster, egal wie klein der Bereich um den Knopf ist.
  function float(node: HTMLElement) {
    const place = () => {
      const button = root!.getBoundingClientRect();
      const width = node.offsetWidth;
      const height = node.offsetHeight;
      const below = button.bottom + GAP;
      alignRight = button.left + width > window.innerWidth - EDGE_GAP;
      above = below + height > window.innerHeight - EDGE_GAP && button.top - GAP - height >= EDGE_GAP;
      const left = alignRight ? button.right - width : button.left;
      const top = above ? button.top - GAP - height : Math.min(below, window.innerHeight - EDGE_GAP - height);
      node.style.left = `${Math.max(EDGE_GAP, left)}px`;
      node.style.top = `${Math.max(EDGE_GAP, top)}px`;
    };
    node.showPopover();
    place();
    window.addEventListener('scroll', place, true);
    window.addEventListener('resize', place);
    return {
      destroy() {
        window.removeEventListener('scroll', place, true);
        window.removeEventListener('resize', place);
      }
    };
  }

  let hsv = $state<Hsv>({ h: 0, s: 0, v: 1 });
  let hexText = $state('');
  let area = $state<HTMLElement | null>(null);
  let hueBar = $state<HTMLElement | null>(null);
  let dragging = $state<'area' | 'hue' | null>(null);

  const current = $derived(toHex(hsv));

  $effect(() => {
    const incoming = value;
    untrack(() => {
      if (incoming.toLowerCase() !== toHex(hsv)) {
        hsv = toHsv(incoming);
        hexText = incoming.toLowerCase();
      }
    });
  });

  function toHsv(hex: string): Hsv {
    const match = /^#?([0-9a-f]{6})$/i.exec(hex.trim());
    if (!match) {
      return { h: 0, s: 0, v: 1 };
    }
    const number = parseInt(match[1], 16);
    const r = ((number >> 16) & 255) / 255;
    const g = ((number >> 8) & 255) / 255;
    const b = (number & 255) / 255;
    const max = Math.max(r, g, b);
    const delta = max - Math.min(r, g, b);
    let h = 0;
    if (delta > 0) {
      if (max === r) {
        h = ((g - b) / delta) % 6;
      } else if (max === g) {
        h = (b - r) / delta + 2;
      } else {
        h = (r - g) / delta + 4;
      }
      h = (h * 60 + 360) % 360;
    }
    return { h, s: max === 0 ? 0 : delta / max, v: max };
  }

  function toHex({ h, s, v }: Hsv): string {
    const channel = (n: number) => {
      const k = (n + h / 60) % 6;
      const c = v - v * s * Math.max(0, Math.min(k, 4 - k, 1));
      return Math.round(c * 255).toString(16).padStart(2, '0');
    };
    return `#${channel(5)}${channel(3)}${channel(1)}`;
  }

  function clamp(n: number) {
    return Math.max(0, Math.min(1, n));
  }

  function track(e: PointerEvent) {
    if (dragging === 'area' && area) {
      const box = area.getBoundingClientRect();
      hsv = { ...hsv, s: clamp((e.clientX - box.left) / box.width), v: 1 - clamp((e.clientY - box.top) / box.height) };
    } else if (dragging === 'hue' && hueBar) {
      const box = hueBar.getBoundingClientRect();
      hsv = { ...hsv, h: clamp((e.clientX - box.left) / box.width) * 359.9 };
    }
    hexText = toHex(hsv);
  }

  function start(e: PointerEvent, what: 'area' | 'hue') {
    dragging = what;
    (e.currentTarget as HTMLElement).setPointerCapture(e.pointerId);
    track(e);
  }

  function end() {
    if (dragging === null) {
      return;
    }
    dragging = null;
    commit(toHex(hsv));
  }

  function commit(hex: string) {
    if (hex.toLowerCase() !== value.toLowerCase()) {
      onchange(hex);
    }
  }

  function typed() {
    const clean = hexText.trim().startsWith('#') ? hexText.trim() : `#${hexText.trim()}`;
    if (/^#[0-9a-f]{6}$/i.test(clean)) {
      hsv = toHsv(clean);
      hexText = clean.toLowerCase();
      commit(hexText);
    } else {
      hexText = current;
    }
  }

  function pick(hex: string) {
    hsv = toHsv(hex);
    hexText = hex;
    commit(hex);
  }

  function nudge(e: KeyboardEvent, what: 'area' | 'hue') {
    const step = e.shiftKey ? 0.1 : 0.02;
    const keys: Record<string, () => Hsv> =
      what === 'hue'
        ? { ArrowLeft: () => ({ ...hsv, h: (hsv.h + 360 - step * 360) % 360 }), ArrowRight: () => ({ ...hsv, h: (hsv.h + step * 360) % 360 }) }
        : {
            ArrowLeft: () => ({ ...hsv, s: clamp(hsv.s - step) }),
            ArrowRight: () => ({ ...hsv, s: clamp(hsv.s + step) }),
            ArrowUp: () => ({ ...hsv, v: clamp(hsv.v + step) }),
            ArrowDown: () => ({ ...hsv, v: clamp(hsv.v - step) })
          };
    const next = keys[e.key];
    if (!next) {
      return;
    }
    e.preventDefault();
    hsv = next();
    hexText = toHex(hsv);
    commit(hexText);
  }
</script>

<svelte:window
  onkeydown={(e) => {
    if (e.key === 'Escape' && open) {
      e.preventDefault();
      open = false;
    }
  }}
  onpointerdown={(e) => open && !(e.target as HTMLElement).closest('.picker') && (open = false)} />

<div class="picker" bind:this={root}>
  <button class="swatch-btn" class:open aria-label={label} title={label} aria-haspopup="dialog" aria-expanded={open} onclick={toggle}>
    <span class="swatch" style:background={current}></span>
    <span class="hex">{current.toUpperCase()}</span>
  </button>

  {#if open}
    <div class="pop" popover="manual" use:float role="dialog" aria-label={label} in:pop={{ origin: `${above ? 'bottom' : 'top'} ${alignRight ? 'right' : 'left'}`, scale: 0.95, y: above ? 4 : -4, duration: DUR.med }}>
      <!-- svelte-ignore a11y_no_noninteractive_tabindex -->
      <div
        class="area"
        bind:this={area}
        style:--hue={`hsl(${hsv.h} 100% 50%)`}
        role="slider"
        tabindex="0"
        aria-label={label}
        aria-valuetext={current}
        aria-valuenow={Math.round(hsv.s * 100)}
        onpointerdown={(e) => start(e, 'area')}
        onpointermove={track}
        onpointerup={end}
        onpointercancel={end}
        onkeydown={(e) => nudge(e, 'area')}>
        <span class="area-thumb" style:left={`${hsv.s * 100}%`} style:top={`${(1 - hsv.v) * 100}%`} style:background={current}></span>
      </div>
      <!-- svelte-ignore a11y_no_noninteractive_tabindex -->
      <div
        class="hue"
        bind:this={hueBar}
        role="slider"
        tabindex="0"
        aria-label="Farbton"
        aria-valuemin={0}
        aria-valuemax={360}
        aria-valuenow={Math.round(hsv.h)}
        onpointerdown={(e) => start(e, 'hue')}
        onpointermove={track}
        onpointerup={end}
        onpointercancel={end}
        onkeydown={(e) => nudge(e, 'hue')}>
        <span class="hue-thumb" style:left={`${(hsv.h / 360) * 100}%`} style:background={`hsl(${hsv.h} 100% 50%)`}></span>
      </div>
      <div class="bottom">
        <span class="preview" style:background={current}></span>
        <input
          class="hex-input"
          bind:value={hexText}
          maxlength="7"
          spellcheck="false"
          aria-label="Hex"
          onkeydown={(e) => e.key === 'Enter' && typed()}
          onblur={typed} />
      </div>
      <div class="swatches">
        {#each SWATCHES as hex (hex)}
          <button class="mini" class:on={hex === current} style:background={hex} aria-label={hex} title={hex.toUpperCase()} onclick={() => pick(hex)}></button>
        {/each}
      </div>
    </div>
  {/if}
</div>

<style>
  .picker {
    position: relative;
  }
  .swatch-btn {
    height: 36px;
    padding: 0 12px 0 5px;
    border: 0;
    border-radius: var(--radius-m);
    background: var(--panel-2);
    color: var(--text-2);
    display: flex;
    align-items: center;
    gap: 9px;
    font-family: var(--mono);
    font-size: 12px;
    cursor: pointer;
    transition: background var(--dur-fast) ease;
  }
  .swatch-btn:hover,
  .swatch-btn.open {
    background: var(--panel-3);
  }
  .swatch {
    width: 26px;
    height: 26px;
    border-radius: 7px;
    box-shadow: inset 0 0 0 1px rgba(255, 255, 255, 0.12);
  }
  .pop {
    position: fixed;
    inset: auto;
    margin: 0;
    border: 0;
    overflow: visible;
    color: inherit;
    width: 236px;
    padding: 12px;
    border-radius: var(--radius-l);
    background: var(--panel-2);
    box-shadow:
      0 0 0 1px var(--line-2),
      0 18px 40px rgba(0, 0, 0, 0.5);
    display: flex;
    flex-direction: column;
    gap: 12px;
  }
  .area {
    position: relative;
    height: 140px;
    border-radius: 8px;
    background:
      linear-gradient(to top, #000, transparent),
      linear-gradient(to right, #fff, var(--hue));
    cursor: crosshair;
    touch-action: none;
  }
  .area-thumb,
  .hue-thumb {
    position: absolute;
    width: 14px;
    height: 14px;
    border-radius: 50%;
    box-shadow:
      0 0 0 2px #fff,
      0 1px 4px rgba(0, 0, 0, 0.6);
    transform: translate(-50%, -50%);
    pointer-events: none;
  }
  .hue {
    position: relative;
    height: 12px;
    border-radius: 6px;
    background: linear-gradient(to right, #f00, #ff0, #0f0, #0ff, #00f, #f0f, #f00);
    cursor: pointer;
    touch-action: none;
  }
  .hue-thumb {
    top: 50%;
  }
  .area:focus-visible,
  .hue:focus-visible {
    outline: 2px solid var(--focus);
    outline-offset: 2px;
  }
  .bottom {
    display: flex;
    align-items: center;
    gap: 8px;
  }
  .preview {
    width: 32px;
    height: 32px;
    flex-shrink: 0;
    border-radius: 8px;
    box-shadow: inset 0 0 0 1px rgba(255, 255, 255, 0.12);
  }
  .hex-input {
    flex-grow: 1;
    min-width: 0;
    height: 32px;
    padding: 0 10px;
    border: 0;
    border-radius: 8px;
    outline: none;
    background: var(--field);
    color: var(--text-strong);
    font-family: var(--mono);
    font-size: 12.5px;
    text-transform: uppercase;
  }
  .swatches {
    display: grid;
    grid-template-columns: repeat(6, 1fr);
    gap: 6px;
  }
  .mini {
    aspect-ratio: 1;
    padding: 0;
    border: 0;
    border-radius: 6px;
    cursor: pointer;
    box-shadow: inset 0 0 0 1px rgba(255, 255, 255, 0.1);
    transition: transform var(--dur-fast) ease;
  }
  .mini:hover {
    transform: scale(1.1);
  }
  .mini.on {
    box-shadow:
      0 0 0 2px var(--panel-2),
      0 0 0 4px #fff;
  }
</style>
