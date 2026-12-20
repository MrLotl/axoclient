<script lang="ts">
  import { onMount, tick } from 'svelte';
  import { app } from '../../lib/stores/app.svelte';
  import { call } from '../../lib/bridge/bridge';
  import { t } from '../../lib/i18n';
  import type { PageSearch } from '../../lib/stores/pageSearch.svelte';
  import Icon from '../../lib/components/Icon.svelte';
  import ConfigEditor from '../../lib/components/ConfigEditor.svelte';
  import { parseConfig } from '../../lib/util/modConfig';
  import { remoteHostId } from '../../lib/util/remoteHost';
import type { ConfigSource, ModConfigBackup, ModConfigDocument, ModConfigFile, ModConfigHit } from '../../lib/types';

  // "api" ist der Anfang der Nachrichten: "modConfig" für die Mods einer Instanz, "serverConfig" für die Plugins und Mods eines lokalen Servers.
  let {
    id,
    api = 'modConfig',
    search,
    active = true,
    running,
    runningText = t('modConfig.running'),
    emptyText = t('modConfig.noFiles'),
    dirty = $bindable(false),
    onsaved = undefined
  }: {
    id: string;
    api?: 'modConfig' | 'serverConfig';
    search: PageSearch;
    active?: boolean;
    running: boolean;
    runningText?: string;
    emptyText?: string;
    dirty?: boolean;
    onsaved?: () => void;
  } = $props();

  let files = $state<ModConfigFile[]>([]);
  let loaded = $state(false);
  let doc = $state<ModConfigDocument | null>(null);
  let opening = $state<string | null>(null);
  let mode = $state<'form' | 'text'>('form');
  let hits = $state<ModConfigHit[]>([]);
  let searching = $state(false);
  let editor: ConfigEditor | undefined = $state();

  const query = $derived(search.query.trim().toLowerCase());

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

  async function load() {
    try {
      files = await call<ModConfigFile[]>(`${api}.list`, { id });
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
        const found = await call<ModConfigHit[]>(`${api}.search`, { id, query: q });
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

  const sourceFor = (path: string): ConfigSource => ({
    read: () => call<ModConfigDocument>(`${api}.read`, { id, path }),
    save: (text, version) => call<ModConfigDocument>(`${api}.save`, { id, path, text, version }),
    backups: () => call<ModConfigBackup[]>(`${api}.backups`, { id, path }),
    restore: (backup) => call<ModConfigDocument>(`${api}.restore`, { id, path, backup }),
    reveal: remoteHostId(id) ? undefined : () => call(`${api}.reveal`, { id, path })
  });

  async function open(path: string, line: number | null = null) {
    if (doc?.path === path) {
      if (line !== null) {
        await editor?.reveal(line);
      }
      return;
    }
    const next = async () => {
      opening = path;
      try {
        const loadedDoc = await sourceFor(path).read();
        doc = loadedDoc;
        if (!parseConfig(loadedDoc.format, loadedDoc.text)) {
          mode = 'text';
        }
        if (line !== null) {
          await tick();
          await editor?.reveal(line);
        }
      } catch (e) {
        app.error(e);
      } finally {
        opening = null;
      }
    };
    if (editor) {
      editor.confirmDiscard(next);
    } else {
      await next();
    }
  }

  function saved(next: ModConfigDocument) {
    files = files.map((f) => (f.path === next.path ? { ...f, modified: next.modified } : f));
    onsaved?.();
  }

  function fileName(path: string) {
    return path.split('/').at(-1) ?? path;
  }

  function hitsFor(path: string) {
    return hits.filter((h) => h.path === path);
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
      <div class="empty small"><Icon name="wrench" size={22} /><span>{emptyText}</span></div>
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
      {#key doc.path}
        <ConfigEditor
          bind:this={editor}
          bind:doc
          bind:dirty
          bind:mode
          source={sourceFor(doc.path)}
          title={current?.modName ?? fileName(doc.path)}
          {query}
          onclearquery={() => search.clear()}
          {active}
          notice={running ? runningText : null}
          onsaved={saved} />
      {/key}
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
  .group + .group {
    margin-top: 8px;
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
