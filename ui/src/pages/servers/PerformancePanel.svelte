<script lang="ts">
  import type { Snippet } from 'svelte';
  import { t } from '../../lib/i18n';
  import Icon from '../../lib/components/Icon.svelte';
  import type { ServerSample, ServerView } from '../../lib/types';

  // Arbeitsspeicher, Spieler und TPS untereinander mit gemeinsamer Zeitachse: so sieht man, was zusammen mit einem Ruckler passiert ist.
  let { server, samples, head }: { server: ServerView; samples: ServerSample[]; head: Snippet } = $props();

  const LEFT = 44;
  const RIGHT = 12;
  const TOP = 6;
  const BOTTOM = 6;
  const GAP_MS = 45_000;

  let width = $state(600);
  let heights = $state<Record<string, number>>({});
  let hover = $state<number | null>(null);

  const number = (value: number, digits = 1) => value.toLocaleString('de', { maximumFractionDigits: digits });
  const clock = (time: string | number) => new Date(time).toLocaleTimeString('de', { hour: '2-digit', minute: '2-digit' });
  const gigabytes = (mb: number) => `${number(mb / 1024)} GB`;

  const points = $derived(samples.map((s) => ({ ...s, time: Date.parse(s.at) })));
  const last = $derived(points.at(-1));
  const endTime = $derived(last?.time ?? 0);
  const startTime = $derived(Math.min(points[0]?.time ?? 0, endTime - 5 * 60_000));
  const x = (time: number) => LEFT + ((time - startTime) / Math.max(1, endTime - startTime)) * (width - LEFT - RIGHT);

  interface Chart {
    key: 'tps' | 'memory' | 'players';
    max: number;
    step: boolean;
    value: (s: ServerSample) => number | null;
    format: (value: number) => string;
    summary: string;
  }

  const charts = $derived.by<Chart[]>(() => {
    const tps = points.map((p) => p.tps).filter((v) => v !== null);
    const memory = points.map((p) => p.memoryMb);
    const players = points.map((p) => p.players);
    const average = (list: number[]) => list.reduce((sum, v) => sum + v, 0) / list.length;
    const all: Chart[] = [
      {
        key: 'tps', max: 20, step: false, value: (s) => s.tps, format: (v) => number(v),
        summary: tps.length ? t('localServers.performance.tpsSummary', { average: number(average(tps)), min: number(Math.min(...tps)) }) : t('localServers.performance.tpsWaiting')
      },
      {
        key: 'memory', max: Math.max(server.memoryMb, ...memory), step: false, value: (s) => s.memoryMb, format: gigabytes,
        summary: memory.length ? t('localServers.performance.peak', { value: gigabytes(Math.max(...memory)) }) : ''
      },
      {
        key: 'players', max: Math.max(4, ...players), step: true, value: (s) => s.players, format: (v) => String(v),
        summary: players.length ? t('localServers.performance.peak', { value: String(Math.max(...players)) }) : ''
      }
    ];
    return server.software === 'velocity' ? all.filter((c) => c.key === 'memory') : all;
  });

  const lags = $derived(points.filter((p) => p.lagMs !== null));
  const shown = $derived(hover !== null ? points[hover] : undefined);

  const y = (chart: Chart, value: number) => {
    const height = (heights[chart.key] ?? 80) - TOP - BOTTOM;
    return TOP + height - (Math.min(value, chart.max) / chart.max) * height;
  };

  // Ohne Messwert oder nach einer Pause beginnt ein neues Stück, statt eine erfundene Linie zu ziehen.
  function segments(chart: Chart): { x: number; y: number }[][] {
    const result: { x: number; y: number }[][] = [];
    let before = 0;
    for (const p of points) {
      const value = chart.value(p);
      if (value === null) {
        before = 0;
        continue;
      }
      if (p.time - before > GAP_MS) {
        result.push([]);
      }
      result.at(-1)!.push({ x: x(p.time), y: y(chart, value) });
      before = p.time;
    }
    return result;
  }

  const linePath = (segment: { x: number; y: number }[], step: boolean) =>
    segment.map((p, i) => (i === 0 ? `M${p.x.toFixed(1)} ${p.y.toFixed(1)}` : step ? `H${p.x.toFixed(1)}V${p.y.toFixed(1)}` : `L${p.x.toFixed(1)} ${p.y.toFixed(1)}`)).join('');

  function areaPath(segment: { x: number; y: number }[], chart: Chart): string {
    const floor = y(chart, 0).toFixed(1);
    return `${linePath(segment, chart.step)}L${segment.at(-1)!.x.toFixed(1)} ${floor}L${segment[0]!.x.toFixed(1)} ${floor}Z`;
  }

  function move(e: PointerEvent) {
    const box = (e.currentTarget as HTMLElement).getBoundingClientRect();
    const time = startTime + ((e.clientX - box.left - LEFT) / Math.max(1, width - LEFT - RIGHT)) * (endTime - startTime);
    let best = 0;
    points.forEach((p, i) => {
      if (Math.abs(p.time - time) < Math.abs(points[best]!.time - time)) {
        best = i;
      }
    });
    hover = best;
  }

  function onkeydown(e: KeyboardEvent) {
    const step = e.key === 'ArrowLeft' ? -1 : e.key === 'ArrowRight' ? 1 : 0;
    if (step) {
      e.preventDefault();
      hover = Math.max(0, Math.min(points.length - 1, (hover ?? points.length - 1) + step));
    }
  }

  const title = (key: string) => t(`localServers.performance.${key}`);
</script>

<section class="performance">
  <header class="panel-head">
    {@render head()}
    <div class="end status">
      {#if lags.length}
        {@const latest = lags.at(-1)!}
        <span class="lag" title={t('localServers.performance.lagHint')}><Icon name="warning" size={13} />{t('localServers.performance.lags', { count: lags.length, time: clock(latest.at), seconds: number(latest.lagMs! / 1000) })}</span>
      {/if}
    </div>
  </header>

  {#if points.length < 2}
    <div class="empty">
      <Icon name="clock" size={20} />
      <p>{server.running ? t('localServers.performance.waiting') : t('localServers.performance.off')}</p>
    </div>
  {:else}
    <!-- svelte-ignore a11y_no_noninteractive_tabindex, a11y_no_noninteractive_element_interactions -->
    <div
      class="charts"
      role="group"
      tabindex="0"
      aria-label={t('localServers.performance.aria')}
      bind:clientWidth={width}
      onpointermove={move}
      onpointerleave={() => (hover = null)}
      onblur={() => (hover = null)}
      {onkeydown}>
      {#each charts as chart (chart.key)}
        {@const pieces = segments(chart)}
        {@const value = shown ? chart.value(shown) : last ? chart.value(last) : null}
        <div class="chart">
          <div class="chart-head">
            <span class="chart-title">{title(chart.key)}</span>
            <span class="chart-value">{value === null ? '–' : chart.format(value)}</span>
            <span class="chart-sum truncate">{chart.summary}</span>
          </div>
          <div class="plot" bind:clientHeight={heights[chart.key]}>
            <svg {width} height={heights[chart.key] ?? 80} aria-hidden="true">
              {#each [chart.max, chart.max / 2, 0] as tick (tick)}
                <line class="grid" x1={LEFT} x2={width - RIGHT} y1={y(chart, tick)} y2={y(chart, tick)} />
              {/each}
              <text class="tick" x={LEFT - 8} y={y(chart, chart.max) + 4}>{chart.key === 'memory' ? number(chart.max / 1024) : number(chart.max)}</text>
              <text class="tick" x={LEFT - 8} y={y(chart, 0) + 1}>0</text>
              {#each pieces as piece, i (i)}
                <path class="area" d={areaPath(piece, chart)} />
                <path class="line" d={linePath(piece, chart.step)} />
              {/each}
              {#if chart.key === 'tps'}
                {#each lags as p (p.time)}
                  <path class="lag-mark" d="M{x(p.time) - 5} {TOP}h10l-5 8z" />
                {/each}
              {/if}
              {#if shown}
                <line class="cross" x1={x(shown.time)} x2={x(shown.time)} y1="0" y2={heights[chart.key] ?? 80} />
                {@const at = chart.value(shown)}
                {#if at !== null}<circle class="dot" cx={x(shown.time)} cy={y(chart, at)} r="4" />{/if}
              {/if}
            </svg>
          </div>
        </div>
      {/each}
      <div class="axis" style="padding-left: {LEFT}px; padding-right: {RIGHT}px">
        <span>{clock(startTime)}</span>
        {#if shown}<span class="now" aria-live="polite">{clock(shown.at)}{shown.lagMs ? ` · ${t('localServers.performance.behind', { seconds: number(shown.lagMs / 1000) })}` : ''}</span>{/if}
        <span>{server.running ? t('localServers.performance.now') : clock(last!.at)}</span>
      </div>
    </div>
  {/if}
</section>

<style>
  .performance {
    min-width: 0;
    min-height: 320px;
    border-radius: var(--radius-l);
    background: var(--glass);
    border: 1px solid var(--line);
    overflow: hidden;
    display: flex;
    flex-direction: column;
  }
  .status {
    min-width: 0;
  }
  .lag {
    display: flex;
    align-items: center;
    gap: 6px;
    font-size: 12px;
    color: var(--muted);
    white-space: nowrap;
  }
  .lag :global(svg) {
    color: var(--yellow);
  }
  .charts {
    position: relative;
    flex-grow: 1;
    min-height: 0;
    padding: 12px 0 10px;
    background: rgba(0, 0, 0, 0.22);
    display: flex;
    flex-direction: column;
    gap: 10px;
    outline: none;
  }
  .charts:focus-visible {
    box-shadow: inset 0 0 0 2px var(--focus);
  }
  .chart {
    flex: 1 1 0;
    min-height: 64px;
    display: flex;
    flex-direction: column;
    gap: 2px;
  }
  .chart-head {
    flex-shrink: 0;
    padding: 0 12px 0 44px;
    display: flex;
    align-items: baseline;
    gap: 8px;
    font-size: 12px;
  }
  .chart-title {
    color: var(--muted);
  }
  .chart-value {
    font-size: 14px;
    font-weight: 700;
    color: var(--text-strong);
    font-variant-numeric: tabular-nums;
  }
  .chart-sum {
    min-width: 0;
    margin-left: auto;
    color: var(--muted-2);
  }
  .plot {
    position: relative;
    flex-grow: 1;
    min-height: 0;
  }
  svg {
    position: absolute;
    inset: 0;
    display: block;
  }
  .grid {
    stroke: var(--line);
    stroke-width: 1;
  }
  .tick {
    fill: var(--muted-2);
    font-size: 11px;
    text-anchor: end;
    font-variant-numeric: tabular-nums;
  }
  .line {
    fill: none;
    stroke: var(--accent-light);
    stroke-width: 2;
    stroke-linejoin: round;
    stroke-linecap: round;
  }
  .area {
    fill: var(--accent-soft);
  }
  .cross {
    stroke: var(--line-2);
    stroke-width: 1;
  }
  .dot {
    fill: var(--accent-light);
    stroke: #17141c;
    stroke-width: 2;
  }
  .lag-mark {
    fill: var(--yellow);
  }
  .axis {
    position: relative;
    flex-shrink: 0;
    display: flex;
    justify-content: space-between;
    gap: 12px;
    font-size: 11px;
    color: var(--muted-2);
    font-variant-numeric: tabular-nums;
  }
  .now {
    font-weight: 600;
    color: var(--text);
  }
  .empty {
    flex-grow: 1;
    padding: 24px;
    background: rgba(0, 0, 0, 0.22);
    color: var(--faint);
    font-size: 13px;
    display: flex;
    flex-direction: column;
    align-items: center;
    justify-content: center;
    gap: 10px;
    text-align: center;
  }
</style>
