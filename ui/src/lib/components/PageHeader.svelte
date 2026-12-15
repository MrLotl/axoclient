<script lang="ts">
  import type { Snippet } from 'svelte';

  // Zone ② der Seitenanatomie: Titel (oder Brotkrumen + Titel), Meta-Chips daneben oder darunter, rechts die Seitenaktionen.
  let {
    title,
    crumb = null,
    oncrumb = undefined,
    tile = undefined,
    meta = undefined,
    sub = undefined,
    actions = undefined,
    large = false
  }: {
    title: string;
    crumb?: string | null;
    oncrumb?: () => void;
    tile?: Snippet;
    meta?: Snippet;
    sub?: Snippet;
    actions?: Snippet;
    large?: boolean;
  } = $props();
</script>

<header class="page-header" class:large>
  {#if tile}<div class="tile">{@render tile()}</div>{/if}
  <div class="titles">
    {#if crumb}
      <button class="crumb" onclick={() => oncrumb?.()}>{crumb}<span aria-hidden="true">›</span></button>
    {/if}
    <div class="line">
      <h1 class="truncate">{title}</h1>
      {#if meta}<div class="meta">{@render meta()}</div>{/if}
    </div>
    {#if sub}<div class="meta sub">{@render sub()}</div>{/if}
  </div>
  {#if actions}<div class="actions">{@render actions()}</div>{/if}
</header>

<style>
  .page-header {
    position: relative;
    z-index: 2;
    flex-shrink: 0;
    min-height: 44px;
    display: flex;
    align-items: center;
    gap: 14px;
  }
  .tile {
    flex-shrink: 0;
    border-radius: var(--radius-l);
    box-shadow: 0 10px 30px rgba(0, 0, 0, 0.45);
  }
  .titles {
    flex-grow: 1;
    min-width: 0;
    display: flex;
    flex-direction: column;
    gap: 6px;
  }
  .crumb {
    align-self: flex-start;
    padding: 0;
    border: 0;
    background: transparent;
    color: var(--muted);
    font-size: 12px;
    font-weight: 600;
    display: inline-flex;
    align-items: center;
    gap: 5px;
    cursor: pointer;
  }
  .crumb:hover {
    color: var(--text-strong);
  }
  .line {
    min-width: 0;
    display: flex;
    align-items: center;
    gap: 10px;
  }
  h1 {
    min-width: 0;
    font-family: var(--display);
    font-size: 32px;
    font-weight: 700;
    line-height: 1.05;
    letter-spacing: 0.01em;
    text-transform: uppercase;
    color: var(--text-strong);
    text-shadow: 0 2px 24px rgba(0, 0, 0, 0.45);
  }
  .large h1 {
    font-size: 40px;
  }
  .meta {
    flex-shrink: 0;
    display: flex;
    align-items: center;
    gap: 6px;
  }
  .sub {
    flex-wrap: wrap;
  }
  .actions {
    flex-shrink: 0;
    margin-left: auto;
    display: flex;
    align-items: center;
    gap: 8px;
  }
</style>
