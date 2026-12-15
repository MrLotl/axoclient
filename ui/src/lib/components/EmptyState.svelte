<script lang="ts">
  import type { Snippet } from 'svelte';
  import Icon from './Icon.svelte';

  // Leerzustand: immer mittig im Inhalt, Icon-Kachel, Titel, ein Satz, höchstens eine Aktion.
  let { icon, title, text = '', action = undefined }: { icon: string; title: string; text?: string; action?: Snippet } = $props();
</script>

<div class="empty-state">
  <span class="empty-icon"><Icon name={icon} size={20} /></span>
  <h2>{title}</h2>
  {#if text}<p>{text}</p>{/if}
  {#if action}<div class="empty-action">{@render action()}</div>{/if}
</div>

<style>
  .empty-state {
    flex-grow: 1;
    min-height: 240px;
    display: flex;
    flex-direction: column;
    align-items: center;
    justify-content: center;
    gap: 10px;
    text-align: center;
  }
  .empty-icon {
    width: 44px;
    height: 44px;
    border-radius: var(--radius-l);
    background: var(--accent-soft);
    color: var(--accent-text);
    display: flex;
    align-items: center;
    justify-content: center;
  }
  h2 {
    font-size: 15px;
    font-weight: 700;
    color: var(--text-strong);
  }
  p {
    max-width: 380px;
    font-size: 13px;
    line-height: 1.5;
    color: var(--muted);
  }
  .empty-action {
    margin-top: 4px;
    display: flex;
    gap: 8px;
  }
</style>
