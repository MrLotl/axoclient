<script lang="ts">
  import { onMount } from 'svelte';
  import { app } from '../../lib/stores/app.svelte';
  import { call } from '../../lib/bridge/bridge';
  import { t } from '../../lib/i18n';
  import Icon from '../../lib/components/Icon.svelte';
  import Toggle from '../../lib/components/Toggle.svelte';
  import Select from '../../lib/components/Select.svelte';
  import type { PageSearch } from '../../lib/stores/pageSearch.svelte';
  import type { ShaderOption, ShaderOptionsDocument, ShaderPackInfo, ShaderScreen } from '../../lib/types';

  let { instanceId, search, active = true }: { instanceId: string; search: PageSearch; active?: boolean } = $props();

  let packs = $state<ShaderPackInfo[]>([]);
  let loaded = $state(false);
  let doc = $state<ShaderOptionsDocument | null>(null);
  let values = $state<Record<string, string>>({});
  let path = $state<string[]>(['']);
  let opening = $state<string | null>(null);
  let saving = $state(false);
  let body: HTMLElement | undefined = $state();

  const query = $derived(search.query.trim().toLowerCase());
  const running = $derived(app.running.includes(instanceId));
  const options = $derived(new Map((doc?.options ?? []).map((o) => [o.name, o])));
  const screens = $derived(new Map((doc?.screens ?? []).map((s) => [s.id, s])));
  const screen = $derived(screens.get(path.at(-1) ?? '') ?? null);
  const dirty = $derived(!!doc && serialize(values) !== serialize(doc.values));
  const changedCount = $derived(Object.keys(values).length);

  const placement = $derived.by(() => {
    const map = new Map<string, ShaderScreen>();
    for (const s of doc?.screens ?? []) {
      for (const item of s.items) {
        if (options.has(item) && !map.has(item)) {
          map.set(item, s);
        }
      }
    }
    return map;
  });

  const matches = $derived.by(() => {
    if (!query || !doc) {
      return [];
    }
    return doc.options.filter((o) => placement.has(o.name) && (o.label + ' ' + o.name + ' ' + (o.comment ?? '')).toLowerCase().includes(query));
  });

  const currentProfile = $derived(doc?.profiles.find((p) => Object.entries(p.values).every(([k, v]) => effective(k) === v)) ?? null);

  function serialize(record: Record<string, string>) {
    return JSON.stringify(Object.keys(record).sort().map((k) => [k, record[k]]));
  }

  function effective(name: string) {
    return values[name] ?? options.get(name)?.default ?? '';
  }

  function setValue(option: ShaderOption, value: string) {
    if (value === option.default) {
      delete values[option.name];
    } else {
      values[option.name] = value;
    }
  }

  function display(option: ShaderOption, value: string) {
    return option.valueLabels[value] ?? `${option.prefix ?? ''}${value}${option.suffix ?? ''}`;
  }

  function packName(file: string) {
    return file.replace(/\.zip$/i, '');
  }

  async function load() {
    try {
      packs = await call<ShaderPackInfo[]>('shaderOptions.list', { id: instanceId });
      if (!doc && packs.length > 0) {
        await open(packs[0]!.file);
      }
    } catch (e) {
      app.error(e);
    } finally {
      loaded = true;
    }
  }

  onMount(load);

  function confirmDiscard(next: () => void) {
    if (!dirty) {
      next();
      return;
    }
    app.dialog = {
      kind: 'confirm',
      data: {
        title: t('modConfig.discardTitle'),
        text: t('modConfig.discardText'),
        confirm: t('modConfig.discard'),
        danger: true,
        icon: 'warning',
        onconfirm: () => next()
      }
    };
  }

  function apply(next: ShaderOptionsDocument) {
    doc = next;
    values = { ...next.values };
  }

  async function open(file: string) {
    if (doc?.file === file) {
      return;
    }
    confirmDiscard(async () => {
      opening = file;
      try {
        apply(await call<ShaderOptionsDocument>('shaderOptions.read', { id: instanceId, file }));
        path = [''];
      } catch (e) {
        app.error(e);
      } finally {
        opening = null;
      }
    });
  }

  function reload() {
    if (!doc) {
      return;
    }
    const file = doc.file;
    confirmDiscard(async () => {
      try {
        apply(await call<ShaderOptionsDocument>('shaderOptions.read', { id: instanceId, file }));
      } catch (e) {
        app.error(e);
      }
    });
  }

  function go(id: string) {
    path = [...path, id];
    body?.scrollTo({ top: 0 });
  }

  function back(index: number) {
    path = path.slice(0, index + 1);
    body?.scrollTo({ top: 0 });
  }

  function applyProfile(id: string) {
    const profile = doc?.profiles.find((p) => p.id === id);
    if (!profile) {
      return;
    }
    for (const [name, value] of Object.entries(profile.values)) {
      const option = options.get(name);
      if (option) {
        setValue(option, value);
      }
    }
  }

  async function save() {
    if (!doc || !dirty) {
      return;
    }
    saving = true;
    try {
      apply(await call<ShaderOptionsDocument>('shaderOptions.save', { id: instanceId, file: doc.file, values, version: doc.version }));
      app.toast(t('shaderOptions.saved'));
    } catch (e) {
      app.error(e);
    } finally {
      saving = false;
    }
  }

  function discard() {
    if (doc) {
      values = { ...doc.values };
    }
  }

  function resetAll() {
    app.dialog = {
      kind: 'confirm',
      data: {
        title: t('shaderOptions.resetAllTitle'),
        text: t('shaderOptions.resetAllText'),
        confirm: t('shaderOptions.resetAll'),
        icon: 'refresh',
        onconfirm: () => {
          values = {};
        }
      }
    };
  }

  function onKey(e: KeyboardEvent) {
    if (!active) {
      return;
    }
    if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 's' && doc) {
      e.preventDefault();
      save();
    }
  }
</script>

<svelte:window onkeydown={onKey} />

{#snippet entry(item: string, showPlace: boolean)}
  {#if item === '<empty>'}
    <div class="spacer"></div>
  {:else if item === '<profile>'}
    {#if doc && doc.profiles.length > 0}
      <div class="opt">
        <div class="opt-text">
          <span class="opt-name">{t('shaderOptions.profile')}</span>
          {#if doc.profileComment}<span class="opt-desc">{doc.profileComment}</span>{/if}
        </div>
        <Select
          value={currentProfile?.id ?? ''}
          label={t('shaderOptions.profile')}
          width="170px"
          size="sm"
          options={[...(currentProfile ? [] : [{ value: '', label: t('shaderOptions.custom') }]), ...doc.profiles.map((p) => ({ value: p.id, label: p.label }))]}
          onchange={(v) => v && applyProfile(v)} />
      </div>
    {/if}
  {:else if item.startsWith('[')}
    {@const target = screens.get(item.slice(1, -1))}
    {#if target}
      <button class="opt link" onclick={() => go(target.id)} title={target.comment ?? undefined}>
        <span class="opt-text"><span class="opt-name">{target.label}</span></span>
        <Icon name="chevronRight" size={14} />
      </button>
    {/if}
  {:else}
    {@const option = options.get(item)}
    {#if option}
      {@const value = effective(option.name)}
      {@const changed = value !== option.default}
      <div class="opt" class:changed>
        <div class="opt-text">
          <span class="opt-name" title={option.name}>
            {#if changed}<span class="dot" aria-hidden="true"></span>{/if}{option.label}
          </span>
          {#if showPlace && placement.get(option.name)}
            {@const place = placement.get(option.name)!}
            <button class="place" onclick={() => { search.clear(); path = place.id ? ['', place.id] : ['']; }}>{place.label || t('shaderOptions.main')}</button>
          {/if}
          {#if option.comment}<span class="opt-desc" title={option.comment}>{option.comment}</span>{/if}
          {#if changed}
            <button class="default" onclick={() => setValue(option, option.default)}>{t('shaderOptions.reset', { value: option.toggle ? (option.default === 'true' ? t('shaderOptions.on') : t('shaderOptions.off')) : display(option, option.default) })}</button>
          {/if}
        </div>
        <div class="opt-control">
          {#if option.toggle}
            <Toggle checked={value === 'true'} label={option.label} onchange={(v) => setValue(option, v ? 'true' : 'false')} />
          {:else if option.values.length <= 1}
            <span class="static">{display(option, value)}</span>
          {:else if option.slider}
            {@const index = Math.max(0, option.values.indexOf(value))}
            <div class="slider">
              <input
                type="range"
                min="0"
                max={option.values.length - 1}
                step="1"
                value={index}
                aria-label={option.label}
                style="background: linear-gradient(var(--accent-light), var(--accent-light)) 0 / {(index / (option.values.length - 1)) * 100}% 100% no-repeat, var(--line-2)"
                oninput={(e) => setValue(option, option.values[+(e.currentTarget as HTMLInputElement).value]!)} />
              <span class="slider-value">{display(option, value)}</span>
            </div>
          {:else}
            <Select
              {value}
              label={option.label}
              width="170px"
              size="sm"
              options={option.values.map((v) => ({ value: v, label: display(option, v) }))}
              onchange={(v) => v !== undefined && v !== null && setValue(option, v)} />
          {/if}
        </div>
      </div>
    {/if}
  {/if}
{/snippet}

<div class="shaders">
  <aside class="packs" aria-label={t('shaderOptions.packs')}>
    <div class="packs-head">
      <span class="section-label">{t('shaderOptions.packs')}</span>
      {#if loaded}<span class="count-pill">{packs.length}</span>{/if}
    </div>
    {#if !loaded}
      <div class="pack-list" aria-busy="true">
        {#each Array(3) as _, i (i)}
          <div class="pack"><span class="skeleton sk-line" style="width: {[70, 55, 62][i]}%"></span></div>
        {/each}
      </div>
    {:else if packs.length === 0}
      <div class="empty small"><Icon name="sun" size={22} /><span>{t('shaderOptions.noPacks')}</span></div>
    {:else}
      <div class="pack-list">
        {#each packs as pack (pack.file)}
          <button class="pack" class:active={doc?.file === pack.file} class:busy={opening === pack.file} onclick={() => open(pack.file)} title={pack.file}>
            <span class="pack-name truncate">{packName(pack.file)}</span>
            {#if pack.active}<span class="chip accent">{t('shaderOptions.active')}</span>{/if}
          </button>
        {/each}
      </div>
    {/if}
  </aside>

  <section class="editor" aria-label={t('shaderOptions.title')}>
    {#if !doc}
      <div class="empty">
        <span class="empty-icon"><Icon name="sun" size={22} /></span>
        <h2>{t('shaderOptions.pickTitle')}</h2>
        <p>{t('shaderOptions.pickText')}</p>
      </div>
    {:else}
      <header class="editor-head">
        <div class="title">
          <span class="name truncate">{packName(doc.file)}</span>
          <span class="path">{t('shaderOptions.summary', { options: doc.options.length, changed: changedCount })}</span>
        </div>
        <div class="grow"></div>
        <button class="icon-btn" title={t('shaderOptions.resetAll')} aria-label={t('shaderOptions.resetAll')} disabled={changedCount === 0} onclick={resetAll}><Icon name="history" size={16} /></button>
        <button class="icon-btn" title={t('modConfig.reload')} aria-label={t('modConfig.reload')} onclick={reload}><Icon name="refresh" size={16} /></button>
        <button class="icon-btn" title={t('content.openFolder')} aria-label={t('content.openFolder')} onclick={() => call('shell.openFolder', { kind: 'instanceSub', id: instanceId, sub: 'shaderpacks' })}><Icon name="folder" size={16} /></button>
        {#if dirty}
          <button class="btn btn-quiet sm" onclick={discard}>{t('modConfig.discard')}</button>
        {/if}
        <button class="btn btn-primary sm" disabled={!dirty || saving} onclick={save}><Icon name="check" size={14} />{t('common.save')}</button>
      </header>

      {#if running}
        <div class="notice"><Icon name="warning" size={14} /><span>{t('shaderOptions.running')}</span></div>
      {/if}

      {#if !query}
        <nav class="crumbs" aria-label={t('shaderOptions.menu')}>
          {#each path as id, index (index)}
            {#if index > 0}<Icon name="chevronRight" size={12} />{/if}
            <button class="crumb" class:current={index === path.length - 1} disabled={index === path.length - 1} onclick={() => back(index)}>
              {id === '' ? t('shaderOptions.main') : (screens.get(id)?.label ?? id)}
            </button>
          {/each}
        </nav>
      {/if}

      <div class="body" bind:this={body}>
        {#if query}
          {#if matches.length === 0}
            <p class="hint">{t('shaderOptions.noMatches')}</p>
          {:else}
            <div class="grid single">
              {#each matches as option (option.name)}
                {@render entry(option.name, true)}
              {/each}
            </div>
          {/if}
        {:else if screen}
          {#if screen.comment}<p class="hint screen-hint">{screen.comment}</p>{/if}
          <div class="grid">
            {#each screen.items as item, index (index)}
              {@render entry(item, false)}
            {/each}
          </div>
        {/if}
      </div>
    {/if}
  </section>
</div>

<style>
  .shaders {
    flex-grow: 1;
    min-height: 0;
    display: grid;
    grid-template-columns: minmax(220px, 280px) 1fr;
    gap: 14px;
    padding-bottom: 18px;
  }
  .packs,
  .editor {
    min-height: 0;
    display: flex;
    flex-direction: column;
    border-radius: var(--radius-l);
    background: var(--panel);
  }
  .packs-head {
    display: flex;
    align-items: center;
    gap: 8px;
    padding: 14px 14px 8px;
  }
  .pack-list {
    flex-grow: 1;
    min-height: 0;
    overflow-y: auto;
    padding: 0 6px 8px;
    display: flex;
    flex-direction: column;
    gap: 2px;
  }
  .pack {
    display: flex;
    align-items: center;
    gap: 8px;
    min-height: 38px;
    padding: 6px 10px;
    border: 0;
    border-radius: var(--radius-m);
    background: transparent;
    color: var(--text-strong);
    text-align: left;
    cursor: pointer;
    flex-shrink: 0;
  }
  .pack:hover {
    background: var(--hover);
  }
  .pack.active {
    background: var(--accent-soft);
    box-shadow: inset 0 0 0 1px var(--accent-ring);
  }
  .pack.busy {
    opacity: 0.6;
  }
  .pack-name {
    flex-grow: 1;
    min-width: 0;
    font-size: 13.5px;
    font-weight: 600;
  }
  .sk-line {
    height: 12px;
  }
  .editor {
    overflow: hidden;
  }
  .editor-head {
    display: flex;
    align-items: center;
    gap: 8px;
    padding: 12px 14px;
    border-bottom: 1px solid var(--line);
  }
  .title {
    min-width: 0;
    display: flex;
    flex-direction: column;
    gap: 2px;
  }
  .name {
    font-size: 15px;
    font-weight: 700;
    color: var(--text-strong);
  }
  .path {
    font-size: 11.5px;
    color: var(--muted-2);
  }
  .notice {
    display: flex;
    align-items: center;
    gap: 8px;
    margin: 10px 14px 0;
    padding: 8px 12px;
    border-radius: var(--radius-m);
    background: color-mix(in srgb, var(--yellow) 12%, transparent);
    color: var(--yellow);
    font-size: 12.5px;
  }
  .crumbs {
    display: flex;
    align-items: center;
    flex-wrap: wrap;
    gap: 4px;
    padding: 10px 14px 0;
    color: var(--faint);
  }
  .crumb {
    padding: 4px 8px;
    border: 0;
    border-radius: var(--radius-s);
    background: transparent;
    color: var(--muted);
    font-family: var(--display);
    font-size: 14px;
    font-weight: 600;
    letter-spacing: 0.04em;
    text-transform: uppercase;
    cursor: pointer;
  }
  .crumb:not(:disabled):hover {
    background: var(--hover);
    color: var(--text-strong);
  }
  .crumb.current {
    color: var(--text-strong);
    cursor: default;
  }
  .body {
    flex-grow: 1;
    min-height: 0;
    overflow-y: auto;
    padding: 10px 14px 18px;
  }
  .screen-hint {
    margin: 0 0 10px;
  }
  .grid {
    display: grid;
    grid-template-columns: repeat(2, minmax(0, 1fr));
    gap: 6px 12px;
    align-items: start;
  }
  .grid.single {
    grid-template-columns: minmax(0, 1fr);
  }
  @media (max-width: 1100px) {
    .grid {
      grid-template-columns: minmax(0, 1fr);
    }
    .spacer {
      display: none;
    }
  }
  .spacer {
    min-height: 12px;
  }
  .opt {
    display: flex;
    align-items: center;
    gap: 14px;
    min-height: 52px;
    padding: 8px 12px;
    border: 0;
    border-radius: var(--radius-m);
    background: rgba(255, 255, 255, 0.035);
    color: var(--text);
    text-align: left;
  }
  .opt.changed {
    box-shadow: inset 0 0 0 1px var(--accent-ring);
  }
  .opt.link {
    cursor: pointer;
    color: var(--muted);
  }
  .opt.link:hover {
    background: var(--hover);
    color: var(--text-strong);
  }
  .opt-text {
    min-width: 0;
    flex-grow: 1;
    display: flex;
    flex-direction: column;
    align-items: flex-start;
    gap: 3px;
  }
  .opt-name {
    display: flex;
    align-items: center;
    gap: 7px;
    font-size: 13.5px;
    font-weight: 600;
    color: var(--text-strong);
  }
  .dot {
    width: 6px;
    height: 6px;
    border-radius: 3px;
    background: var(--accent-light);
    flex-shrink: 0;
  }
  .opt-desc {
    display: -webkit-box;
    -webkit-line-clamp: 2;
    line-clamp: 2;
    -webkit-box-orient: vertical;
    overflow: hidden;
    font-size: 11.5px;
    line-height: 1.4;
    color: var(--muted);
  }
  .place {
    padding: 0;
    border: 0;
    background: none;
    color: var(--accent-text);
    font-size: 11px;
    cursor: pointer;
  }
  .default {
    padding: 0;
    border: 0;
    background: none;
    color: var(--accent-text);
    font-size: 11.5px;
    cursor: pointer;
  }
  .default:hover,
  .place:hover {
    text-decoration: underline;
  }
  .opt-control {
    flex-shrink: 0;
    display: flex;
    align-items: center;
  }
  .static {
    font-size: 12.5px;
    color: var(--muted);
  }
  .slider {
    width: 220px;
    display: flex;
    align-items: center;
    gap: 10px;
  }
  .slider-value {
    min-width: 54px;
    text-align: right;
    font-size: 12.5px;
    font-variant-numeric: tabular-nums;
    color: var(--text-strong);
    white-space: nowrap;
    overflow: hidden;
    text-overflow: ellipsis;
    max-width: 90px;
  }
  input[type='range'] {
    -webkit-appearance: none;
    appearance: none;
    flex-grow: 1;
    min-width: 0;
    height: 6px;
    border-radius: 3px;
    outline: none;
    cursor: pointer;
  }
  input[type='range']::-webkit-slider-thumb {
    -webkit-appearance: none;
    width: 16px;
    height: 16px;
    border-radius: 8px;
    background: #fff;
    box-shadow: 0 2px 6px rgba(0, 0, 0, 0.4);
  }
  input[type='range']:focus-visible::-webkit-slider-thumb {
    box-shadow: 0 0 0 3px var(--accent-ring);
  }
  .empty {
    flex-grow: 1;
    display: flex;
    flex-direction: column;
    align-items: center;
    justify-content: center;
    gap: 8px;
    padding: 24px;
    text-align: center;
    color: var(--muted-2);
  }
  .empty.small {
    font-size: 12.5px;
  }
  .empty h2 {
    margin: 4px 0 0;
    font-family: var(--display);
    font-size: 20px;
    text-transform: uppercase;
    color: var(--text-strong);
  }
  .empty p {
    margin: 0;
    max-width: 360px;
    font-size: 13px;
    line-height: 1.5;
  }
  .empty-icon {
    width: 44px;
    height: 44px;
    border-radius: 50%;
    display: inline-flex;
    align-items: center;
    justify-content: center;
    background: rgba(255, 255, 255, 0.06);
    color: var(--muted);
  }
</style>
