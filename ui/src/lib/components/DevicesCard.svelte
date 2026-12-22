<script lang="ts">
  import Icon from './Icon.svelte';
  import { app } from '../stores/app.svelte';
  import { call } from '../bridge/bridge';
  import { t } from '../i18n';
  import { ago } from '../util/format';
  import type { DeviceEntry } from '../types';

  let devices = $state<DeviceEntry[] | null>(null);
  let busy = $state(false);

  $effect(() => {
    if (app.social.available && devices === null) {
      run(() => call('devices.list'));
    }
  });

  async function run(work: () => Promise<DeviceEntry[]>) {
    busy = true;
    try {
      devices = await work();
    } catch (e) {
      devices ??= [];
      app.error(e);
    } finally {
      busy = false;
    }
  }
</script>

<div class="card">
  {#if !app.social.available}
    <p class="desc">{app.activeAccount?.type === 'microsoft' ? t('friends.unavailable') : t('service.notSignedIn')}</p>
  {:else if devices === null}
    <p class="desc">{t('settings.devices.loading')}</p>
  {:else}
    {#each devices as device (device.id)}
      <div class="item">
        <span class="icon"><Icon name="terminal" size={16} /></span>
        <div class="text">
          <span class="name truncate">{device.name ?? t('settings.devices.unknown')}{#if device.current}<span class="chip accent">{t('settings.devices.current')}</span>{/if}</span>
          <span class="desc">{t('settings.devices.used', { when: ago(device.used) })}</span>
        </div>
        {#if !device.current}
          <button class="btn btn-secondary sm" disabled={busy} onclick={() => run(() => call('devices.remove', { id: device.id }))}>{t('settings.devices.remove')}</button>
        {/if}
      </div>
    {/each}
    {#if devices.filter((d) => !d.current).length > 1}
      <div class="item end">
        <button class="btn btn-danger sm" disabled={busy} onclick={() => run(() => call('devices.removeOthers'))}>{t('settings.devices.removeOthers')}</button>
      </div>
    {/if}
  {/if}
</div>

<style>
  .card {
    padding: 4px 18px;
    border-radius: var(--radius-l);
    background: var(--glass);
    border: 1px solid var(--line);
  }
  .item {
    padding: 12px 0;
    display: flex;
    align-items: center;
    gap: 14px;
  }
  .item + .item {
    border-top: 1px solid var(--line);
  }
  .item.end {
    justify-content: flex-end;
  }
  .icon {
    width: 34px;
    height: 34px;
    border-radius: 7px;
    background: var(--field);
    color: var(--muted);
    display: flex;
    align-items: center;
    justify-content: center;
    flex-shrink: 0;
  }
  .text {
    flex-grow: 1;
    min-width: 0;
    display: flex;
    flex-direction: column;
    gap: 3px;
  }
  .name {
    display: flex;
    align-items: center;
    gap: 8px;
    font-size: 13.5px;
    font-weight: 600;
    color: var(--text-strong);
  }
  .desc {
    font-size: 12px;
    color: var(--muted-2);
  }
  p.desc {
    padding: 14px 0;
  }
</style>
