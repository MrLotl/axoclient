<script lang="ts">
  import { onMount, tick } from 'svelte';
  import { app } from '../../lib/stores/app.svelte';
  import { call } from '../../lib/bridge/bridge';
  import { t } from '../../lib/i18n';
  import { ago, bytes } from '../../lib/util/format';
  import { fadeOnly, DUR } from '../../lib/util/motion';
  import type { PageSearch } from '../../lib/stores/pageSearch.svelte';
  import Icon from '../../lib/components/Icon.svelte';
  import Toggle from '../../lib/components/Toggle.svelte';
  import Select from '../../lib/components/Select.svelte';
  import Segmented from '../../lib/components/Segmented.svelte';
  import { humanize, parseConfig, updateConfig, validateValue, type ConfigEntry } from '../../lib/util/modConfig';
  import type { ModConfigBackup, ModConfigDocument, ModConfigFile, ModConfigHit } from '../../lib/types';

  let { instanceId, search, active = true }: { instanceId: string; search: PageSearch; active?: boolean } = $props();

  let files = $state<ModConfigFile[]>([]);
  let loaded = $state(false);
  let doc = $state<ModConfigDocument | null>(null);
  let text = $state('');
  let opening = $state<string | null>(null);
  let mode = $state<'form' | 'text'>('form');
  let saving = $state(false);
  let drafts = $state<Record<string, string>>({});
  let hits = $state<ModConfigHit[]>([]);
  let searching = $state(false);
  let backups = $state<ModConfigBackup[] | null>(null);
  let backupsOpen = $state(false);
  let flash = $state<number | null>(null);
  let editor: HTMLTextAreaElement | undefined = $state();
  let formBody: HTMLElement | undefined = $state();
  let backupsBox: HTMLElement | undefined = $state();

  const query = $derived(search.query.trim().toLowerCase());

  const running = $derived(app.running.includes(instanceId));
  const parsed = $derived(doc ? parseConfig(doc.format, text) : null);
  const model = $derived(parsed && parsed.entries.some((e) => e.editable) ? parsed : null);
  const dirty = $derived(!!doc && text !== doc.text);
  const invalid = $derived(Object.keys(drafts).length > 0);
  const current = $derived(doc ? files.find((f) => f.path === doc!.path) ?? null : null);

  const shownFiles = $derived(
    files.filter((f) => !query || f.path.toLowerCase().includes(query) || (f.modName ?? '').toLowerCase().includes(query) || hits.some((h) => h.path === f.path))
  );

  interface FileGroup {
    key: string;
    title: string;
    iconUrl: string | null;
    mod: boolean;
    files: ModConfigFile[];
  }

  let expanded = $state<Record<string, boolean>>({});

  const fileGroups = $derived.by(() => {
    const map = new Map<string, FileGroup>();
    for (const file of shownFiles) {
      const parts = file.path.split('/');
      const folder = parts.length > 2 ? parts[1]! : null;
      const key = file.modName ? `mod:${file.modName}` : folder ? `dir:${folder}` : 'other';
      const title = file.modName ?? folder ?? t('modConfig.otherFiles');
      const group = map.get(key) ?? { key, title, iconUrl: file.iconUrl, mod: !!file.modName, files: [] };
      group.files.push(file);
      map.set(key, group);
    }
    const rank = (g: FileGroup) => (g.mod ? 0 : g.key === 'other' ? 2 : 1);
    return [...map.values()].sort((a, b) => rank(a) - rank(b) || a.title.localeCompare(b.title));
  });

  function isExpanded(group: FileGroup) {
    if (query) {
      return true;
    }
    return expanded[group.key] ?? (group.files.length <= 3 || group.files.some((f) => f.path === doc?.path));
  }

  function toggleGroup(group: FileGroup) {
    expanded[group.key] = !isExpanded(group);
  }

  function shortName(path: string) {
    const parts = path.split('/');
    return parts.length > 2 ? parts.slice(2).join('/') : parts.at(-1) ?? path;
  }

  const shownEntries = $derived.by(() => {
    if (!model) {
      return [];
    }
    if (!query) {
      return model.entries;
    }
    return model.entries.filter((e) => (e.key + ' ' + humanize(e.key) + ' ' + e.comment + ' ' + e.value + ' ' + e.section).toLowerCase().includes(query));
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

  async function load() {
    try {
      files = await call<ModConfigFile[]>('modConfig.list', { id: instanceId });
    } catch (e) {
      app.error(e);
    } finally {
      loaded = true;
    }
  }

  onMount(load);

  let searchTimer: ReturnType<typeof setTimeout> | undefined;
  $effect(() => {
    const q = query;
    clearTimeout(searchTimer);
    if (q.length < 2) {
      hits = [];
      searching = false;
      return;
    }
    searching = true;
    searchTimer = setTimeout(async () => {
      try {
        const found = await call<ModConfigHit[]>('modConfig.search', { id: instanceId, query: q });
        if (q === query) {
          hits = found;
        }
      } catch (e) {
        app.error(e);
      } finally {
        searching = false;
      }
    }, 250);
  });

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

  async function open(path: string, line: number | null = null) {
    if (doc?.path === path) {
      if (line !== null) {
        await reveal(line);
      }
      return;
    }
    confirmDiscard(async () => {
      opening = path;
      backups = null;
      backupsOpen = false;
      try {
        const next = await call<ModConfigDocument>('modConfig.read', { id: instanceId, path });
        doc = next;
        text = next.text;
        drafts = {};
        if (!parseConfig(next.format, next.text)) {
          mode = 'text';
        }
        if (line !== null) {
          await reveal(line);
        }
      } catch (e) {
        app.error(e);
      } finally {
        opening = null;
      }
    });
  }

  async function reveal(line: number) {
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
    text = updateConfig(doc!.format, text, entry, value);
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
    if (!doc || !dirty || invalid) {
      return;
    }
    saving = true;
    try {
      const next = await call<ModConfigDocument>('modConfig.save', { id: instanceId, path: doc.path, text, version: doc.version });
      doc = next;
      text = next.text;
      backups = null;
      app.toast(t('modConfig.saved'));
      files = files.map((f) => (f.path === next.path ? { ...f, modified: next.modified } : f));
    } catch (e) {
      app.error(e);
    } finally {
      saving = false;
    }
  }

  function discard() {
    if (doc) {
      text = doc.text;
      drafts = {};
    }
  }

  async function reload() {
    if (!doc) {
      return;
    }
    const path = doc.path;
    confirmDiscard(async () => {
      try {
        const next = await call<ModConfigDocument>('modConfig.read', { id: instanceId, path });
        doc = next;
        text = next.text;
        drafts = {};
      } catch (e) {
        app.error(e);
      }
    });
  }

  async function toggleBackups() {
    backupsOpen = !backupsOpen;
    if (backupsOpen && doc && backups === null) {
      try {
        backups = await call<ModConfigBackup[]>('modConfig.backups', { id: instanceId, path: doc.path });
      } catch (e) {
        backups = [];
        app.error(e);
      }
    }
  }

  function restore(backup: ModConfigBackup) {
    if (!doc) {
      return;
    }
    const path = doc.path;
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
            const next = await call<ModConfigDocument>('modConfig.restore', { id: instanceId, path, backup: backup.id });
            doc = next;
            text = next.text;
            drafts = {};
            backups = null;
            app.toast(t('modConfig.restored'));
          } catch (e) {
            app.error(e);
          }
        }
      }
    };
  }

  function revealFile() {
    if (doc) {
      call('modConfig.reveal', { id: instanceId, path: doc.path }).catch((e) => app.error(e));
    }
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
    if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 's' && doc) {
      e.preventDefault();
      save();
    }
  }

  function fileName(path: string) {
    return path.split('/').at(-1) ?? path;
  }

  function hitsFor(path: string) {
    return hits.filter((h) => h.path === path);
  }

  function isDefault(entry: ConfigEntry) {
    return entry.defaultValue === undefined || entry.defaultValue === entry.value;
  }
</script>

{#snippet groupIcon(group: { iconUrl: string | null; mod: boolean; key: string })}
  {#if group.iconUrl}
    <img class="file-icon" src={group.iconUrl} alt="" />
  {:else}
    <span class="file-icon none"><Icon name={group.mod ? 'puzzle' : group.key === 'other' ? 'wrench' : 'folder'} size={14} /></span>
  {/if}
{/snippet}

{#snippet fileHits(file: ModConfigFile)}
  {#each hitsFor(file.path).slice(0, 4) as hit (hit.line)}
    <button class="hit" onclick={() => open(file.path, hit.line)}>
      <span class="hit-line">{hit.line}</span><span class="hit-text truncate">{hit.text}</span>
    </button>
  {/each}
{/snippet}

<svelte:window onkeydown={onKey} onpointerdown={onPointer} />

<div class="configs">
  <aside class="files" aria-label={t('modConfig.files')}>
    <div class="files-head">
      <span class="section-label">{t('modConfig.files')}</span>
      {#if loaded}<span class="count-pill">{shownFiles.length}</span>{/if}
      <div class="grow"></div>
      {#if searching}<span class="spinner small" aria-label={t('common.loading')}></span>{/if}
      <button class="icon-btn small flat" title={t('modConfig.refresh')} aria-label={t('modConfig.refresh')} onclick={load}><Icon name="refresh" size={14} /></button>
    </div>
    {#if !loaded}
      <div class="file-list" aria-busy="true">
        {#each Array(8) as _, i (i)}
          <div class="file skel"><span class="skeleton file-icon" style="animation-delay: {i * 60}ms"></span><span class="skeleton sk-line" style="width: {[60, 45, 70, 52][i % 4]}%"></span></div>
        {/each}
      </div>
    {:else if files.length === 0}
      <div class="empty small"><Icon name="wrench" size={22} /><span>{t('modConfig.noFiles')}</span></div>
    {:else if shownFiles.length === 0}
      <div class="empty small"><Icon name="search" size={22} /><span>{t('modConfig.noMatches')}</span></div>
    {:else}
      <div class="file-list">
        {#each fileGroups as group (group.key)}
          {#if group.files.length === 1}
            {@const file = group.files[0]!}
            <button class="file" class:active={doc?.path === file.path} class:busy={opening === file.path} onclick={() => open(file.path)} title={file.path}>
              {@render groupIcon(group)}
              <span class="file-text">
                <span class="file-name truncate">{group.title}</span>
                <span class="file-path truncate">{group.key === 'other' ? fileName(file.path) : shortName(file.path)}</span>
              </span>
              <span class="chip">{file.format}</span>
            </button>
            {@render fileHits(file)}
          {:else}
            {@const groupOpen = isExpanded(group)}
            <button class="file group" aria-expanded={groupOpen} onclick={() => toggleGroup(group)} title={group.title}>
              {@render groupIcon(group)}
              <span class="file-text">
                <span class="file-name truncate">{group.title}</span>
                <span class="file-path">{t('modConfig.fileCount', { count: group.files.length })}</span>
              </span>
              <span class="chevron" class:open={groupOpen}><Icon name="chevronRight" size={14} /></span>
            </button>
            {#if groupOpen}
              <div class="children">
                {#each group.files as file (file.path)}
                  <button class="child" class:active={doc?.path === file.path} class:busy={opening === file.path} onclick={() => open(file.path)} title={file.path}>
                    <span class="child-name truncate">{group.key === 'other' ? fileName(file.path) : shortName(file.path)}</span>
                    <span class="chip small">{file.format}</span>
                  </button>
                  {@render fileHits(file)}
                {/each}
              </div>
            {/if}
          {/if}
        {/each}
      </div>
    {/if}
  </aside>

  <section class="editor" aria-label={t('modConfig.editor')}>
    {#if !doc}
      <div class="empty">
        <span class="empty-icon"><Icon name="wrench" size={22} /></span>
        <h2>{t('modConfig.pickTitle')}</h2>
        <p>{t('modConfig.pickText')}</p>
      </div>
    {:else}
      <header class="editor-head">
        <div class="title">
          <span class="name truncate">{current?.modName ?? fileName(doc.path)}</span>
          <span class="path truncate">{doc.path} · {bytes(text.length)} · {t('modConfig.changed', { when: ago(doc.modified) })}</span>
        </div>
        <div class="grow"></div>
        {#if model}
          <Segmented
            bind:value={mode}
            label={t('modConfig.view')}
            options={[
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
        <button class="icon-btn" title={t('modConfig.reveal')} aria-label={t('modConfig.reveal')} onclick={revealFile}><Icon name="folder" size={16} /></button>
        {#if dirty}
          <button class="btn btn-flat sm" onclick={discard}>{t('modConfig.discard')}</button>
        {/if}
        <button class="btn btn-accent sm" disabled={!dirty || invalid || saving} onclick={save}><Icon name="check" size={14} />{t('common.save')}</button>
      </header>

      {#if running}
        <div class="notice"><Icon name="warning" size={14} /><span>{t('modConfig.running')}</span></div>
      {/if}

      {#if mode === 'form' && model}
        <div class="form" bind:this={formBody}>
          {#if query && shownEntries.length < model.entries.length}
            <div class="filter-note">
              {t('modConfig.filtered', { shown: shownEntries.length, total: model.entries.length })}
              <button class="btn btn-flat sm" onclick={() => search.clear()}>{t('modConfig.showAll')}</button>
            </div>
          {/if}
          {#each groups as group (group.section)}
            <div class="group">
              {#if group.section}
                <h3 class="group-title" title={group.section}>{humanize(group.section.split('.').at(-1) ?? group.section)}<span class="group-path">{group.section}</span></h3>
              {/if}
              {#each group.entries as entry (entry.id)}
                {@const problem = problemOf(entry)}
                <div class="entry" class:flash={flash === entry.line} data-line={entry.line}>
                  <div class="entry-text">
                    <span class="entry-name">{humanize(entry.key)}<span class="entry-key">{entry.key}</span></span>
                    {#if entry.comment}<span class="entry-desc">{entry.comment}</span>{/if}
                    {#if problem}<span class="error-text">{problem}</span>{/if}
                    {#if !isDefault(entry)}
                      <button class="default" onclick={() => setValue(entry, entry.defaultValue!)}>{t('modConfig.default', { value: entry.defaultValue! })}</button>
                    {/if}
                  </div>
                  <div class="entry-control">
                    {#if entry.kind === 'bool'}
                      <Toggle checked={entry.value === 'true'} label={humanize(entry.key)} onchange={(v) => setValue(entry, v ? 'true' : 'false')} />
                    {:else if entry.kind === 'enum'}
                      <Select value={entry.value} label={humanize(entry.key)} width="200px" size="sm" options={(entry.options ?? []).map((o) => ({ value: o, label: o }))} onchange={(v) => v && setValue(entry, v)} />
                    {:else if entry.kind === 'number'}
                      <label class="field small number" class:invalid={!!problem}>
                        <input
                          inputmode="decimal"
                          value={drafts[entry.id] ?? entry.value}
                          aria-label={humanize(entry.key)}
                          oninput={(e) => setValue(entry, (e.currentTarget as HTMLInputElement).value)} />
                        {#if entry.min !== undefined && entry.max !== undefined}<span class="range">{entry.min}–{entry.max}</span>{/if}
                      </label>
                    {:else if entry.kind === 'string' || entry.kind === 'list'}
                      <label class="field small text" class:invalid={!!problem} class:mono={entry.kind === 'list'}>
                        <input
                          value={drafts[entry.id] ?? entry.value}
                          aria-label={humanize(entry.key)}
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
    {/if}
  </section>
</div>

<style>
  .configs {
    flex-grow: 1;
    min-height: 0;
    display: grid;
    grid-template-columns: minmax(260px, 340px) 1fr;
    gap: 14px;
    padding-bottom: 18px;
  }
  .files,
  .editor {
    min-height: 0;
    display: flex;
    flex-direction: column;
    border-radius: var(--radius-l);
    background: var(--panel);
  }
  .files-head {
    display: flex;
    align-items: center;
    gap: 8px;
    padding: 12px 12px 8px 14px;
  }
  .icon-btn.small {
    width: 28px;
    height: 28px;
  }
  .spinner.small {
    width: 14px;
    height: 14px;
  }
  .file-list {
    flex-grow: 1;
    min-height: 0;
    overflow-y: auto;
    padding: 0 6px 8px;
    display: flex;
    flex-direction: column;
    gap: 2px;
  }
  .file {
    display: flex;
    align-items: center;
    gap: 10px;
    padding: 7px 8px;
    border: 0;
    border-radius: var(--radius-m);
    background: transparent;
    color: var(--text);
    text-align: left;
    cursor: pointer;
    flex-shrink: 0;
  }
  .file:hover {
    background: var(--hover);
  }
  .file.active {
    background: var(--accent-soft);
    box-shadow: inset 0 0 0 1px var(--accent-ring);
  }
  .file.busy {
    opacity: 0.6;
  }
  .file.skel {
    cursor: default;
  }
  .file-icon {
    width: 26px;
    height: 26px;
    border-radius: var(--radius-s);
    flex-shrink: 0;
    object-fit: cover;
  }
  .file-icon.none {
    display: inline-flex;
    align-items: center;
    justify-content: center;
    background: rgba(255, 255, 255, 0.06);
    color: var(--muted);
  }
  .sk-line {
    height: 12px;
  }
  .file-text {
    min-width: 0;
    flex-grow: 1;
    display: flex;
    flex-direction: column;
    gap: 1px;
  }
  .file-name {
    font-size: 13px;
    font-weight: 600;
    color: var(--text-strong);
  }
  .file-path {
    font-family: var(--mono);
    font-size: 10.5px;
    color: var(--muted-2);
  }
  .chevron {
    display: inline-flex;
    color: var(--muted-2);
    transition: transform var(--dur-fast) ease;
  }
  .chevron.open {
    transform: rotate(90deg);
  }
  .children {
    display: flex;
    flex-direction: column;
    gap: 1px;
    margin: 0 0 4px 20px;
    padding-left: 10px;
    border-left: 1px solid var(--line);
  }
  .child {
    display: flex;
    align-items: center;
    gap: 8px;
    min-height: 28px;
    padding: 4px 8px;
    border: 0;
    border-radius: var(--radius-s);
    background: transparent;
    color: var(--text-2);
    text-align: left;
    cursor: pointer;
    flex-shrink: 0;
    min-width: 0;
  }
  .child:hover {
    background: var(--hover);
    color: var(--text-strong);
  }
  .child.active {
    background: var(--accent-soft);
    color: var(--text-strong);
    box-shadow: inset 0 0 0 1px var(--accent-ring);
  }
  .child.busy {
    opacity: 0.6;
  }
  .child-name {
    flex-grow: 1;
    min-width: 0;
    font-family: var(--mono);
    font-size: 12px;
  }
  .chip.small {
    height: 18px;
    line-height: 18px;
    padding: 0 6px;
    font-size: 10px;
  }
  .hit {
    display: flex;
    align-items: baseline;
    gap: 8px;
    margin-left: 36px;
    padding: 3px 8px;
    border: 0;
    border-radius: var(--radius-s);
    background: transparent;
    color: var(--muted);
    text-align: left;
    cursor: pointer;
    flex-shrink: 0;
    min-width: 0;
  }
  .hit:hover {
    background: var(--hover);
    color: var(--text-strong);
  }
  .children .hit {
    margin-left: 8px;
  }
  .hit-line {
    font-family: var(--mono);
    font-size: 10.5px;
    color: var(--accent-text);
    flex-shrink: 0;
  }
  .hit-text {
    font-family: var(--mono);
    font-size: 11px;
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
  .group + .group {
    margin-top: 8px;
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
