<script lang="ts">
  import { app } from '../stores/app.svelte';
  import { t } from '../i18n';
  import Toggle from './Toggle.svelte';
  import Segmented from './Segmented.svelte';
  import { expand } from '../util/motion';

  // "cards": jede Gruppe als eigene Karte, für die Einstellungen. Sonst eine schlichte Liste.
  let { cards = false }: { cards?: boolean } = $props();

  const groups: { label: string; types: string[] }[] = [
    { label: 'notifications.groups.friends', types: ['friendRequest', 'friendAccepted', 'friendOnline', 'friendOnServer', 'friendOpenWorld'] },
    { label: 'notifications.groups.invites', types: ['invite', 'inbox', 'chatMessage', 'partyInvite', 'partyMove', 'packInvite', 'packUpdate'] },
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
      if (value) {
        x.notifications.windowsToasts = true;
      }
    });
  }
</script>

<div class="types" class:cards>
  {#each groups as group (group.label)}
    <section class="block" aria-label={t(group.label)}>
      <header class="line">
        <h2 class="title">{t(group.label)}</h2>
        <span class="cell">{t('notifications.columns.bell')}</span>
        <span class="cell" class:off={toastsOff}>{t('notifications.columns.windows')}</span>
      </header>
      {#each group.types as type (type)}
        <div class="line entry">
          <span class="name">{t(`settings.types.${type}`)}</span>
          <span class="cell">
            <Toggle checked={n.types[type] ?? true} label={`${t(`settings.types.${type}`)} – ${t('notifications.columns.bell')}`} onchange={(v) => setBell(type, v)} />
          </span>
          <span class="cell" class:off={toastsOff}>
            <Toggle checked={n.toastTypes?.[type] ?? true} label={`${t(`settings.types.${type}`)} – ${t('notifications.columns.windows')}`} onchange={(v) => setToast(type, v)} />
          </span>
        </div>
        {#if type === 'friendOnServer' && ((n.types[type] ?? true) || (n.toastTypes?.[type] ?? true))}
          <div class="scope" transition:expand>
            <span class="scope-name">{t('settings.friendOnServerScope')}</span>
            <Segmented
              value={n.friendOnServerScope}
              label={t('settings.friendOnServerScope')}
              options={[{ value: 'active', label: t('settings.scopeActive') }, { value: 'all', label: t('settings.scopeAll') }]}
              onchange={(v) => app.saveSettings((x) => (x.notifications.friendOnServerScope = v as 'active' | 'all'))} />
          </div>
        {/if}
      {/each}
    </section>
  {/each}
</div>

<style>
  .types:not(.cards) {
    padding-top: 14px;
  }
  .types {
    display: flex;
    flex-direction: column;
    gap: 18px;
  }
  /* Die Karten fließen dann direkt in die Spalten der Seite. */
  .types.cards {
    display: contents;
  }
  .cards .block {
    margin-bottom: 16px;
    padding: 16px 20px 10px;
    border-radius: var(--radius-l);
    background: var(--glass);
    border: 1px solid var(--line);
    break-inside: avoid;
  }
  .line {
    display: grid;
    grid-template-columns: minmax(0, 1fr) 64px 64px;
    align-items: center;
    gap: 8px;
  }
  header {
    padding-bottom: 6px;
    font-size: 12px;
    font-weight: 600;
    color: var(--muted-2);
  }
  .title {
    font-size: 13px;
    font-weight: 600;
    color: var(--muted);
  }
  .cards .title {
    font-family: var(--display);
    font-size: 16px;
    font-weight: 700;
    line-height: 1.1;
    letter-spacing: 0.1em;
    text-transform: uppercase;
    color: var(--text-strong);
  }
  .entry {
    min-height: 40px;
    border-top: 1px solid var(--line);
  }
  .name {
    font-size: 13.5px;
    font-weight: 500;
    color: var(--text);
  }
  .cell {
    display: flex;
    justify-content: center;
  }
  .cell.off {
    opacity: 0.45;
  }
  .scope {
    padding: 2px 0 10px 14px;
    display: flex;
    align-items: center;
    justify-content: space-between;
    gap: 12px;
  }
  .scope-name {
    font-size: 12.5px;
    color: var(--muted-2);
  }
</style>
