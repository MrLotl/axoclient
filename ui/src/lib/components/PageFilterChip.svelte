<script lang="ts">
  import { app } from '../stores/app.svelte';
  import type { PageSearch } from '../stores/pageSearch.svelte';
  import { t } from '../i18n';
  import Icon from './Icon.svelte';
  import { pop, DUR } from '../util/motion';

  // Steht dort, wo früher das eigene Suchfeld war: zeigt den Filter aus der Suche oben rechts
  // (Klick öffnet sie wieder), × hebt ihn auf. Ohne Filter ein schlichter Knopf "… durchsuchen".
  let { search }: { search: PageSearch } = $props();
</script>

{#if search.active}
  <span class="chip-filter" in:pop={{ scale: 0.94, duration: DUR.fast }}>
    <button class="text" onclick={() => (app.paletteOpen = true)} title={t('palette.scopeHint', { scope: search.label })}>
      <Icon name="search" size={13} />
      <span class="truncate">{t('palette.filtered', { query: search.query.trim() })}</span>
    </button>
    <button class="x" aria-label={t('palette.clearFilter')} title={t('palette.clearFilter')} onclick={() => search.clear()}><Icon name="x" size={12} /></button>
  </span>
{:else}
  <button class="find" onclick={() => (app.paletteOpen = true)} title={t('palette.scopeHint', { scope: search.label })}>
    <Icon name="search" size={14} />
    <span class="truncate">{t('palette.searchIn', { scope: search.label })}</span>
    <kbd>{t('palette.key')}</kbd>
  </button>
{/if}

<style>
  .find,
  .chip-filter {
    height: 36px;
    max-width: 280px;
    border-radius: var(--radius-m);
    display: inline-flex;
    align-items: center;
    flex-shrink: 0;
  }
  .find {
    padding: 0 8px 0 12px;
    gap: 8px;
    border: 0;
    background: var(--field, rgba(255, 255, 255, 0.06));
    box-shadow: inset 0 0 0 1px var(--line-2);
    color: var(--muted-2);
    font-size: 13px;
    cursor: pointer;
  }
  .find:hover {
    color: var(--text-strong);
  }
  kbd {
    font-family: var(--mono);
    font-size: 10.5px;
    color: var(--muted);
    background: rgba(255, 255, 255, 0.08);
    border-radius: 4px;
    padding: 2px 6px;
  }
  .chip-filter {
    background: var(--accent-soft);
    box-shadow: inset 0 0 0 1px var(--accent-ring);
    color: var(--accent-text);
  }
  .chip-filter button {
    height: 100%;
    border: 0;
    background: transparent;
    color: inherit;
    cursor: pointer;
    display: flex;
    align-items: center;
  }
  .text {
    min-width: 0;
    padding: 0 6px 0 12px;
    gap: 7px;
    font-size: 13px;
    font-weight: 600;
  }
  .x {
    padding: 0 10px 0 6px;
    opacity: 0.8;
  }
  .x:hover {
    opacity: 1;
  }
</style>
