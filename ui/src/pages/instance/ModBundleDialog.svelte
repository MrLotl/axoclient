<script lang="ts">
  import Dialog from '../../lib/components/Dialog.svelte';
  import ModBundlePanel from './ModBundlePanel.svelte';
  import { t } from '../../lib/i18n';
  import type { ModBundleId } from '../../lib/types';

  // Mod-Bündel als Fenster (aus dem Leistungsbereich); im Mods-Tab steht dasselbe als eigener Tab
  let { instance, bundle, onclose }: { instance: { id: string }; bundle: ModBundleId; onclose: () => void } = $props();
</script>

<Dialog title={t(`modBundles.${bundle}.title`)} subtitle={t(`modBundles.${bundle}.subtitle`)} icon={bundle === 'performance' ? 'bolt' : 'star'} width={620} {onclose}>
  <ModBundlePanel {instance} {bundle} onfailed={onclose} />
</Dialog>
