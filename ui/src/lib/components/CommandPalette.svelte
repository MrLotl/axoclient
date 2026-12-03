<script lang="ts">
  import { tick } from 'svelte';
  import { app, type Route } from '../stores/app.svelte';
  import { t } from '../i18n';
  import Icon from './Icon.svelte';
  import Head from './Head.svelte';
  import ImageBox from './ImageBox.svelte';
  import { versionLabel } from '../util/format';
  import { call } from '../bridge/bridge';
  import type { ServerEntry, ServerView } from '../types';
  import { fadeSlide, pop, DUR } from '../util/motion';

  // Schnellsuche (Strg + K): Instanzen starten, Freunden nachjoinen, Seiten und Aktionen öffnen.
  // Hat die offene Ansicht eine eigene Suche (app.pageSearch), filtert die Eingabe zuerst diese Ansicht
  // (live, auch nach dem Schließen); ihre Treffer stehen oben, die übrige Suche darunter.
  type Item = {
    group: string;
    /** Überschrift schon übersetzt (statt i18n-Schlüssel in group) */
    groupText?: string;
    label: string;
    sub?: string;
    act: string;
    img?: string;
    head?: string;
    icon?: string;
    /** Name für das Instanzbild (eigenes Symbol, sonst Anfangsbuchstaben wie überall) */
    box?: string;
    /** Gehört zur Ansicht: deren Filter bleibt beim Ausführen stehen */
    here?: boolean;
    /** Erscheint erst beim Tippen (z. B. Unterseiten jeder Instanz), damit die leere Liste kurz bleibt */
    searchOnly?: boolean;
    run: () => void;
  };

  let query = $state('');
  let selected = $state(0);
  let input: HTMLInputElement | undefined = $state();

  const scope = $derived(app.pageSearch);

  // Nachladbare Treffer der Ansicht (z. B. noch nicht installierte Mods): erscheinen nach kurzer Pause,
  // bis dahin Platzhalterkarten, damit die übrige Suche sofort da ist
  let remoteItems = $state<Item[]>([]);
  let remoteLoading = $state(false);
  let remoteTimer: ReturnType<typeof setTimeout> | undefined;
  let remoteToken = 0;

  $effect(() => {
    const q = query.trim();
    const remote = app.paletteOpen ? scope?.options.remote : undefined;
    clearTimeout(remoteTimer);
    const token = ++remoteToken;
    if (!remote || q.length < (remote.minLength ?? 2)) {
      remoteItems = [];
      remoteLoading = false;
      return;
    }
    remoteLoading = true;
    remoteTimer = setTimeout(async () => {
      let found: Item[] = [];
      try {
        const groupText = remote.label();
        found = (await remote.load(q)).map((r) => ({
          group: 'remote',
          groupText,
          label: r.label,
          sub: r.sub,
          act: r.act ?? 'palette.acts.install',
          img: r.img ?? undefined,
          icon: r.icon ?? 'download',
          here: true,
          run: r.run
        }));
      } catch {
        found = [];
      }
      if (token !== remoteToken) return;
      remoteItems = found;
      remoteLoading = false;
    }, 320);
    return () => clearTimeout(remoteTimer);
  });

  const hereItems = $derived.by<Item[]>(() => {
    const q = query.trim();
    if (!scope || !q) return [];
    const groupText = t('palette.groups.here', { scope: scope.label });
    const list: Item[] = [
      { group: 'here', groupText, label: t('palette.filterIn', { query: q, scope: scope.label }), act: 'palette.acts.filter', icon: 'search', here: true, run: () => {} }
    ];
    for (const r of scope.options.items?.(q).slice(0, 8) ?? []) {
      list.push({ group: 'here', groupText, label: r.label, sub: r.sub, act: r.act ?? 'palette.acts.show', img: r.img ?? undefined, box: r.box, icon: r.icon, here: true, run: r.run });
    }
    return list;
  });

  const go = (route: Route) => () => app.navigate(route);

  // Beim Öffnen nachladen: lokale Server und gespeicherte Server der zuletzt gespielten Instanzen
  let localServers = $state<ServerView[]>([]);
  let savedServers = $state<{ instanceId: string; instanceName: string; name: string; address: string; iconUrl: string | null }[]>([]);

  async function loadServers() {
    try {
      localServers = await call<ServerView[]>('localServers.list');
    } catch {
      localServers = [];
    }
    const recent = app.instances.filter((i) => i.lastPlayed).slice(0, 6);
    const lists = await Promise.all(
      recent.map(async (i) => {
        try {
          const list = await call<ServerEntry[]>('serverlist.list', { id: i.id });
          return list.map((s) => ({ instanceId: i.id, instanceName: i.name, name: s.name, address: s.address, iconUrl: s.iconUrl }));
        } catch {
          return [];
        }
      })
    );
    // Dieselbe Adresse nur einmal, in der zuletzt gespielten Instanz
    const seen = new Set<string>();
    savedServers = lists.flat().filter((s) => {
      const address = s.address.trim().toLowerCase();
      if (seen.has(address)) return false;
      seen.add(address);
      return true;
    });
  }

  async function toggleLocalServer(server: ServerView) {
    try {
      await call(server.running ? 'localServers.stop' : 'localServers.start', { id: server.id });
    } catch (e) {
      app.error(e);
    }
  }

  const items = $derived.by<Item[]>(() => {
    const list: Item[] = [];
    for (const i of app.instances) {
      list.push({
        group: 'palette.groups.instances',
        label: i.name,
        sub: versionLabel(i.minecraftVersion, i.loader) + (i.modCount ? ' · ' + t('instances.mods', { count: i.modCount }) : ''),
        act: 'palette.acts.play',
        img: i.hasIcon ? i.iconUrl : undefined,
        box: i.name,
        icon: 'instances',
        run: () => {
          if (app.ui) app.ui.lastInstance = i.id;
          app.launch(i.id);
        }
      });
    }
    // Unterseiten jeder Instanz: "Survival Mods", "Survival Leistung" …
    const subPages: [string, string, string][] = [
      ['mods', 'palette.items.instanceMods', 'puzzle'],
      ['worlds', 'palette.items.instanceWorlds', 'map'],
      ['servers', 'palette.items.instanceServers', 'servers'],
      ['settings', 'palette.items.instanceSettings', 'settings'],
      ['settings', 'palette.items.instancePerformance', 'stats']
    ];
    for (const i of app.instances) {
      for (const [tab, label, icon] of subPages) {
        if (tab === 'mods' && i.loader === 'vanilla') continue;
        list.push({
          group: 'palette.groups.instancePages',
          label: t(label, { name: i.name }),
          act: 'palette.acts.open',
          icon,
          searchOnly: true,
          run: go({ page: 'instance', id: i.id, tab })
        });
      }
      list.push({
        group: 'palette.groups.instancePages',
        label: t('palette.items.instanceFolder', { name: i.name }),
        act: 'palette.acts.open',
        icon: 'folder',
        searchOnly: true,
        run: () => call('shell.openFolder', { kind: 'instance', id: i.id }).catch((e) => app.error(e))
      });
    }
    for (const s of savedServers) {
      list.push({
        group: 'palette.groups.savedServers',
        label: s.name || s.address,
        sub: t('palette.items.serverIn', { address: s.address, instance: s.instanceName }),
        act: 'palette.acts.join',
        img: s.iconUrl ?? undefined,
        icon: 'servers',
        searchOnly: true,
        run: () => app.launch(s.instanceId, { server: s.address })
      });
    }
    for (const s of localServers) {
      list.push({
        group: 'palette.groups.servers',
        label: s.name,
        sub: s.running ? t('palette.items.localServerRunning') : t('palette.items.localServerStopped'),
        act: s.running ? 'palette.acts.stop' : 'palette.acts.start',
        icon: 'servers',
        searchOnly: true,
        run: () => toggleLocalServer(s)
      });
    }
    for (const f of app.social.friends) {
      if (f.relation !== 'friends' || !f.join) continue;
      const address = f.join;
      list.push({ group: 'palette.groups.friends', label: f.name, sub: address, act: 'palette.acts.join', head: f.uuid, run: () => app.joinAddress(address) });
    }
    const pages: [string, string, Route][] = [
      ['app.nav.instances', 'instances', { page: 'instances' }],
      ['localServers.title', 'servers', { page: 'localServers' }],
      ['palette.items.skins', 'skins', { page: 'skins' }],
      ['screenshots.title', 'camera', { page: 'screenshots' }],
      ['stats.title', 'stats', { page: 'stats' }],
      ['palette.items.console', 'console', { page: 'console' }],
      ['palette.items.settings', 'settings', { page: 'settings' }]
    ];
    for (const [label, icon, route] of pages) list.push({ group: 'palette.groups.pages', label: t(label), act: 'palette.acts.open', icon, run: go(route) });
    const actions: [string, string | undefined, string, () => void][] = [
      ['palette.items.newInstance', 'palette.items.newInstanceSub', 'plus', go({ page: 'instanceCreate' })],
      ['palette.items.modpacks', 'palette.items.modpacksSub', 'download', go({ page: 'modpacks' })],
      ['palette.items.import', 'palette.items.importSub', 'import', () => (app.dialog = { kind: 'import' })],
      ['palette.items.addFriend', 'palette.items.addFriendSub', 'addUser', () => (app.dialog = { kind: 'addFriend' })],
      ['palette.items.notifications', undefined, 'bell', () => (app.dialog = { kind: 'notifications' })],
      ['palette.items.diagnostics', undefined, 'wrench', go({ page: 'settings', tab: 'system' })],
      ['palette.items.storage', undefined, 'archive', go({ page: 'settings', tab: 'system' })]
    ];
    for (const [label, sub, icon, run] of actions) list.push({ group: 'palette.groups.actions', label: t(label), sub: sub ? t(sub) : undefined, act: 'palette.acts.open', icon, run });
    return list;
  });

  const filtered = $derived.by(() => {
    const q = query.trim().toLowerCase();
    if (!q) return items.filter((i) => !i.searchOnly);
    // Alle Wörter müssen vorkommen, egal in welcher Reihenfolge ("survival mods" findet "Mods von Survival")
    const words = q.split(/\s+/);
    const global = items.filter((i) => {
      const text = (i.label + ' ' + (i.sub ?? '') + ' ' + t(i.group)).toLowerCase();
      return words.every((w) => text.includes(w));
    });
    return [...hereItems, ...remoteItems, ...global];
  });

  // Platzhalterkarten stehen hinter den Treffern der Ansicht, vor der übrigen Suche
  const skeletonAt = $derived(remoteLoading ? hereItems.length : -1);

  function groupOf(item: Item) {
    return item.groupText ?? t(item.group);
  }

  // Auswahl bleibt im gültigen Bereich, wenn die Liste kürzer wird
  $effect(() => {
    if (selected >= filtered.length) selected = Math.max(0, filtered.length - 1);
  });

  $effect(() => {
    if (app.paletteOpen) {
      // Läuft schon ein Filter der Ansicht, steht er wieder im Feld
      query = app.pageSearch?.query ?? '';
      selected = 0;
      void loadServers();
      tick().then(() => input?.focus());
    }
  });

  function close() {
    app.paletteOpen = false;
  }

  function run(item: Item | undefined) {
    if (!item) return;
    // Wer woanders hin will, soll beim Zurückkommen keine gefilterte Ansicht vorfinden
    if (!item.here) scope?.clear();
    close();
    item.run();
  }

  function onInput() {
    selected = 0;
    if (scope) scope.query = query;
  }

  function onGlobalKey(e: KeyboardEvent) {
    if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'k') {
      e.preventDefault();
      if (app.ready && app.route.page !== 'welcome' && app.route.page !== 'welcomeBack') app.paletteOpen = !app.paletteOpen;
      return;
    }
    if (!app.paletteOpen) return;
    if (e.key === 'Escape') {
      e.preventDefault();
      close();
    } else if (e.key === 'ArrowDown') {
      e.preventDefault();
      selected = (selected + 1) % Math.max(1, filtered.length);
      scrollToSelected();
    } else if (e.key === 'ArrowUp') {
      e.preventDefault();
      selected = (selected - 1 + filtered.length) % Math.max(1, filtered.length);
      scrollToSelected();
    } else if (e.key === 'Enter') {
      e.preventDefault();
      run(filtered[selected]);
    }
  }

  let listEl: HTMLDivElement | undefined = $state();
  function scrollToSelected() {
    tick().then(() => listEl?.querySelector('.row.sel')?.scrollIntoView({ block: 'nearest' }));
  }
</script>

<svelte:window onkeydown={onGlobalKey} />

{#snippet skeletons()}
  <div class="group">{scope?.options.remote?.label() ?? ''}</div>
  <div class="skels" aria-busy="true" aria-label={t('common.loading')}>
    {#each [0, 1, 2] as k (k)}
      <div class="skel-row">
        <span class="skeleton thumb-skel"></span>
        <span class="skel-txt">
          <span class="skeleton" style="width: {150 + k * 40}px; height: 12px"></span>
          <span class="skeleton" style="width: {90 + k * 30}px; height: 10px"></span>
        </span>
      </div>
    {/each}
  </div>
{/snippet}

{#if app.paletteOpen}
  <!-- svelte-ignore a11y_click_events_have_key_events, a11y_no_static_element_interactions -->
  <div class="back" onclick={(e) => { if (e.target === e.currentTarget) close(); }} transition:fadeSlide={{ y: 0, duration: DUR.fast }}>
    <div class="box" role="dialog" aria-modal="true" aria-label={t('palette.title')} in:pop={{ scale: 0.97, y: -8, duration: DUR.med }}>
      <label class="in">
        <Icon name="search" size={18} stroke={1.7} />
        {#if scope}<span class="scope" title={t('palette.scopeHint', { scope: scope.label })}>{scope.label}</span>{/if}
        <input
          bind:this={input}
          bind:value={query}
          oninput={onInput}
          placeholder={scope ? t('palette.placeholderIn', { scope: scope.label }) : t('palette.placeholder')}
          aria-label={t('palette.title')}
          autocomplete="off"
          spellcheck="false" />
        {#if scope?.active}
          <button class="clear" aria-label={t('palette.clearFilter')} title={t('palette.clearFilter')} onclick={() => { query = ''; onInput(); input?.focus(); }}>
            <Icon name="x" size={14} />
          </button>
        {/if}
      </label>
      <div class="list" bind:this={listEl} role="listbox" aria-label={t('palette.title')}>
        {#each filtered as item, n (item.group + item.label + n)}
          {#if n === skeletonAt}
            {@render skeletons()}
          {/if}
          {#if n === 0 || filtered[n - 1]?.group !== item.group}
            <div class="group">{groupOf(item)}</div>
          {/if}
          <button
            class="row"
            class:sel={n === selected}
            role="option"
            aria-selected={n === selected}
            onmousemove={() => (selected = n)}
            onclick={() => run(item)}>
            {#if item.box}
              <span class="thumbwrap"><ImageBox url={item.img ?? null} name={item.box} width={32} radius={6} /></span>
            {:else if item.img}
              <span class="thumbwrap"><img class="thumb" src={item.img} alt="" /></span>
            {:else if item.head}
              <span class="headwrap"><Head uuid={item.head} size={26} radius={13} /></span>
            {:else}
              <span class="ico"><Icon name={item.icon ?? 'chevronRight'} size={15} stroke={1.7} /></span>
            {/if}
            <span class="txt">
              <b class="truncate">{item.label}</b>
              {#if item.sub}<small class="truncate">{item.sub}</small>{/if}
            </span>
            <span class="act">{t(item.act)}</span>
          </button>
        {:else}
          {#if remoteLoading}
            {@render skeletons()}
          {:else}
            <p class="empty">{t('palette.empty', { query })}</p>
          {/if}
        {/each}
        {#if remoteLoading && skeletonAt >= filtered.length && filtered.length > 0}
          {@render skeletons()}
        {/if}
      </div>
      <div class="foot"><span>{t('palette.hintMove')}</span><span>{t('palette.hintRun')}</span><span>{t('palette.hintClose')}</span></div>
    </div>
  </div>
{/if}

<style>
  .back {
    position: fixed;
    /* Unter der Titelleiste: die bleibt sichtbar und bedienbar */
    inset: var(--titlebar-h) 0 0 0;
    z-index: 200;
    display: flex;
    justify-content: center;
    align-items: flex-start;
    padding-top: 46px;
    background: rgba(6, 7, 9, 0.6);
    backdrop-filter: blur(6px);
  }
  .box {
    width: 620px;
    max-width: calc(100% - 40px);
    overflow: hidden;
    border-radius: var(--radius-xl);
    background: var(--glass-strong);
    border: 1px solid var(--line-2);
    box-shadow: 0 40px 90px rgba(0, 0, 0, 0.6);
  }
  .in {
    height: 60px;
    display: flex;
    align-items: center;
    gap: 12px;
    padding: 0 20px;
    border-bottom: 1px solid var(--line);
    color: var(--muted);
  }
  .in input {
    flex: 1;
    min-width: 0;
    border: 0;
    outline: none;
    background: transparent;
    color: var(--text-strong);
    font: 500 18px var(--font);
  }
  .in input::placeholder {
    color: var(--faint);
  }
  .scope {
    height: 24px;
    padding: 0 9px;
    border-radius: 6px;
    background: var(--accent-soft-strong);
    color: var(--accent-text);
    font-size: 12.5px;
    font-weight: 600;
    line-height: 24px;
    white-space: nowrap;
    flex-shrink: 0;
  }
  .clear {
    width: 26px;
    height: 26px;
    padding: 0;
    border: 0;
    border-radius: 6px;
    background: transparent;
    color: var(--muted);
    display: grid;
    place-items: center;
    cursor: pointer;
  }
  .clear:hover {
    background: rgba(255, 255, 255, 0.08);
    color: var(--text-strong);
  }
  .skels {
    display: flex;
    flex-direction: column;
  }
  .skel-row {
    display: flex;
    align-items: center;
    gap: 12px;
    padding: 8px 12px;
  }
  .thumb-skel {
    width: 32px;
    height: 32px;
    margin: 0 8px;
    border-radius: 6px;
    flex-shrink: 0;
  }
  .skel-txt {
    display: flex;
    flex-direction: column;
    gap: 6px;
  }
  .list {
    max-height: 420px;
    overflow: auto;
    padding: 6px 8px 10px;
  }
  .group {
    padding: 10px 12px 4px;
    font-family: var(--display);
    font-weight: 600;
    font-size: 13px;
    letter-spacing: 0.1em;
    text-transform: uppercase;
    color: var(--faint);
  }
  .row {
    width: 100%;
    display: flex;
    align-items: center;
    gap: 12px;
    padding: 8px 12px;
    border: 0;
    border-radius: var(--radius-m);
    background: transparent;
    color: inherit;
    text-align: left;
    cursor: pointer;
  }
  .row.sel {
    background: rgba(255, 255, 255, 0.08);
  }
  /* Quadratisch wie das Instanz- bzw. Mod-Symbol überall sonst, nicht als breites Titelbild */
  .thumbwrap {
    width: 48px;
    display: grid;
    place-items: center;
    flex-shrink: 0;
  }
  .thumb {
    width: 32px;
    height: 32px;
    border-radius: 4px;
    object-fit: cover;
    flex-shrink: 0;
  }
  .headwrap,
  .ico {
    width: 48px;
    display: grid;
    place-items: center;
    flex-shrink: 0;
    color: var(--muted);
  }
  .txt {
    flex: 1;
    min-width: 0;
    display: grid;
  }
  .txt b {
    font-weight: 600;
    color: var(--text-strong);
  }
  .txt small {
    font-size: 12.5px;
    color: var(--muted);
  }
  .act {
    font-size: 12.5px;
    font-weight: 600;
    color: var(--faint);
    white-space: nowrap;
  }
  .row.sel .act {
    color: #0d0d0f;
    background: var(--text-strong);
    border-radius: 5px;
    padding: 3px 10px;
  }
  .empty {
    padding: 26px;
    text-align: center;
    color: var(--muted);
  }
  .foot {
    display: flex;
    gap: 18px;
    padding: 10px 20px;
    border-top: 1px solid var(--line);
    font-size: 12px;
    color: var(--faint);
  }
</style>
