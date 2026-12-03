<script lang="ts">
  import Dialog from './Dialog.svelte';
  import Icon from './Icon.svelte';
  import Segmented from './Segmented.svelte';
  import SkinViewer from './SkinViewer.svelte';
  import { t } from '../i18n';
  import { ago } from '../util/format';
  import type { CapeSubmission } from '../types';

  /**
   * Eingereichtes Cape prüfen: in 3D am Skin des Einreichers (als Cape oder Elytra) und die Datei selbst,
   * vergrößert auf Karomuster, damit auch transparente Stellen und die Innenseite zu sehen sind.
   */
  let {
    submission,
    busy = false,
    reason = $bindable(''),
    onreview,
    onclose
  }: {
    submission: CapeSubmission;
    busy?: boolean;
    reason?: string;
    onreview: (approve: boolean) => void;
    onclose: () => void;
  } = $props();

  let mode = $state<'cape' | 'elytra'>('cape');
  let size = $state<{ w: number; h: number } | null>(null);

  // Über den Launcher geladen: Bilder direkt vom Dienst darf die 3D-Vorschau (WebGL) nicht als Textur verwenden
  const image = $derived(`/axo/cape-submission/${encodeURIComponent(submission.id)}`);
  const skin = $derived(`/axo/head/${submission.ownerUuid.replaceAll('-', '')}`);

  function measure(event: Event) {
    const img = event.currentTarget as HTMLImageElement;
    size = { w: img.naturalWidth, h: img.naturalHeight };
  }
</script>

<Dialog title={submission.name} subtitle={`${submission.ownerName} · ${ago(submission.created)}`} icon="image" width={860} {onclose}>
  <div class="review">
    <div class="stage">
      <SkinViewer {skin} cape={image} elytra={mode === 'elytra'} width={280} height={360} facing="back" label={t('admin.capeReview.model')} />
      <Segmented bind:value={mode} label={t('capes.previewMode')} options={[{ value: 'cape', label: t('capes.cape') }, { value: 'elytra', label: 'Elytra' }]} />
      <span class="hint">{t('admin.capeReview.dragHint')}</span>
    </div>
    <div class="file">
      <div class="file-head">
        <h3>{t('admin.capeReview.file')}</h3>
        {#if size}<span class="hint">{size.w}×{size.h} px</span>{/if}
      </div>
      <div class="checker">
        <img src={image} alt={t('admin.capeReview.file')} onload={measure} />
      </div>
      <p class="hint">{t('admin.capeReview.fileHint')}</p>
    </div>
  </div>
  {#snippet footer()}
    <span class="field reason"><input bind:value={reason} placeholder={t('admin.rejectReason')} aria-label={t('admin.rejectReason')} maxlength="200" /></span>
    <button class="btn btn-danger sm" disabled={busy} onclick={() => onreview(false)}>{t('admin.reject')}</button>
    <button class="btn btn-grad sm" disabled={busy} onclick={() => onreview(true)}><Icon name="check" size={13} />{t('admin.approve')}</button>
  {/snippet}
</Dialog>

<style>
  .review {
    display: grid;
    grid-template-columns: 300px 1fr;
    gap: 20px;
    align-items: start;
  }
  .stage {
    display: flex;
    flex-direction: column;
    align-items: center;
    gap: 10px;
    padding: 10px 0 12px;
    border-radius: var(--radius-l, 14px);
    background: var(--panel-2);
  }
  .file {
    display: flex;
    flex-direction: column;
    gap: 10px;
    min-width: 0;
  }
  .file-head {
    display: flex;
    align-items: baseline;
    justify-content: space-between;
    gap: 8px;
  }
  .file-head h3 {
    margin: 0;
    font-size: 13px;
    font-weight: 700;
  }
  /* Karomuster zeigt, welche Pixel transparent sind */
  .checker {
    border-radius: 10px;
    overflow: hidden;
    background-color: #2a2b30;
    background-image:
      linear-gradient(45deg, #34353b 25%, transparent 25%, transparent 75%, #34353b 75%),
      linear-gradient(45deg, #34353b 25%, transparent 25%, transparent 75%, #34353b 75%);
    background-size: 16px 16px;
    background-position: 0 0, 8px 8px;
  }
  .checker img {
    display: block;
    width: 100%;
    aspect-ratio: 2 / 1;
    image-rendering: pixelated;
  }
  .hint {
    font-size: 12px;
    color: var(--muted);
    text-align: center;
  }
  .file .hint {
    text-align: left;
  }
  .reason {
    flex-grow: 1;
    max-width: 320px;
    margin-right: auto;
  }
  @media (max-width: 900px) {
    .review {
      grid-template-columns: 1fr;
    }
  }
</style>
