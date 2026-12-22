<script lang="ts">
  import { onDestroy, tick, untrack, type Snippet } from 'svelte';
  import { app } from '../stores/app.svelte';
  import { t } from '../i18n';
  import { ago, bytes } from '../util/format';
  import { fadeOnly, DUR } from '../util/motion';
  import Icon from './Icon.svelte';
  import Toggle from './Toggle.svelte';
  import Select from './Select.svelte';
  import Segmented from './Segmented.svelte';
  import { humanize, parseConfig, updateConfig, validateValue, type ConfigCategory, type ConfigEntry, type ConfigModel } from '../util/modConfig';
  import type { ConfigSource, ModConfigBackup, ModConfigDocument } from '../types';

  // Editor für eine Einstellungsdatei: Formular oder Text, mit Sicherungen. Liefert "adapt" Kategorien, gibt es zusätzlich die Smart-Ansicht. Woher die Datei kommt, bestimmt "source".
  let {
    doc = $bindable(),
    source,
    title,
    mode = $bindable('form'),
    dirty = $bindable(false),
    query = '',
    onclearquery,
    active = true,
    notice = null,
    adapt,
    encode = (_, value) => value,
    toolbar,
    onsaved
  }: {
    doc: ModConfigDocument;
    source: ConfigSource;
    title: string;
    mode?: 'smart' | 'form' | 'text';
    dirty?: boolean;
    query?: string;
    onclearquery?: () => void;
    active?: boolean;
    notice?: string | null;
    adapt?: (model: ConfigModel) => ConfigModel;
    encode?: (entry: ConfigEntry, value: string) => string;
    toolbar?: Snippet;
    onsaved?: (doc: ModConfigDocument) => void;
  } = $props();

  let text = $state(untrack(() => doc.text));
  let saving = $state(false);
  let drafts = $state<Record<string, string>>({});
  let backups = $state<ModConfigBackup[] | null>(null);
  let backupsOpen = $state(false);
  let flash = $state<number | null>(null);
  let editor: HTMLTextAreaElement | undefined = $state();
  let formBody: HTMLElement | undefined = $state();
  let backupsBox: HTMLElement | undefined = $state();

  const parsed = $derived.by(() => {
    const model = parseConfig(doc.format, text);
    return model && adapt ? adapt(model) : model;
  });
  const model = $derived(parsed && parsed.entries.some((e) => e.editable) ? parsed : null);
  const invalid = $derived(Object.keys(drafts).length > 0);
  const categories = $derived(model?.categories ?? []);
  // Ohne Kategorien (oder wenn die Datei gerade nicht lesbar ist) fällt Smart auf das Formular zurück.
  const view = $derived(!model ? 'text' : mode === 'smart' && !categories.length ? 'form' : mode);
  let picked = $state<string | null>(null);
  const category = $derived(categories.find((c) => c.id === picked) ?? categories[0]);
  const nameOf = (entry: ConfigEntry) => entry.label ?? humanize(entry.key);

  $effect(() => {
    dirty = text !== doc.text || invalid;
  });
  onDestroy(() => (dirty = false));

  const shownEntries = $derived.by(() => {
    if (!model) {
      return [];
    }
    if (!query) {
      return model.entries;
    }
    return model.entries.filter((e) => (e.key + ' ' + nameOf(e) + ' ' + e.comment + ' ' + e.value + ' ' + e.section).toLowerCase().includes(query));
  });

  const groups = $derived.by(() => {
    const order = model ? ['', ...model.sections.filter((s) => s !== '')] : [];
    const map = new Map<string, ConfigEntry[]>();
    for (const entry of shownEntries) {
      const list = map.get(entry.section) ?? [];
      list.push(entry);
      map.set(entry.section, list);
    }
    return order.filter((s) => map.has(s)).map((s) => ({ section: s, entries: map.get(s)! }));
  });


  const entriesOf = (c: ConfigCategory) => c.keys.flatMap((key) => shownEntries.filter((e) => e.key === key));
  // Die Suche geht über alle Kategorien, sonst ist nur die gewählte zu sehen.
  const smartGroups = $derived(
    (query ? categories.filter((c) => !c.shortcut) : category ? [category] : []).map((c) => ({ category: c, entries: entriesOf(c) })).filter((g) => g.entries.length > 0)
  );

  function pick(id: string) {
    picked = id;
    onclearquery?.();
    formBody?.scrollTo({ top: 0 });
  }

  function show(next: ModConfigDocument) {
    doc = next;
    text = next.text;
    drafts = {};
  }

  export function confirmDiscard(next: () => void) {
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


  export async function reveal(line: number) {
    await tick();
    const index = line - 1;
    if (mode === 'form' && model) {
      const target = [...model.entries].filter((e) => e.line >= index).sort((a, b) => a.line - b.line)[0] ?? model.entries.at(-1);
      const el = target ? formBody?.querySelector<HTMLElement>(`[data-line="${target.line}"]`) : null;
      if (el) {
        el.scrollIntoView({ block: 'center', behavior: 'smooth' });
        flash = target!.line;
        setTimeout(() => (flash = null), 1600);
        return;
      }
    }
    if (editor) {
      const lines = text.split('\n');
      const start = lines.slice(0, index).reduce((n, l) => n + l.length + 1, 0);
      editor.focus();
      editor.setSelectionRange(start, start + (lines[index]?.length ?? 0));
      const lineHeight = parseFloat(getComputedStyle(editor).lineHeight) || 18;
      editor.scrollTop = Math.max(0, index * lineHeight - editor.clientHeight / 2);
    }
  }


  function setValue(entry: ConfigEntry, value: string) {
    const problem = validateValue(entry, value);
    if (problem) {
      drafts[entry.id] = value;
      return;
    }
    delete drafts[entry.id];
    text = updateConfig(doc.format, text, entry, encode(entry, value));
  }

  function problemOf(entry: ConfigEntry): string | null {
    const draft = drafts[entry.id];
    if (draft === undefined) {
      return null;
    }
    const problem = validateValue(entry, draft);
    if (problem === 'range') {
      return entry.min !== undefined && entry.max !== undefined
        ? t('modConfig.errors.range', { min: entry.min, max: entry.max })
        : entry.min !== undefined
          ? t('modConfig.errors.min', { min: entry.min })
          : t('modConfig.errors.max', { max: entry.max ?? 0 });
    }
    return problem ? t(`modConfig.errors.${problem}`) : null;
  }


  async function save() {
    if (!dirty || invalid || saving) {
      return;
    }
    saving = true;
    try {
      const next = await source.save(text, doc.version);
      show(next);
      backups = null;
      app.toast(t('modConfig.saved'), 'success');
      onsaved?.(next);
    } catch (e) {
      app.error(e);
    } finally {
      saving = false;
    }
  }

  function discard() {
    text = doc.text;
    drafts = {};
  }

  function reload() {
    confirmDiscard(async () => {
      try {
        show(await source.read());
      } catch (e) {
        app.error(e);
      }
    });
  }

  async function toggleBackups() {
    backupsOpen = !backupsOpen;
    if (backupsOpen && backups === null) {
      try {
        backups = await source.backups();
      } catch (e) {
        backups = [];
        app.error(e);
      }
    }
  }

  function restore(backup: ModConfigBackup) {
    backupsOpen = false;
    app.dialog = {
      kind: 'confirm',
      data: {
        title: t('modConfig.restoreTitle'),
        text: t('modConfig.restoreText', { when: ago(backup.at) }),
        confirm: t('modConfig.restore'),
        icon: 'history',
        onconfirm: async () => {
          try {
            const next = await source.restore(backup.id);
            show(next);
            backups = null;
            app.toast(t('modConfig.restored'), 'success');
            onsaved?.(next);
          } catch (e) {
            app.error(e);
          }
        }
      }
    };
  }

  function revealFile() {
    source.reveal?.().catch((e) => app.error(e));
  }

  function onEditorKey(e: KeyboardEvent) {
    if (e.key === 'Tab' && editor) {
      e.preventDefault();
      const start = editor.selectionStart;
      const end = editor.selectionEnd;
      text = text.slice(0, start) + '\t' + text.slice(end);
      tick().then(() => editor?.setSelectionRange(start + 1, start + 1));
    }
  }

  function onPointer(e: PointerEvent) {
    if (backupsOpen && backupsBox && !backupsBox.contains(e.target as Node)) {
      backupsOpen = false;
    }
  }

  function onKey(e: KeyboardEvent) {
    if (!active) {
      return;
    }
    if (e.key === 'Escape' && backupsOpen) {
      backupsOpen = false;
      return;
    }
    if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 's') {
      e.preventDefault();
      save();
    }
  }

  function isDefault(entry: ConfigEntry) {
    return entry.defaultValue === undefined || entry.defaultValue === entry.value;
  }
</script>

<svelte:window onkeydown={onKey} onpointerdown={onPointer} />

<header class="editor-head">
  <div class="title">
    <span class="name truncate">{title}</span>
    <span class="path truncate">{doc.path} · {bytes(text.length)} · {t('modConfig.changed', { when: ago(doc.modified) })}</span>
  </div>
  <div class="grow"></div>
  {@render toolbar?.()}
  {#if model}
    <Segmented
      bind:value={mode}
      label={t('modConfig.view')}
      options={[
        ...(categories.length ? [{ value: 'smart' as const, label: t('modConfig.smart') }] : []),
        { value: 'form', label: t('modConfig.form') },
        { value: 'text', label: t('modConfig.text') }
      ]} />
  {/if}
  <div class="backups" bind:this={backupsBox}>
    <button class="icon-btn" title={t('modConfig.backups')} aria-label={t('modConfig.backups')} aria-expanded={backupsOpen} onclick={toggleBackups}><Icon name="history" size={16} /></button>
    {#if backupsOpen}
      <div class="menu backups-menu" role="menu" transition:fadeOnly={{ duration: DUR.fast }}>
        {#if backups === null}
          <span class="menu-note">{t('common.loading')}</span>
        {:else if backups.length === 0}
          <span class="menu-note">{t('modConfig.noBackups')}</span>
        {:else}
          {#each backups as backup (backup.id)}
            <button class="menu-item" role="menuitem" onclick={() => restore(backup)}>
              <Icon name="clock" size={14} />{ago(backup.at)}<span class="grow"></span><span class="dim">{bytes(backup.size)}</span>
            </button>
          {/each}
        {/if}
      </div>
    {/if}
  </div>
  <button class="icon-btn" title={t('modConfig.reload')} aria-label={t('modConfig.reload')} onclick={reload}><Icon name="refresh" size={16} /></button>
  {#if source.reveal}
    <button class="icon-btn" title={t('modConfig.reveal')} aria-label={t('modConfig.reveal')} onclick={revealFile}><Icon name="folder" size={16} /></button>
  {/if}
  {#if dirty}
    <button class="btn btn-quiet sm" onclick={discard}>{t('modConfig.discard')}</button>
  {/if}
  <button class="btn btn-primary sm" disabled={!dirty || invalid || saving} onclick={save}><Icon name="check" size={14} />{t('common.save')}</button>
</header>

{#if notice}
  <div class="notice"><Icon name="warning" size={14} /><span>{notice}</span></div>
{/if}

{#snippet filterNote()}
  {#if model && query && shownEntries.length < model.entries.length}
    <div class="filter-note">
      {t('modConfig.filtered', { shown: shownEntries.length, total: model.entries.length })}
      <button class="btn btn-quiet sm" onclick={onclearquery}>{t('modConfig.showAll')}</button>
    </div>
  {/if}
{/snippet}

{#snippet row(entry: ConfigEntry)}
  {@const problem = problemOf(entry)}
  <div class="entry" class:flash={flash === entry.line} data-line={entry.line}>
    <div class="entry-text">
      <span class="entry-name">{nameOf(entry)}<span class="entry-key">{entry.key}</span></span>
      {#if entry.comment}<span class="entry-desc">{entry.comment}</span>{/if}
      {#if problem}<span class="error-text">{problem}</span>{/if}
      {#if !isDefault(entry)}
        <button class="default" onclick={() => setValue(entry, entry.defaultValue!)}>{t('modConfig.default', { value: entry.defaultValue! })}</button>
      {/if}
    </div>
    <div class="entry-control">
      {#if entry.kind === 'bool'}
        <Toggle checked={entry.value === 'true'} label={nameOf(entry)} onchange={(v) => setValue(entry, v ? 'true' : 'false')} />
      {:else if entry.kind === 'enum'}
        <Select value={entry.value} label={nameOf(entry)} width="200px" size="sm" options={(entry.options ?? []).map((o) => ({ value: o, label: entry.optionLabels?.[o] ?? o }))} onchange={(v) => v && setValue(entry, v)} />
      {:else if entry.kind === 'number'}
        <label class="field small number" class:invalid={!!problem}>
          <input
            inputmode="decimal"
            value={drafts[entry.id] ?? entry.value}
            aria-label={nameOf(entry)}
            oninput={(e) => setValue(entry, (e.currentTarget as HTMLInputElement).value)} />
          {#if entry.min !== undefined && entry.max !== undefined}<span class="range">{entry.min}–{entry.max}</span>{/if}
        </label>
      {:else if entry.kind === 'string' || entry.kind === 'list'}
        <label class="field small text" class:invalid={!!problem} class:mono={entry.kind === 'list'}>
          <input
            value={drafts[entry.id] ?? entry.value}
            aria-label={nameOf(entry)}
            spellcheck="false"
            oninput={(e) => setValue(entry, (e.currentTarget as HTMLInputElement).value)} />
        </label>
      {:else}
        <button class="raw" title={t('modConfig.rawHint')} onclick={() => { mode = 'text'; reveal(entry.line + 1); }}>
          <span class="truncate">{entry.value.replace(/\s+/g, ' ')}</span><Icon name="edit" size={12} />
        </button>
      {/if}
    </div>
  </div>
{/snippet}

{#if view === 'smart'}
  <div class="smart">
    <nav class="categories" aria-label={t('modConfig.categories')}>
      {#each categories as c (c.id)}
        {@const hits = entriesOf(c).length}
        <button class="category" class:on={!query && c.id === category?.id} class:split={c.shortcut} aria-current={!query && c.id === category?.id ? 'true' : undefined} disabled={!!query && hits === 0} onclick={() => pick(c.id)}>
          <Icon name={c.icon} size={16} />
          <span class="truncate grow">{c.label}</span>
          {#if entriesOf(c).some((e) => drafts[e.id] !== undefined)}<Icon name="warning" size={14} />{/if}
          {#if !c.shortcut}<span class="hits">{hits}</span>{/if}
        </button>
      {/each}
    </nav>
    <div class="form" bind:this={formBody}>
      {@render filterNote()}
      {#each smartGroups as group (group.category.id)}
        <section class="smart-group">
          <h3 class="smart-title">{group.category.label}</h3>
          {#if !query}<p class="panel-hint">{group.category.hint}</p>{/if}
          <div class="card">
            {#each group.entries as entry (entry.id)}
              {@render row(entry)}
            {/each}
          </div>
        </section>
      {/each}
    </div>
  </div>
{:else if view === 'form' && model}
  <div class="form" bind:this={formBody}>
    {@render filterNote()}
    {#each groups as group (group.section)}
      <div class="group">
        {#if group.section}
          <h3 class="group-title" title={group.section}>{adapt ? group.section : humanize(group.section.split('.').at(-1) ?? group.section)}{#if !adapt}<span class="group-path">{group.section}</span>{/if}</h3>
        {/if}
        {#each group.entries as entry (entry.id)}
          {@render row(entry)}
        {/each}
      </div>
    {/each}
  </div>
{:else}
  {#if !parsed && doc.format === 'json5'}
    <div class="notice soft"><Icon name="info" size={14} /><span>{t('modConfig.textOnly')}</span></div>
  {:else if !parsed && doc.format === 'json'}
    <div class="notice soft"><Icon name="info" size={14} /><span>{t('modConfig.jsonBroken')}</span></div>
  {/if}
  <textarea class="code" bind:this={editor} bind:value={text} spellcheck="false" aria-label={t('modConfig.text')} onkeydown={onEditorKey}></textarea>
{/if}

<style>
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
    font-family: var(--mono);
    font-size: 11px;
    color: var(--muted-2);
  }
  .backups {
    position: relative;
  }
  .backups-menu {
    position: absolute;
    right: 0;
    top: calc(100% + 6px);
    z-index: 20;
    min-width: 220px;
    max-height: 300px;
    overflow-y: auto;
  }
  .menu-note {
    display: block;
    padding: 10px 12px;
    font-size: 12.5px;
    color: var(--muted-2);
  }
  .menu-item .dim {
    color: var(--muted-2);
    font-size: 11.5px;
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
  .notice.soft {
    background: rgba(255, 255, 255, 0.05);
    color: var(--muted);
    margin-bottom: 10px;
  }
  .smart {
    flex-grow: 1;
    min-height: 0;
    display: flex;
  }
  .smart .form {
    min-width: 0;
    padding: 18px 20px;
  }
  .categories {
    width: 220px;
    flex-shrink: 0;
    padding: 12px 10px;
    border-right: 1px solid var(--line);
    overflow-y: auto;
    display: flex;
    flex-direction: column;
    gap: 2px;
  }
  .category {
    flex-shrink: 0;
    height: 38px;
    padding: 0 10px;
    border: 0;
    border-radius: var(--radius-m);
    background: none;
    color: var(--muted);
    font-size: 13.5px;
    font-weight: 600;
    text-align: left;
    cursor: pointer;
    display: flex;
    align-items: center;
    gap: 10px;
  }
  .category.split {
    margin-bottom: 10px;
  }
  .category:hover:not(:disabled, .on) {
    background: var(--hover);
    color: var(--text-strong);
  }
  .category.on {
    background: var(--accent-soft);
    color: var(--text-strong);
  }
  .category:disabled {
    opacity: 0.4;
    cursor: default;
  }
  .hits {
    font-size: 11.5px;
    font-variant-numeric: tabular-nums;
    color: var(--muted-2);
  }
  .smart-group + .smart-group {
    margin-top: 22px;
  }
  .smart-title {
    margin: 0 0 4px;
    font-family: var(--display);
    font-size: 18px;
    font-weight: 700;
    letter-spacing: 0.04em;
    text-transform: uppercase;
    color: var(--text-strong);
  }
  .card {
    margin-top: 12px;
    padding: 2px 16px;
    border-radius: var(--radius-l);
    background: rgba(255, 255, 255, 0.025);
    box-shadow: inset 0 0 0 1px var(--line);
  }
  .card .entry {
    padding: 12px 8px;
  }
  .card .entry:first-child {
    border-top-color: transparent;
  }
  .form {
    flex-grow: 1;
    min-height: 0;
    overflow-y: auto;
    padding: 6px 14px 18px;
  }
  .filter-note {
    display: flex;
    align-items: center;
    gap: 8px;
    padding: 8px 0;
    font-size: 12.5px;
    color: var(--muted);
  }
  .group-title {
    position: sticky;
    top: -6px;
    z-index: 1;
    display: flex;
    align-items: baseline;
    gap: 10px;
    margin: 0;
    padding: 12px 0 6px;
    background: var(--panel);
    font-family: var(--display);
    font-size: 16px;
    font-weight: 700;
    letter-spacing: 0.04em;
    text-transform: uppercase;
    color: var(--text-strong);
  }
  .group-path {
    font-family: var(--mono);
    font-size: 10.5px;
    font-weight: 400;
    letter-spacing: 0;
    text-transform: none;
    color: var(--faint);
  }
  .entry {
    display: flex;
    align-items: center;
    gap: 16px;
    padding: 10px 8px;
    margin: 0 -8px;
    border-radius: var(--radius-m);
    border-top: 1px solid var(--line);
    transition: background-color 0.4s ease;
  }
  .entry.flash {
    background: var(--accent-soft);
  }
  .entry-text {
    min-width: 0;
    flex-grow: 1;
    display: flex;
    flex-direction: column;
    align-items: flex-start;
    gap: 3px;
  }
  .entry-name {
    display: flex;
    align-items: baseline;
    flex-wrap: wrap;
    gap: 0 8px;
    font-size: 13.5px;
    font-weight: 600;
    color: var(--text-strong);
  }
  .entry-key {
    font-family: var(--mono);
    font-size: 10.5px;
    font-weight: 400;
    color: var(--faint);
  }
  .entry-desc {
    font-size: 12px;
    line-height: 1.45;
    color: var(--muted);
  }
  .default {
    padding: 0;
    border: 0;
    background: none;
    color: var(--accent-text);
    font-size: 11.5px;
    cursor: pointer;
  }
  .default:hover {
    text-decoration: underline;
  }
  .entry-control {
    flex-shrink: 0;
    display: flex;
    align-items: center;
  }
  .field.small {
    height: 32px;
    padding: 0 10px;
  }
  .field.small input {
    font-size: 13px;
  }
  .field.number {
    width: 150px;
  }
  .field.number input {
    font-variant-numeric: tabular-nums;
  }
  .field.text {
    width: 240px;
  }
  .field.mono input {
    font-family: var(--mono);
    font-size: 12px;
  }
  .range {
    font-family: var(--mono);
    font-size: 10.5px;
    color: var(--faint);
    white-space: nowrap;
  }
  .raw {
    max-width: 240px;
    display: inline-flex;
    align-items: center;
    gap: 6px;
    height: 32px;
    padding: 0 10px;
    border: 0;
    border-radius: var(--radius-m);
    background: rgba(255, 255, 255, 0.05);
    color: var(--muted);
    font-family: var(--mono);
    font-size: 11.5px;
    cursor: pointer;
  }
  .raw:hover {
    color: var(--text-strong);
    background: var(--hover);
  }
  .code {
    flex-grow: 1;
    min-height: 0;
    margin: 0;
    padding: 14px;
    border: 0;
    outline: none;
    resize: none;
    background: transparent;
    color: var(--text);
    font-family: var(--mono);
    font-size: 12.5px;
    line-height: 1.55;
    tab-size: 4;
    white-space: pre;
    overflow: auto;
  }
</style>
