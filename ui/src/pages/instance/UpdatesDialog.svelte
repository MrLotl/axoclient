<script lang="ts">
  import { onMount, untrack } from 'svelte';
  import Dialog from '../../lib/components/Dialog.svelte';
  import Icon from '../../lib/components/Icon.svelte';
  import Segmented from '../../lib/components/Segmented.svelte';
  import { app } from '../../lib/stores/app.svelte';
  import { call } from '../../lib/bridge/bridge';
  import { t, tr } from '../../lib/i18n';
  import type { ContentUpdate, IssueView } from '../../lib/types';

  // Updates und Reparieren in einem Fenster (Reparieren nur bei Mods, dann mit issues)
  let {
    instanceId,
    updates,
    issues = null,
    initialArea = 'updates',
    onclose,
    onrescan
  }: {
    instanceId: string;
    updates: ContentUpdate[];
    issues?: IssueView[] | null;
    initialArea?: 'updates' | 'repair';
    onclose: () => void;
    onrescan: () => Promise<void> | void;
  } = $props();

  // Startbereich nur beim Öffnen übernehmen
  let area = $state<'updates' | 'repair'>(untrack(() => initialArea));
  let scanning = $state(true);
  let busy = $state(false);
  let fixed = $state<number | null>(null);
  let fixing = $state<string | null>(null);

  onMount(async () => {
    await onrescan();
    scanning = false;
  });

  const job = $derived(app.jobFor('content.update', instanceId));
  const issueList = $derived(issues ?? []);

  async function updateAll(list: ContentUpdate[]) {
    try {
      await call('content.applyUpdates', { id: instanceId, updates: list });
      onclose();
    } catch (e) {
      app.error(e);
    }
  }

  async function repairAll() {
    busy = true;
    try {
      fixed = await call<number>('instances.repairAll', { id: instanceId });
      await onrescan();
    } catch (e) {
      app.error(e);
    } finally {
      busy = false;
    }
  }

  // Einzelnes Problem mit der gewählten Maßnahme beheben
  async function fixOne(issue: IssueView, actionId: string) {
    fixing = `${issue.id}:${actionId}`;
    try {
      await call('instances.repairOne', { id: instanceId, issueId: issue.id, actionId });
    } catch (e) {
      app.error(e);
    } finally {
      await onrescan();
      fixing = null;
    }
  }

  // Meldung dauerhaft ausblenden: der Spieler weiß es besser (z. B. Hersteller-Angaben, die nicht stimmen)
  async function ignore(issue: IssueView) {
    fixing = `${issue.id}:ignore`;
    try {
      await call('instances.ignoreIssue', { id: instanceId, issueId: issue.id });
    } catch (e) {
      app.error(e);
    } finally {
      await onrescan();
      fixing = null;
    }
  }

  // Vorgeschlagene Maßnahme zuerst
  const ordered = (issue: IssueView) => [...issue.actions].sort((a, b) => Number(b.primary) - Number(a.primary));

  async function redownloadAll() {
    try {
      await call('content.repair', { id: instanceId });
      onclose();
    } catch (e) {
      app.error(e);
    }
  }
</script>

<Dialog title={area === 'repair' ? t('content.repairTitle') : t('content.updatesTitle')} icon={area === 'repair' ? 'wrench' : 'refresh'} width={560} {onclose}>
  {#if issues}
    <div class="areas">
      <Segmented
        bind:value={area}
        label={t('content.updatesTitle')}
        options={[
          { value: 'updates', label: updates.length && !scanning ? t('content.updatesCount', { count: updates.length }) : t('content.updatesTab') },
          { value: 'repair', label: issueList.length && !scanning ? t('content.repairCount', { count: issueList.length }) : t('content.repair') }
        ]} />
    </div>
  {/if}

  {#if scanning}
    <div class="row" style="justify-content: center; padding: 30px 0"><span class="spinner dark"></span><span class="hint">{t('content.searchingUpdates')}</span></div>
  {:else if area === 'updates'}
    {#if updates.length === 0}
      <div class="ok">
        <span class="ok-icon"><Icon name="check" size={18} stroke={2.2} /></span>
        <span class="col"><strong>{t('content.allUpToDate')}</strong><span class="hint">{t('content.allUpToDateText')}</span></span>
      </div>
    {:else}
      <div class="list">
        {#each updates as u (u.file)}
          <div class="item">
            {#if u.iconUrl}<img src={u.iconUrl} alt="" />{:else}<span class="blank"><Icon name="puzzle" /></span>{/if}
            <span class="col grow" style="min-width: 0; gap: 2px">
              <span class="name truncate">{u.name}</span>
              <span class="vers"><span class="old">{u.currentVersion ?? '?'}</span><Icon name="arrowRight" size={12} /><span class="new">{u.newVersion}</span></span>
            </span>
            <button class="btn btn-second sm" disabled={!!job} onclick={() => updateAll([u])}>{t('content.update')}</button>
          </div>
        {/each}
      </div>
    {/if}
  {:else}
    <p class="hint repair-text">{t('content.repairText')}</p>
    {#if issueList.length === 0}
      <div class="ok">
        <span class="ok-icon"><Icon name="check" size={18} stroke={2.2} /></span>
        <span class="col"><strong>{fixed !== null ? t('content.repaired', { count: fixed }) : t('content.noProblems')}</strong><span class="hint">{t('content.readyToPlay')}</span></span>
      </div>
    {:else}
      <div class="list">
        {#each issueList as issue (issue.id)}
          <div class="issue" class:blocker={issue.severity === 'blocker'}>
            <Icon name="warning" size={15} />
            <span class="col grow" style="gap: 3px">
              <span class="msg">{tr(issue.message)}</span>
              {#if issue.actions.length > 0 || issue.canSilence}
                <span class="fixes">
                  {#each ordered(issue) as action, ai (ai)}
                    <button class="btn sm {ai === 0 ? 'btn-second' : 'btn-flat'}" disabled={busy || fixing !== null} onclick={() => fixOne(issue, action.id)}>
                      {#if fixing === `${issue.id}:${action.id}`}<span class="spinner"></span>{/if}{tr(action.label)}
                    </button>
                  {/each}
                  {#if issue.canSilence}
                    <button class="btn sm btn-flat" disabled={busy || fixing !== null} title={t('content.ignoreHint')} onclick={() => ignore(issue)}>
                      {#if fixing === `${issue.id}:ignore`}<span class="spinner dark"></span>{/if}{t('content.ignore')}
                    </button>
                  {/if}
                </span>
              {/if}
            </span>
          </div>
        {/each}
      </div>
    {/if}
  {/if}

  {#snippet footer()}
    {#if area === 'repair'}
      <button class="btn btn-flat" onclick={redownloadAll}>{t('content.verifyAll')}</button>
      <div class="grow"></div>
    {/if}
    <button class="btn btn-ghost" onclick={onclose}>{t('common.close')}</button>
    {#if area === 'updates' && updates.length > 0}
      <button class="btn btn-grad" disabled={!!job} onclick={() => updateAll(updates)}><Icon name="download" size={14} stroke={1.8} />{t('content.updateAll')}</button>
    {:else if area === 'repair' && issueList.length > 0}
      <button class="btn btn-grad" disabled={busy} onclick={repairAll}>
        {#if busy}<span class="spinner"></span>{:else}<Icon name="wrench" size={14} />{/if}{t('content.repairAll')}
      </button>
    {/if}
  {/snippet}
</Dialog>

<style>
  .areas {
    margin-bottom: 14px;
  }
  .repair-text {
    margin-bottom: 12px;
  }
  .ok {
    padding: 14px;
    border-radius: 12px;
    background: rgba(63, 185, 80, 0.08);
    box-shadow: inset 0 0 0 1px rgba(63, 185, 80, 0.25);
    display: flex;
    align-items: center;
    gap: 12px;
  }
  .ok-icon {
    width: 32px;
    height: 32px;
    border-radius: 16px;
    background: rgba(63, 185, 80, 0.18);
    color: var(--green);
    display: flex;
    align-items: center;
    justify-content: center;
  }
  .list {
    max-height: 400px;
    overflow-y: auto;
    display: flex;
    flex-direction: column;
    gap: 6px;
  }
  .item {
    padding: 8px 10px;
    border-radius: 10px;
    background: var(--panel-2);
    display: flex;
    align-items: center;
    gap: 10px;
  }
  .item img,
  .blank {
    width: 36px;
    height: 36px;
    border-radius: 8px;
    object-fit: cover;
    flex-shrink: 0;
  }
  .blank {
    display: flex;
    align-items: center;
    justify-content: center;
    background: var(--panel-3);
    color: var(--muted-2);
  }
  .name {
    font-size: 13.5px;
    font-weight: 600;
  }
  .vers {
    display: flex;
    align-items: center;
    gap: 6px;
    font-size: 11.5px;
    color: var(--muted-2);
  }
  .new {
    color: #6fdc80;
    font-weight: 600;
  }
  .fixes {
    display: flex;
    flex-wrap: wrap;
    gap: 6px;
    margin-top: 4px;
  }
  .issue {
    padding: 10px 12px;
    border-radius: 10px;
    background: var(--panel);
    box-shadow: inset 0 0 0 1px var(--panel-3);
    display: flex;
    gap: 10px;
    color: var(--yellow);
  }
  .issue.blocker {
    color: var(--red);
  }
  .msg {
    font-size: 13px;
    font-weight: 600;
    color: var(--text-strong);
    line-height: 1.4;
  }
</style>
