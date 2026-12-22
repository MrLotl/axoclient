<script lang="ts">
  import { untrack } from 'svelte';
  import Dialog from '../../lib/components/Dialog.svelte';
  import Icon from '../../lib/components/Icon.svelte';
  import Toggle from '../../lib/components/Toggle.svelte';
  import { app } from '../../lib/stores/app.svelte';
  import { call } from '../../lib/bridge/bridge';
  import { t, tr } from '../../lib/i18n';
  import { megabytes } from '../../lib/util/format';
  import type { RemoteHost } from '../../lib/types';

  // Einstellungen eines gekoppelten Rechners.
  let { host, onclose }: { host: RemoteHost; onclose: () => void } = $props();

  let name = $state(untrack(() => host.name));
  let address = $state(untrack(() => host.customAddress ?? ''));
  let autostart = $state(untrack(() => host.info?.autostart ?? false));
  let busy = $state(false);
  let switching = $state(false);

  async function save() {
    busy = true;
    try {
      await call('remoteHosts.update', { id: host.id, name: name.trim(), address: address.trim() || null });
      onclose();
    } catch (e) {
      app.error(e);
    } finally {
      busy = false;
    }
  }

  async function setAutostart(enabled: boolean) {
    switching = true;
    try {
      await call('remote.autostart', { host: host.id, enabled });
    } catch (e) {
      autostart = !enabled;
      app.error(e);
    } finally {
      switching = false;
    }
  }

  function remove() {
    // Nach dem Schließen ist host leer, die Rückfrage braucht die Werte aber noch.
    const { id, name } = host;
    onclose();
    app.dialog = {
      kind: 'confirm',
      data: {
        title: t('remote.host.removeTitle', { name }),
        text: t('remote.host.removeText'),
        confirm: t('remote.host.remove'),
        danger: true,
        icon: 'trash',
        onconfirm: () => call('remoteHosts.remove', { id }).catch((e) => app.error(e))
      }
    };
  }
</script>

<Dialog title={host.name} icon="globe" width={480} {onclose}>
  {#snippet children()}
    <p class="state" class:ok={host.online}>
      <span class="status-dot" class:ok={host.online} class:warn={!host.online}>{host.online ? t('remote.host.online') : t('remote.host.offline')}</span>
      {#if host.problem}<span class="hint">{tr(host.problem)}</span>{/if}
    </p>
    {#if host.info}
      <dl>
        <div><dt>{t('remote.host.system')}</dt><dd>{host.info.system}</dd></div>
        <div><dt>{t('memory.label')}</dt><dd>{megabytes(host.info.memoryMb)}</dd></div>
        <div><dt>{t('remote.host.folder')}</dt><dd class="mono">{host.info.defaultFolder}</dd></div>
      </dl>
    {/if}
    <label class="label">
      <span>{t('servers.name')}</span>
      <span class="field"><input bind:value={name} maxlength="40" /></span>
    </label>
    <label class="label">
      <span>{t('remote.host.address')}</span>
      <span class="field"><input bind:value={address} maxlength="253" placeholder={host.address ?? ''} spellcheck="false" autocomplete="off" /></span>
      <span class="hint">{t('remote.host.addressHint')}</span>
    </label>
    {#if host.online && host.info && host.info.autostart !== null}
      <div class="row between">
        <span class="col" style="gap: 3px">
          <span class="strong">{t('remote.host.autostart')}</span>
          <span class="hint">{t('remote.host.autostartHint')}</span>
        </span>
        <Toggle bind:checked={autostart} disabled={switching} label={t('remote.host.autostart')} onchange={setAutostart} />
      </div>
    {/if}
  {/snippet}
  {#snippet footer()}
    <button class="btn btn-quiet remove" onclick={remove}><Icon name="trash" size={14} />{t('remote.host.remove')}</button>
    <button class="btn btn-secondary" onclick={onclose}>{t('common.cancel')}</button>
    <button class="btn btn-primary" disabled={busy || !name.trim()} onclick={save}>{t('common.save')}</button>
  {/snippet}
</Dialog>

<style>
  .state {
    display: flex;
    flex-wrap: wrap;
    align-items: center;
    gap: 4px 12px;
  }
  dl {
    margin: 0;
    padding: 4px 14px;
    border-radius: var(--radius-m);
    background: rgba(255, 255, 255, 0.04);
  }
  dl > div {
    padding: 9px 0;
    display: flex;
    justify-content: space-between;
    gap: 16px;
    font-size: 13px;
  }
  dl > div + div {
    border-top: 1px solid var(--line);
  }
  dt {
    flex-shrink: 0;
    color: var(--muted-2);
  }
  dd {
    margin: 0;
    min-width: 0;
    text-align: right;
    overflow-wrap: anywhere;
    color: var(--text);
  }
  .between {
    justify-content: space-between;
    gap: 16px;
  }
  .strong {
    font-size: 13.5px;
    font-weight: 600;
  }
  .remove {
    margin-right: auto;
    color: var(--red);
  }
</style>
