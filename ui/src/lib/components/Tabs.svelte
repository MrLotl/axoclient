<script lang="ts" generics="T extends string">
  // Zone ③ der Seitenanatomie: genau eine Reihe Unterstrich-Tabs direkt unter dem Seitenkopf.
  let {
    value = $bindable(),
    tabs,
    label,
    onchange = undefined
  }: {
    value: T;
    tabs: { value: T; label: string; count?: number | string | null; live?: boolean }[];
    label: string;
    onchange?: (v: T) => void;
  } = $props();

  let nav: HTMLElement | undefined = $state();
  let indicator = $state<{ left: number; width: number } | null>(null);
  let ready = $state(false);

  function measure() {
    const active = nav?.querySelector<HTMLElement>('[aria-current="page"]');
    indicator = active ? { left: active.offsetLeft, width: active.offsetWidth } : null;
  }

  // Bei zu vielen Tabs scrollt die Reihe, damit der aktive Tab sichtbar bleibt.
  function reveal(smooth: boolean) {
    const active = nav?.querySelector<HTMLElement>('[aria-current="page"]');
    if (!nav || !active) {
      return;
    }
    const left = active.offsetLeft;
    const right = left + active.offsetWidth;
    const behavior = smooth ? 'smooth' : 'auto';
    if (left < nav.scrollLeft) {
      nav.scrollTo({ left: left - 24, behavior });
    } else if (right > nav.scrollLeft + nav.clientWidth) {
      nav.scrollTo({ left: right - nav.clientWidth + 24, behavior });
    }
  }

  $effect(() => {
    void value;
    void tabs;
    if (!nav) {
      return;
    }
    measure();
    reveal(ready);
    requestAnimationFrame(() => (ready = true));
    const observer = new ResizeObserver(measure);
    observer.observe(nav);
    for (const el of nav.children) {
      observer.observe(el);
    }
    return () => observer.disconnect();
  });

  function pick(v: T) {
    if (v === value) {
      return;
    }
    // Mit onchange entscheidet die Seite, ob gewechselt wird, etwa nach einer Rückfrage.
    if (onchange) {
      onchange(v);
    } else {
      value = v;
    }
  }
</script>

<nav class="tabs" aria-label={label} bind:this={nav}>
  {#if indicator}
    <span class="indicator" class:ready style="transform: translateX({indicator.left}px); width: {indicator.width}px" aria-hidden="true"></span>
  {/if}
  {#each tabs as tab (tab.value)}
    <button class="tab" aria-current={value === tab.value ? 'page' : undefined} onclick={() => pick(tab.value)}>
      {tab.label}
      {#if tab.live}<i class="live" aria-hidden="true"></i>{/if}
      {#if tab.count != null}<span class="count">{tab.count}</span>{/if}
    </button>
  {/each}
</nav>

<style>
  .tabs {
    position: relative;
    flex-shrink: 0;
    height: 38px;
    display: flex;
    gap: 22px;
    border-bottom: 1px solid var(--line);
    overflow-x: auto;
    overflow-y: hidden;
    scrollbar-width: none;
  }
  .tabs::-webkit-scrollbar {
    display: none;
  }
  .tab {
    position: relative;
    flex-shrink: 0;
    height: 38px;
    padding: 0;
    border: 0;
    background: transparent;
    cursor: pointer;
    font-family: var(--display);
    font-size: 14px;
    font-weight: 600;
    letter-spacing: 0.08em;
    text-transform: uppercase;
    white-space: nowrap;
    display: flex;
    align-items: center;
    gap: 7px;
    color: var(--muted);
    transition: color 0.2s ease;
  }
  .tab:hover {
    color: var(--text-2);
  }
  .tab[aria-current='page'] {
    color: var(--text-strong);
  }
  .indicator {
    position: absolute;
    left: 0;
    bottom: 0;
    height: 2px;
    border-radius: 2px;
    background: linear-gradient(90deg, var(--accent-from), var(--accent-to));
    pointer-events: none;
  }
  .indicator.ready {
    transition:
      transform 0.28s var(--ease-out),
      width 0.28s var(--ease-out);
  }
  .count {
    min-width: 18px;
    height: 18px;
    padding: 0 5px;
    border-radius: var(--radius-s);
    font-family: var(--mono);
    font-size: 10.5px;
    font-weight: 500;
    letter-spacing: 0;
    line-height: 18px;
    text-align: center;
    background: rgba(255, 255, 255, 0.07);
    color: var(--muted-2);
  }
  .tab[aria-current='page'] .count {
    background: rgba(255, 255, 255, 0.14);
    color: var(--text-strong);
  }
  .live {
    width: 6px;
    height: 6px;
    border-radius: 50%;
    background: var(--green);
  }
  @media (prefers-reduced-motion: reduce) {
    .indicator.ready {
      transition: none;
    }
  }
</style>
