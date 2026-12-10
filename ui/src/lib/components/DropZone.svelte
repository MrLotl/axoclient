<script lang="ts">
  import type { Snippet } from 'svelte';
  import { dropFiles, type DropOptions } from '../util/drop';

  let { accept, ondrop, directories = false, disabled = false, padding = 22, children }:
    Pick<DropOptions, 'accept' | 'ondrop' | 'directories' | 'disabled'> & { padding?: number; children: Snippet } = $props();
</script>

<div class="zone dashed" style="padding: {padding}px" use:dropFiles={{ accept, ondrop, directories, disabled }}>
  {@render children()}
</div>

<style>
  .zone {
    border-radius: 12px;
    display: flex;
    flex-direction: column;
    align-items: center;
    gap: 8px;
    color: var(--muted);
    font-size: 13px;
    text-align: center;
  }
</style>
