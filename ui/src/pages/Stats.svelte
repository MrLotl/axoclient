<script lang="ts">
  import { HEAT_LEVELS } from '../lib/util/heat';
  import { onMount } from 'svelte';
  import { app } from '../lib/stores/app.svelte';
  import { call } from '../lib/bridge/bridge';
  import { t } from '../lib/i18n';
  import Icon from '../lib/components/Icon.svelte';
  import ImageBox from '../lib/components/ImageBox.svelte';
  import { duration } from '../lib/util/format';
  import type { PlaytimeOverview } from '../lib/types';
  import { fadeSlide, fadeOnly, DUR } from '../lib/util/motion';

  let data = $state<PlaytimeOverview | null>(null);
  let failed = $state(false);

  onMount(async () => {
    try {
      data = await call<PlaytimeOverview>('stats.playtime');
    } catch (e) {
      failed = true;
      app.error(e);
    }
  });

  const LEVELS = HEAT_LEVELS;
  const level = (m: number) => (m <= 0 ? 0 : m < 30 ? 1 : m < 90 ? 2 : m < 180 ? 3 : 4);
  const key = (d: Date) => `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`;
  const hours = (seconds: number) => (seconds <= 0 ? '–' : duration(seconds));
  const dateLabel = (d: Date) => d.toLocaleDateString('de-DE', { weekday: 'short', day: 'numeric', month: 'long', year: 'numeric' });
  const monthName = (m: number) => new Date(2000, m - 1, 1).toLocaleDateString('de-DE', { month: 'long' });

  const today = new Date();
  today.setHours(0, 0, 0, 0);

  const weeks = $derived.by(() => {
    const days = data?.days ?? {};
    const start = new Date(today);
    start.setDate(start.getDate() - 7 * 52 - ((today.getDay() + 6) % 7));
    const cursor = new Date(start);
    const result: { label: string; days: { key: string; date: Date; minutes: number; future: boolean }[] }[] = [];
    let lastMonth = -1;
    for (let w = 0; w < 53; w++) {
      const list = [];
      let label = '';
      for (let d = 0; d < 7; d++) {
        const date = new Date(cursor);
        if (d === 0 && date.getMonth() !== lastMonth) {
          label = date.toLocaleDateString('de-DE', { month: 'short' }).replace('.', '');
          lastMonth = date.getMonth();
        }
        list.push({ key: key(date), date, minutes: Math.round((days[key(date)] ?? 0) / 60), future: date > today });
        cursor.setDate(cursor.getDate() + 1);
      }
      result.push({ label, days: list });
    }
    return result;
  });

  let hover = $state<string | null>(null);
  const hoverText = $derived(hover ? `${dateLabel(new Date(hover))}: ${hours(data?.days[hover] ?? 0)}` : '');

  const weekdayNames = ['Mo', 'Di', 'Mi', 'Do', 'Fr', 'Sa', 'So'];
  const maxWeekday = $derived(Math.max(1, ...(data?.weekdays ?? [])));
  const maxInstance = $derived(Math.max(1, ...(data?.instances.map((i) => i.totalSeconds) ?? [])));
  const maxPlace = $derived(Math.max(1, ...(data?.places.map((p) => p.seconds) ?? [])));

  const summaryOf = (id: string) => app.instances.find((i) => i.id === id);

  const tiles = $derived([
    { icon: 'clock', label: t('stats.total'), big: data ? hours(data.totalSeconds) : null, small: data ? t('stats.activeDays', { count: data.activeDays }) : null },
    { icon: 'stats', label: t('stats.last7'), big: data ? hours(data.last7DaysSeconds) : null, small: data ? t('stats.perDay', { value: hours(Math.round(data.last7DaysSeconds / 7)) }) : null },
    { icon: 'stats', label: t('stats.last30'), big: data ? hours(data.last30DaysSeconds) : null, small: data ? t('stats.perDay', { value: hours(Math.round(data.last30DaysSeconds / 30)) }) : null },
    { icon: 'sparkle', label: t('stats.streak'), big: data ? t('stats.days', { count: data.currentStreak }) : null, small: data ? t('stats.longestStreak', { count: data.longestStreak }) : null }
  ]);
  const weekdayValues = $derived(data?.weekdays ?? [0, 0, 0, 0, 0, 0, 0]);
  const yearNumber = $derived(String(data?.year.year ?? today.getFullYear()));

  function openInstance(id: string) {
    if (summaryOf(id)) {
      app.navigate({ page: 'instance', id });
    }
  }
</script>

{#snippet skelRows(count: number)}
  <div class="list" aria-hidden="true">
    {#each Array.from({ length: count }, (_, i) => i) as i (i)}
      <div class="row-item static">
        <span class="skeleton sk-icon"></span>
        <span class="col grow">
          <span class="skeleton sk-line" style="width: {[46, 34, 40, 28][i % 4]}%"></span>
          <span class="meter"></span>
        </span>
        <span class="col right">
          <span class="skeleton sk-line" style="width: 56px"></span>
        </span>
      </div>
    {/each}
  </div>
{/snippet}

<div class="page">
  <div class="toolbar">
    <h1>{t('stats.title')}</h1>
    {#if data?.firstPlayed}
      <span class="hint" in:fadeOnly>{t('stats.since', { date: new Date(data.firstPlayed).toLocaleDateString('de-DE', { day: 'numeric', month: 'long', year: 'numeric' }) })}</span>
    {/if}
  </div>

  {#if failed}
    <p class="empty">{t('stats.failed')}</p>
  {:else if data && data.totalSeconds === 0}
    <div class="empty-state" in:fadeSlide>
      <Icon name="stats" size={28} />
      <p>{t('stats.empty')}</p>
    </div>
  {:else}
    <div class="scroll" aria-busy={!data}>
      <div class="tiles">
        {#each tiles as tile, i (i)}
          <article class="tile">
            <span class="tile-head"><Icon name={tile.icon} size={14} />{tile.label}</span>
            {#if tile.big !== null}
              <span class="big" in:fadeOnly={{ duration: DUR.slow }}>{tile.big}</span>
              <span class="small" in:fadeOnly={{ duration: DUR.slow }}>{tile.small}</span>
            {:else}
              <span class="skeleton sk-big"></span>
              <span class="skeleton sk-small"></span>
            {/if}
          </article>
        {/each}
      </div>

      <section class="panel">
        <div class="panel-head"><h2>{t('stats.activity')}</h2><div class="grow"></div><span class="hint">{hoverText}</span></div>
        <div class="heat">
          <div class="weekdays" aria-hidden="true"><span></span><span>Mo</span><span></span><span>Mi</span><span></span><span>Fr</span><span></span></div>
          <div class="weeks-wrap">
            <div class="month-labels" aria-hidden="true">{#each weeks as w, i (i)}<span>{w.label}</span>{/each}</div>
            <div class="weeks">
              {#each weeks as w, i (i)}
                <div class="week">
                  {#each w.days as d (d.key)}
                    <!-- svelte-ignore a11y_no_static_element_interactions -->
                    <span
                      class="cell"
                      class:today={d.key === key(today)}
                      style="background: {d.future ? 'transparent' : LEVELS[level(d.minutes)]}"
                      title={d.future || !data ? '' : `${dateLabel(d.date)} · ${hours(d.minutes * 60)}`}
                      onmouseenter={() => data && !d.future && (hover = d.key)}
                      onmouseleave={() => (hover = null)}></span>
                  {/each}
                </div>
              {/each}
            </div>
          </div>
        </div>
      </section>

      <div class="grid">
        <section class="panel year">
          <div class="panel-head"><h2>{t('stats.yearTitle', { year: yearNumber })}</h2></div>
          {#if !data}
            <span class="skeleton sk-year"></span>
            <span class="skeleton sk-small"></span>
            <div class="facts" aria-hidden="true">
              {#each [0, 1, 2, 3] as k (k)}
                <div><span class="skeleton sk-tiny"></span><span class="skeleton sk-line" style="width: 60%"></span><span class="skeleton sk-tiny"></span></div>
              {/each}
            </div>
          {:else if data.year.seconds > 0}
            <span class="year-big" in:fadeOnly={{ duration: DUR.slow }}>{hours(data.year.seconds)}</span>
            <span class="hint" in:fadeOnly={{ duration: DUR.slow }}>{t('stats.yearDays', { count: data.year.activeDays })}</span>
            <div class="facts" in:fadeOnly={{ duration: DUR.slow }}>
              {#if data.year.topInstanceName}
                <div><span class="lbl">{t('stats.yearTopInstance')}</span><span class="val">{data.year.topInstanceName}</span><span class="hint">{hours(data.year.topInstanceSeconds)}</span></div>
              {/if}
              {#if data.year.topMonth > 0}
                <div><span class="lbl">{t('stats.yearTopMonth')}</span><span class="val">{monthName(data.year.topMonth)}</span><span class="hint">{hours(data.year.topMonthSeconds)}</span></div>
              {/if}
              {#if data.year.bestDay}
                <div><span class="lbl">{t('stats.yearBestDay')}</span><span class="val">{new Date(data.year.bestDay).toLocaleDateString('de-DE', { day: 'numeric', month: 'long' })}</span><span class="hint">{hours(data.year.bestDaySeconds)}</span></div>
              {/if}
              {#if data.places[0]}
                <div><span class="lbl">{t('stats.yearTopPlace')}</span><span class="val truncate">{data.places[0].name}</span><span class="hint">{hours(data.places[0].seconds)}</span></div>
              {/if}
            </div>
          {:else}
            <p class="hint">{t('stats.yearEmpty')}</p>
          {/if}
        </section>

        <section class="panel">
          <div class="panel-head"><h2>{t('stats.weekdays')}</h2></div>
          <div class="bars">
            {#each weekdayValues as seconds, i (i)}
              <div class="bar-col" title={data ? `${weekdayNames[i]}: ${hours(seconds)}` : ''}>
                <span class="bar" class:empty={!data} style="height: {data ? Math.max(2, (seconds / maxWeekday) * 100) : 2}%"></span>
                <span class="bar-label">{weekdayNames[i]}</span>
              </div>
            {/each}
          </div>
        </section>
      </div>

      <div class="grid">
        <section class="panel">
          <div class="panel-head"><h2>{t('stats.instances')}</h2></div>
          {#if !data}
            {@render skelRows(3)}
          {:else}
            <div class="list" in:fadeOnly={{ duration: DUR.slow }}>
              {#each data.instances as i (i.id)}
                {@const summary = summaryOf(i.id)}
                <button class="row-item" disabled={!summary} onclick={() => openInstance(i.id)}>
                  <ImageBox url={summary?.hasIcon ? summary.iconUrl : null} name={i.name} width={30} radius={6} />
                  <span class="col grow">
                    <span class="name truncate">{i.name}</span>
                    <span class="meter"><span style="width: {(i.totalSeconds / maxInstance) * 100}%"></span></span>
                  </span>
                  <span class="col right">
                    <span class="val">{hours(i.totalSeconds)}</span>
                    <span class="hint">{i.last30DaysSeconds > 0 ? t('stats.recent', { value: hours(i.last30DaysSeconds) }) : ''}</span>
                  </span>
                </button>
              {/each}
            </div>
          {/if}
        </section>

        <section class="panel">
          <div class="panel-head"><h2>{t('stats.places')}</h2></div>
          {#if !data}
            {@render skelRows(4)}
          {:else if data.places.length === 0}
            <p class="hint">{t('stats.placesEmpty')}</p>
          {:else}
            <div class="list" in:fadeOnly={{ duration: DUR.slow }}>
              {#each data.places as p (`${p.instanceId}:${p.kind}:${p.id}`)}
                <div class="row-item static">
                  <span class="p-icon"><Icon name={p.kind === 'world' ? 'map' : 'servers'} size={15} /></span>
                  <span class="col grow">
                    <span class="name truncate">{p.name}</span>
                    <span class="meter"><span style="width: {(p.seconds / maxPlace) * 100}%"></span></span>
                  </span>
                  <span class="col right">
                    <span class="val">{hours(p.seconds)}</span>
                    <span class="hint truncate">{p.instanceName}</span>
                  </span>
                </div>
              {/each}
            </div>
          {/if}
        </section>
      </div>
    </div>
  {/if}
</div>

<style>
  .page {
    height: 100%;
    padding: 24px 28px;
    display: flex;
    flex-direction: column;
    gap: 16px;
    min-height: 0;
  }
  .toolbar {
    display: flex;
    align-items: baseline;
    gap: 14px;
  }
  h1 {
    font-family: var(--display);
    font-size: 40px;
    font-weight: 700;
    line-height: 0.95;
    letter-spacing: 0.01em;
    text-transform: uppercase;
    color: var(--text-strong);
  }
  h2 {
    font-family: var(--display);
    font-size: 16px;
    font-weight: 600;
    letter-spacing: 0.04em;
    text-transform: uppercase;
    color: var(--text-strong);
  }
  .scroll {
    flex-grow: 1;
    min-height: 0;
    overflow-y: auto;
    display: flex;
    flex-direction: column;
    gap: 16px;
    padding-bottom: 24px;
  }
  .hint {
    font-size: 12.5px;
    color: var(--muted);
  }
  .empty,
  .empty-state {
    padding: 60px 20px;
    text-align: center;
    color: var(--muted);
  }
  .empty-state {
    display: flex;
    flex-direction: column;
    align-items: center;
    gap: 12px;
  }
  .tiles {
    display: grid;
    grid-template-columns: repeat(4, minmax(0, 1fr));
    gap: 12px;
  }
  .sk-big {
    width: 92px;
    height: 26px;
    margin: 5px 0;
  }
  .sk-small {
    width: 128px;
    height: 11px;
    margin: 3.5px 0;
    border-radius: 4px;
  }
  .sk-year {
    width: 150px;
    height: 36px;
    margin: 4px 0;
  }
  .sk-line {
    height: 12px;
    margin: 3px 0;
    border-radius: 4px;
  }
  .sk-tiny {
    width: 70px;
    height: 9px;
    margin: 3px 0;
    border-radius: 3px;
  }
  .sk-icon {
    width: 30px;
    height: 30px;
    border-radius: 6px;
    flex-shrink: 0;
  }
  .tile {
    padding: 16px 18px;
    border-radius: 12px;
    background: var(--panel);
    display: flex;
    flex-direction: column;
    gap: 6px;
  }
  .tile-head {
    display: flex;
    align-items: center;
    gap: 7px;
    font-size: 12.5px;
    font-weight: 600;
    color: var(--muted);
  }
  .big {
    font-family: var(--display);
    font-size: 30px;
    font-weight: 700;
    line-height: 36px;
    color: var(--text-strong);
  }
  .small {
    font-size: 12.5px;
    line-height: 18px;
    color: var(--muted-2);
  }
  .panel {
    padding: 18px 20px;
    border-radius: 12px;
    background: var(--panel);
    display: flex;
    flex-direction: column;
    gap: 12px;
    min-width: 0;
  }
  .panel-head {
    display: flex;
    align-items: center;
    gap: 10px;
    min-height: 22px;
  }
  .grid {
    display: grid;
    grid-template-columns: minmax(0, 1fr) minmax(0, 1fr);
    gap: 16px;
  }
  @media (max-width: 1000px) {
    .grid,
    .tiles {
      grid-template-columns: minmax(0, 1fr) minmax(0, 1fr);
    }
    .grid {
      grid-template-columns: minmax(0, 1fr);
    }
  }
  .heat {
    display: flex;
    gap: 6px;
    --cell: 12px;
    --gap: 3px;
    overflow-x: auto;
  }
  .weekdays {
    display: grid;
    grid-template-rows: repeat(7, var(--cell));
    gap: var(--gap);
    margin-top: 18px;
    font-size: 10px;
    color: var(--faint);
    line-height: var(--cell);
  }
  .weeks-wrap {
    display: flex;
    flex-direction: column;
    gap: 4px;
  }
  .month-labels,
  .weeks {
    display: grid;
    grid-template-columns: repeat(53, var(--cell));
    gap: var(--gap);
  }
  .month-labels {
    font-size: 10px;
    color: var(--faint);
    height: 14px;
    white-space: nowrap;
  }
  .week {
    display: grid;
    grid-template-rows: repeat(7, var(--cell));
    gap: var(--gap);
  }
  .cell {
    width: var(--cell);
    height: var(--cell);
    border-radius: 3px;
    transition: background-color var(--dur-slow) ease;
  }
  .cell.today {
    outline: 1.5px solid var(--text-strong);
    outline-offset: -1px;
  }
  .year-big {
    font-family: var(--display);
    font-size: 44px;
    font-weight: 700;
    line-height: 44px;
    background: var(--accent);
    -webkit-background-clip: text;
    background-clip: text;
    color: transparent;
  }
  .facts {
    display: grid;
    grid-template-columns: minmax(0, 1fr) minmax(0, 1fr);
    gap: 12px;
    margin-top: 6px;
  }
  .facts > div {
    display: flex;
    flex-direction: column;
    gap: 2px;
    min-width: 0;
  }
  .lbl {
    font-size: 11.5px;
    font-weight: 600;
    letter-spacing: 0.06em;
    text-transform: uppercase;
    color: var(--faint);
  }
  .val {
    font-weight: 600;
    color: var(--text-strong);
  }
  .bars {
    flex-grow: 1;
    min-height: 150px;
    display: grid;
    grid-template-columns: repeat(7, minmax(0, 1fr));
    gap: 10px;
    align-items: end;
  }
  .bar-col {
    height: 100%;
    display: flex;
    flex-direction: column;
    justify-content: flex-end;
    align-items: center;
    gap: 6px;
  }
  .bar {
    width: 100%;
    max-width: 38px;
    border-radius: 5px 5px 2px 2px;
    background: linear-gradient(180deg, var(--accent-from), var(--accent-to));
    transition: height 0.6s cubic-bezier(0.2, 0.8, 0.2, 1), opacity var(--dur-slow) ease;
  }
  .bar.empty {
    opacity: 0.15;
  }
  .bar-label {
    font-size: 12px;
    color: var(--muted);
  }
  .list {
    display: flex;
    flex-direction: column;
    gap: 2px;
    max-height: 340px;
    overflow-y: auto;
  }
  .row-item {
    display: flex;
    align-items: center;
    gap: 12px;
    padding: 8px 10px;
    border: 0;
    border-radius: var(--radius-m);
    background: transparent;
    color: inherit;
    text-align: left;
    font: inherit;
    cursor: pointer;
  }
  .row-item.static {
    cursor: default;
  }
  .row-item:not(:disabled):not(.static):hover {
    background: var(--hover);
  }
  .row-item:disabled {
    cursor: default;
  }
  .p-icon {
    width: 30px;
    height: 30px;
    border-radius: 6px;
    background: var(--panel-3);
    color: var(--muted);
    display: grid;
    place-items: center;
    flex-shrink: 0;
  }
  .col {
    display: flex;
    flex-direction: column;
    gap: 5px;
    min-width: 0;
  }
  .grow {
    flex-grow: 1;
  }
  .right {
    align-items: flex-end;
    max-width: 40%;
  }
  .name {
    font-weight: 600;
    color: var(--text-strong);
  }
  .meter {
    height: 4px;
    border-radius: 2px;
    background: rgba(255, 255, 255, 0.07);
    overflow: hidden;
  }
  .meter span {
    display: block;
    height: 100%;
    border-radius: 2px;
    background: linear-gradient(90deg, var(--accent-from), var(--accent-to));
  }
</style>
