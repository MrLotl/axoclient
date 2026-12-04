<script lang="ts">
  import Dialog from '../../lib/components/Dialog.svelte';
  import Icon from '../../lib/components/Icon.svelte';
  import ContentBrowser from './ContentBrowser.svelte';
  import { t } from '../../lib/i18n';
  import type { ContentType, Instance } from '../../lib/types';

  // Nur noch für Datapacks einer Welt: Mods, Ressourcepacks und Shader sucht man im Tab „Entdecken“ der Instanz
  let {
    instance,
    type,
    installed,
    world = null,
    onclose
  }: { instance: Instance; type: ContentType | 'dataPack'; installed: { projectId: string | null }[]; world?: string | null; onclose: () => void } = $props();

  const key = $derived(type === 'mod' ? 'mods' : type === 'resourcePack' ? 'packs' : type === 'dataPack' ? 'datapacks' : 'shaders');
</script>

<Dialog title={t(`content.${key}.add`)} width={1040} padded={false} {onclose}>
  {#snippet header()}
    <div class="top">
      <h2>{t(`content.${key}.add`)}</h2>
      <span class="for">{t('content.forInstance', { name: instance.name, version: instance.minecraft.version })}</span>
      <div class="grow"></div>
      <button class="icon-btn flat" aria-label={t('common.close')} onclick={onclose}><Icon name="x" size={14} /></button>
    </div>
  {/snippet}
  <div class="body">
    <ContentBrowser {instance} {type} {installed} {world} />
  </div>
</Dialog>

<style>
  .top {
    padding: 18px 20px 14px;
    display: flex;
    align-items: center;
    gap: 12px;
  }
  h2 {
    font-family: var(--display);
    font-size: 26px;
    font-weight: 700;
    line-height: 1.1;
    letter-spacing: 0.01em;
    text-transform: uppercase;
    color: var(--text-strong);
  }
  .for {
    font-size: 13px;
    color: var(--muted-2);
  }
  .body {
    height: 640px;
    padding: 16px 16px 12px;
    display: flex;
    flex-direction: column;
    border-top: 1px solid var(--line);
  }
</style>
