<script lang="ts">
  import { app } from '../stores/app.svelte';
  import { t } from '../i18n';
  import Toggle from './Toggle.svelte';

  // Je Benachrichtigungsart einzeln: in der Glocke anzeigen und/oder als Windows-Benachrichtigung
  const groups: { label: string; types: string[] }[] = [
    { label: 'notifications.groups.friends', types: ['friendRequest', 'friendAccepted', 'friendOnline', 'friendOnServer', 'friendOpenWorld', 'invite', 'inbox', 'chatMessage', 'partyInvite', 'partyMove', 'packInvite', 'packUpdate'] },
    { label: 'notifications.groups.content', types: ['modUpdates', 'modpackUpdates', 'performanceDrop', 'launcherUpdate', 'jobFinished', 'capeReview'] },
    { label: 'notifications.groups.system', types: ['authExpired', 'lowDiskSpace', 'serverCrashed', 'serverPlayerJoined'] }
  ];

  const n = $derived(app.settings!.notifications);
  const toastsOff = $derived(!n.windowsToasts);

  function setBell(type: string, value: boolean) {
    app.saveSettings((x) => (x.notifications.types[type] = value));
  }

  function setToast(type: string, value: boolean) {
    app.saveSettings((x) => {
      x.notifications.toastTypes[type] = value;
      // Wer eine Windows-Benachrichtigung einschaltet, will sie auch bekommen
      if (value) x.notifications.windowsToasts = true;
    });
  }
</script>

<div class="table">
  <div class="head">
    <span></span>
    <span class="col">{t('notifications.columns.bell')}</span>
    <span class="col" class:off={toastsOff}>{t('notifications.columns.windows')}</span>
  </div>
  {#each groups as group (group.label)}
    <div class="group">{t(group.label)}</div>
    {#each group.types as type (type)}
      <div class="row">
        <span class="name">{t(`settings.types.${type}`)}</span>
        <span class="col">
          <Toggle checked={n.types[type] ?? true} label={`${t(`settings.types.${type}`)} – ${t('notifications.columns.bell')}`} onchange={(v) => setBell(type, v)} />
        </span>
        <span class="col" class:off={toastsOff}>
          <Toggle checked={n.toastTypes?.[type] ?? true} label={`${t(`settings.types.${type}`)} – ${t('notifications.columns.windows')}`} onchange={(v) => setToast(type, v)} />
        </span>
      </div>
    {/each}
  {/each}
</div>

<style>
  .table {
    display: flex;
    flex-direction: column;
  }
  .head,
  .row {
    display: grid;
    grid-template-columns: 1fr 84px 84px;
    align-items: center;
    gap: 8px;
  }
  .head {
    padding: 0 4px 6px;
    font-size: 11px;
    font-weight: 600;
    letter-spacing: 0.06em;
    text-transform: uppercase;
    color: var(--muted-2);
  }
  .group {
    padding: 14px 4px 6px;
    font-size: 11.5px;
    font-weight: 600;
    color: var(--faint);
  }
  .row {
    min-height: 38px;
    padding: 0 4px;
    border-radius: 8px;
  }
  .row:hover {
    background: rgba(255, 255, 255, 0.025);
  }
  .name {
    font-size: 13px;
    color: var(--text);
  }
  .col {
    display: flex;
    justify-content: center;
    text-align: center;
  }
  .col.off {
    opacity: 0.45;
  }
</style>
