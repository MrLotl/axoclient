<script lang="ts">
  import Dialog from '../lib/components/Dialog.svelte';
  import Select from '../lib/components/Select.svelte';
  import { app } from '../lib/stores/app.svelte';
  import { call } from '../lib/bridge/bridge';
  import { t } from '../lib/i18n';

  let { uuid, name, onclose }: { uuid: string; name: string; onclose: () => void } = $props();
  const kinds = ['chat', 'harassment', 'name', 'cape', 'other'];
  let kind = $state('chat');
  let text = $state('');
  let busy = $state(false);

  async function send() {
    busy = true;
    try {
      await call('moderation.report', { uuid, kind, text: text.trim() || null });
      app.toast(t('report.sent'), 'success');
      onclose();
    } catch (e) {
      app.error(e);
    } finally {
      busy = false;
    }
  }
</script>

<Dialog title={t('report.title', { name })} subtitle={t('report.hint')} icon="warning" tone="danger" width={460} {onclose}>
  <Select value={kind} label={t('report.kind')} options={kinds.map((value) => ({ value, label: t(`report.kinds.${value}`) }))} onchange={(value) => (kind = value)} />
  <label class="label">
    <span>{t('report.text')}</span>
    <span class="field area"><textarea bind:value={text} rows="4" maxlength="500"></textarea></span>
  </label>
  {#if kind === 'chat'}<p class="hint">{t('report.chatHint')}</p>{/if}
  {#snippet footer()}
    <button class="btn btn-secondary" onclick={onclose}>{t('common.cancel')}</button>
    <button class="btn btn-primary" disabled={busy} onclick={send}>{#if busy}<span class="spinner"></span>{/if}{t('report.send')}</button>
  {/snippet}
</Dialog>

<style>
  .area {
    height: auto;
  }
</style>
