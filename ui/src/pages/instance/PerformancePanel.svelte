<script lang="ts">
  import { onMount } from 'svelte';
  import { app } from '../../lib/stores/app.svelte';
  import { call } from '../../lib/bridge/bridge';
  import { t } from '../../lib/i18n';
  import Icon from '../../lib/components/Icon.svelte';
  import ModBundleDialog from './ModBundleDialog.svelte';
  import { megabytes } from '../../lib/util/format';
  import type { PerformanceData, PerformanceProfileId, PerformanceSession } from '../../lib/types';

  let { instanceId, blocked = false, onapplied }: { instanceId: string; blocked?: boolean; onapplied: () => void } = $props();

  let data = $state<PerformanceData | null>(null);
  let applying = $state<PerformanceProfileId | null>(null);
  let hover = $state<number | null>(null);
  let modsOpen = $state(false);

  const instance = $derived(app.instances.find((i) => i.id === instanceId));
  const running = $derived(instance?.running ?? false);
  const icons: Record<PerformanceProfileId, string> = { quiet: 'memory', balanced: 'swap', max: 'sparkle' };

  onMount(load);

  async function load() {
    try {
      data = await call<PerformanceData>('performance.get', { id: instanceId });
    } catch (e) {
      app.error(e);
    }
  }

  async function apply(profile: PerformanceProfileId) {
    applying = profile;
    try {
      await call('performance.apply', { id: instanceId, profile });
      app.toast(t('performance.applied', { name: t(`performance.profiles.${profile}.name`) }), 'success');
      onapplied();
    } catch (e) {
      app.error(e);
    } finally {
      applying = null;
    }
  }

  const sessions = $derived(data?.sessions ?? []);
  const maxFps = $derived(Math.max(60, ...sessions.map((s) => s.averageFps)));

  function changeAt(index: number): { added: string[]; removed: string[] } | null {
    if (index === 0 || !data) {
      return null;
    }
    const before = sessions[index - 1];
    const now = sessions[index];
    if (before.modSet === now.modSet) {
      return null;
    }
    const a = data.modSets[now.modSet] ?? [];
    const b = data.modSets[before.modSet] ?? [];
    return { added: a.filter((x) => !b.includes(x)), removed: b.filter((x) => !a.includes(x)) };
  }

  function describe(s: PerformanceSession, index: number) {
    const date = new Date(s.startedAt).toLocaleDateString('de-DE', { day: 'numeric', month: 'short', hour: '2-digit', minute: '2-digit' });
    const lines = [t('performance.sessionLine', { date, fps: s.averageFps, low: s.lowFps, minutes: s.minutes })];
    const change = changeAt(index);
    if (change) {
      if (change.added.length) {
        lines.push(t('performance.added', { mods: change.added.slice(0, 4).join(', ') + (change.added.length > 4 ? ' …' : '') }));
      }
      if (change.removed.length) {
        lines.push(t('performance.removed', { mods: change.removed.slice(0, 4).join(', ') + (change.removed.length > 4 ? ' …' : '') }));
      }
      if (!change.added.length && !change.removed.length) {
        lines.push(t('performance.updated'));
      }
    }
    return lines;
  }
</script>

{#if !data}
  <p class="hint machine" aria-busy="true"><span class="skeleton" style="width: 240px; height: 11px; margin: 3px 0; border-radius: 4px"></span></p>
  <div class="profiles" aria-hidden="true">
    {#each [0, 1, 2] as k (k)}<span class="skeleton" style="height: 132px; border-radius: var(--radius-l); animation-delay: {k * 60}ms"></span>{/each}
  </div>
{:else}
  <p class="hint machine">
    <Icon name="memory" size={13} />
    {t('performance.machine', { ram: megabytes(data.advice.totalMemoryMb) })}{data.advice.graphicsName ? ` · ${data.advice.graphicsName}` : ''}
  </p>
  <div class="profiles" role="radiogroup" aria-label={t('performance.title')}>
    {#each data.advice.profiles as p (p.id)}
      <button
        class="profile"
        class:on={data.advice.current === p.id}
        role="radio"
        aria-checked={data.advice.current === p.id}
        disabled={applying !== null || running || blocked}
        onclick={() => apply(p.id)}>
        <span class="p-head">
          <span class="p-icon"><Icon name={icons[p.id]} size={15} /></span>
          <span class="p-name">{t(`performance.profiles.${p.id}.name`)}</span>
          {#if data.advice.recommended === p.id}<span class="badge">{t('performance.recommended')}</span>{/if}
          {#if applying === p.id}<span class="spinner dark"></span>{/if}
        </span>
        <span class="hint">{t(`performance.profiles.${p.id}.text`)}</span>
        <span class="values">
          <span>{megabytes(p.memoryMb)}</span>
          {#if !data.advice.sharedVideo}
            <span>{t('performance.view', { chunks: p.renderDistance })}</span>
            <span>{p.maxFps >= 260 ? t('performance.fpsUnlimited') : t('performance.fpsCap', { fps: p.maxFps })}</span>
          {/if}
          {#if p.tunedJava}<span>{t('performance.tunedJava')}</span>{/if}
        </span>
      </button>
    {/each}
  </div>
  {#if running}
    <p class="note"><Icon name="info" size={14} />{t('performance.running')}</p>
  {:else if blocked}
    <p class="note"><Icon name="info" size={14} />{t('performance.saveFirst')}</p>
  {:else if data.advice.sharedVideo}
    <p class="note"><Icon name="info" size={14} />{t('performance.sharedVideo')}</p>
  {/if}
  {#if instance && instance.loader !== 'vanilla'}
    <div class="mods-tip">
      <Icon name="bolt" size={14} />
      <span class="grow">{t('performance.modsTip')}</span>
      <button class="btn btn-quiet sm" onclick={() => (modsOpen = true)}>{t('modBundles.performance.title')}</button>
    </div>
  {/if}

  <div class="fps">
    <div class="fps-head">
      <span class="sub">{t('performance.fpsTitle')}</span>
      <div class="grow"></div>
      {#if hover !== null && sessions[hover]}
        <span class="hint">{describe(sessions[hover], hover)[0]}</span>
      {:else if sessions.length}
        <span class="hint">{t('performance.fpsHint')}</span>
      {/if}
    </div>
    {#if sessions.length === 0}
      <p class="hint">{t('performance.noSessions')}</p>
    {:else}
      <div class="chart" role="list">
        {#each sessions as s, i (s.startedAt)}
          {@const change = changeAt(i)}
          <!-- svelte-ignore a11y_no_static_element_interactions -->
          <div
            class="col"
            role="listitem"
            title={describe(s, i).join('\n')}
            onmouseenter={() => (hover = i)}
            onmouseleave={() => (hover = null)}>
            {#if change}<span class="change" aria-label={t('performance.modsChanged')}></span>{/if}
            <span class="avg" style="height: {(s.averageFps / maxFps) * 100}%">
              <span class="low" style="height: {s.averageFps ? (s.lowFps / s.averageFps) * 100 : 0}%"></span>
            </span>
          </div>
        {/each}
      </div>
      <div class="legend">
        <span><i class="dot avg-dot"></i>{t('performance.legendAvg')}</span>
        <span><i class="dot low-dot"></i>{t('performance.legendLow')}</span>
        <span><i class="dot change-dot"></i>{t('performance.modsChanged')}</span>
      </div>
    {/if}
  </div>
{/if}

{#if modsOpen && instance}
  <ModBundleDialog {instance} bundle="performance" onclose={() => (modsOpen = false)} />
{/if}

<style>
  .machine {
    display: flex;
    align-items: center;
    gap: 6px;
  }
  .hint {
    font-size: 12.5px;
    color: var(--muted);
  }
  .profiles {
    display: grid;
    grid-template-columns: repeat(3, minmax(0, 1fr));
    gap: 10px;
  }
  .profile {
    padding: 12px 14px;
    border: 0;
    border-radius: var(--radius-l);
    background: var(--panel-2);
    box-shadow: inset 0 0 0 1px var(--line);
    color: inherit;
    font: inherit;
    text-align: left;
    display: flex;
    flex-direction: column;
    gap: 6px;
    cursor: pointer;
    transition: box-shadow var(--dur-fast) ease, background-color var(--dur-fast) ease;
  }
  .profile:not(:disabled):hover {
    background: var(--panel-3);
  }
  .profile.on {
    box-shadow: inset 0 0 0 1.5px var(--accent);
    background: var(--accent-soft);
  }
  .profile:disabled {
    cursor: default;
    opacity: 0.6;
  }
  .profile.on:disabled {
    opacity: 1;
  }
  .p-head {
    display: flex;
    align-items: center;
    gap: 8px;
  }
  .p-icon {
    color: var(--accent-text);
    display: flex;
  }
  .p-name {
    font-weight: 700;
    color: var(--text-strong);
    flex-grow: 1;
  }
  .badge {
    padding: 2px 7px;
    border-radius: 5px;
    background: var(--green-bg);
    color: var(--green);
    font-size: 11px;
    font-weight: 700;
  }
  .values {
    display: flex;
    flex-wrap: wrap;
    gap: 4px;
  }
  .values span {
    padding: 2px 7px;
    border-radius: 5px;
    background: rgba(255, 255, 255, 0.06);
    font-size: 11.5px;
    color: var(--text-2);
  }
  .note {
    display: flex;
    align-items: center;
    gap: 8px;
    font-size: 12.5px;
    color: var(--muted);
  }
  .mods-tip {
    display: flex;
    align-items: center;
    gap: 8px;
    padding: 8px 10px 8px 12px;
    border-radius: var(--radius-m);
    background: var(--panel-2);
    font-size: 12.5px;
    color: var(--text-2);
  }
  .mods-tip > :global(svg) {
    color: var(--accent-text);
  }
  .fps {
    display: flex;
    flex-direction: column;
    gap: 10px;
    margin-top: 4px;
  }
  .fps-head {
    display: flex;
    align-items: center;
    gap: 10px;
  }
  .sub {
    font-size: 12px;
    font-weight: 600;
    color: var(--muted);
  }
  .grow {
    flex-grow: 1;
  }
  .chart {
    height: 120px;
    display: flex;
    align-items: flex-end;
    gap: 4px;
    padding-top: 10px;
  }
  .col {
    position: relative;
    flex: 1 1 0;
    max-width: 28px;
    height: 100%;
    display: flex;
    align-items: flex-end;
  }
  .avg {
    position: relative;
    width: 100%;
    border-radius: 4px 4px 2px 2px;
    background: color-mix(in srgb, var(--accent-from) 55%, transparent);
    display: flex;
    align-items: flex-end;
    transition: background-color var(--dur-fast) ease;
  }
  .col:hover .avg {
    background: var(--accent-from);
  }
  .low {
    width: 100%;
    border-radius: 2px;
    background: var(--accent-to);
  }
  .change {
    position: absolute;
    top: -8px;
    left: 50%;
    width: 6px;
    height: 6px;
    margin-left: -3px;
    border-radius: 50%;
    background: var(--yellow);
  }
  .legend {
    display: flex;
    gap: 16px;
    font-size: 12px;
    color: var(--muted);
  }
  .legend span {
    display: flex;
    align-items: center;
    gap: 6px;
  }
  .dot {
    width: 8px;
    height: 8px;
    border-radius: 2px;
  }
  .avg-dot {
    background: color-mix(in srgb, var(--accent-from) 55%, transparent);
  }
  .low-dot {
    background: var(--accent-to);
  }
  .change-dot {
    border-radius: 50%;
    background: var(--yellow);
  }
  @media (max-width: 1000px) {
    .profiles {
      grid-template-columns: minmax(0, 1fr);
    }
  }
</style>
