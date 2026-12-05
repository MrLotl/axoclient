<script lang="ts">
  import { app, type Page } from '../stores/app.svelte';
  import { call } from '../bridge/bridge';
  import { t } from '../i18n';
  import Icon from './Icon.svelte';
  import Head from './Head.svelte';
  import { pop, bounce, fadeOnly, DUR } from '../util/motion';
  import { intro } from '../stores/intro.svelte';

  // skeleton: Platzhalter-Gerüst im Ladebildschirm, bis Einstellungen und Konto da sind
  let { minimal = false, skeleton = false }: { minimal?: boolean; skeleton?: boolean } = $props();
  let accountOpen = $state(false);
  let busy = $state(false);

  const account = $derived(app.activeAccount);

  // Start: Im Ladebildschirm steht ein Platzhalter-Gerüst (wie bei ladenden Karten). Sobald die Oberfläche da ist,
  // blenden Logo, Schimmer und Farblinie direkt in der gewählten Darstellung ein, ohne Zwischenstufe. Nur einmal pro Start.
  $effect(() => {
    if (intro.titlebarLit || skeleton || !app.ready || !app.settings) {
      return;
    }
    // Zwei Bilder warten, damit der Ausgangszustand einmal gezeichnet ist und die Übergänge wirklich laufen
    let frame = requestAnimationFrame(() => {
      frame = requestAnimationFrame(() => (intro.titlebarLit = true));
    });
    return () => cancelAnimationFrame(frame);
  });
  const lit = $derived(intro.titlebarLit);
  const glow = $derived(lit && app.settings?.appearance.headerGlow !== false);
  const line = $derived(lit && app.settings?.appearance.headerAccent !== false);
  // Logo: weiß, im Verlauf oder in einer eigenen Farbe. Jede Variante ist eine eigene Ebene, gewechselt wird per Überblenden
  // (ein Filter-Übergang von Weiß zu Farbe läuft über ein graues Zwischenbild). Vor dem Aufleuchten ist keine sichtbar.
  const logoStyle = $derived<'none' | 'white' | 'color' | 'tint'>(
    !lit ? 'none' : app.settings?.appearance.whiteLogo ? 'white' : app.settings?.appearance.tintLogo ? 'tint' : 'color'
  );
  const logoTint = $derived(app.settings?.appearance.logoTint ?? '#a78bfa');

  // Hauptnavigation sitzt auf der Bühne direkt in der Titelleiste
  const items: { page: Page; label: string; also?: Page[] }[] = [
    { page: 'home', label: 'app.nav.home' },
    { page: 'instances', label: 'app.nav.instances', also: ['instance', 'instanceCreate', 'modpacks'] },
    { page: 'localServers', label: 'app.nav.localServers' },
    { page: 'skins', label: 'app.nav.skins' },
    { page: 'screenshots', label: 'app.nav.screenshots' },
    { page: 'stats', label: 'app.nav.stats' },
    { page: 'console', label: 'app.nav.console' },
    { page: 'settings', label: 'app.nav.settings' }
  ];
  function isCurrent(item: (typeof items)[number]) {
    return app.route.page === item.page || (item.also?.includes(app.route.page) ?? false);
  }

  // Schmale Fenster: was nicht in die Leiste passt, wandert ins Menü "Mehr". Die Fensterknöpfe schrumpfen nie.
  let navEl = $state<HTMLElement | null>(null);
  let measureEl = $state<HTMLElement | null>(null);
  let fitting = $state(items.length);
  let moreOpen = $state(false);
  const hidden = $derived(items.slice(fitting));

  function fit() {
    if (!navEl || !measureEl) return;
    const available = navEl.clientWidth;
    const gap = parseFloat(getComputedStyle(navEl).columnGap) || 0;
    const widths = [...measureEl.children].map((child) => (child as HTMLElement).offsetWidth);
    const total = widths.reduce((sum, width) => sum + width, 0) + gap * (widths.length - 1);
    if (total <= available) {
      fitting = items.length;
      return;
    }
    // Platz für den Knopf "Mehr" freihalten
    let used = 36;
    let count = 0;
    for (const width of widths) {
      if (used + gap + width > available) break;
      used += gap + width;
      count++;
    }
    fitting = count;
  }

  $effect(() => {
    if (!navEl) return;
    const observer = new ResizeObserver(() => fit());
    observer.observe(navEl);
    if (measureEl) observer.observe(measureEl);
    fit();
    return () => observer.disconnect();
  });

  // Suchfeld: Beschriftung je nach Seite. Die Breite folgt dem Text weich, statt zu springen.
  const searchText = $derived(
    app.pageSearch?.active
      ? t('palette.filtered', { query: app.pageSearch.query.trim() })
      : app.pageSearch
        ? t('palette.searchIn', { scope: app.pageSearch.label })
        : t('palette.short')
  );
  let searchTextEl = $state<HTMLElement | null>(null);
  let searchWidth = $state<number | null>(null);

  $effect(() => {
    const element = searchTextEl;
    if (!element) return;
    const observer = new ResizeObserver(() => (searchWidth = element.offsetWidth));
    observer.observe(element);
    return () => observer.disconnect();
  });

  // Wer gerade online ist (Launcher oder Spiel), als kleiner Stapel neben der Suche
  const online = $derived(app.social.friends.filter((f) => f.relation === 'friends' && f.state !== 'offline'));

  // Leere Fläche der Titelleiste zieht das Fenster, Doppelklick maximiert
  function onmousedown(e: MouseEvent) {
    if (e.button !== 0 || (e.target as HTMLElement).closest('button, a, input, [role=menu]')) return;
    if (e.detail === 2) {
      call('window.toggleMaximize');
      return;
    }
    call('window.drag');
  }

  async function switchTo(uuid: string) {
    accountOpen = false;
    try {
      app.accounts = await call('accounts.switch', { uuid });
      app.refreshSocial();
    } catch (e) {
      app.error(e);
    }
  }

  async function addAccount() {
    accountOpen = false;
    busy = true;
    try {
      const r = await call<{ accounts: typeof app.accounts }>('accounts.login', { type: 'microsoft' });
      app.accounts = r.accounts;
    } catch (e) {
      app.error(e);
    } finally {
      busy = false;
    }
  }

  async function logout() {
    accountOpen = false;
    if (!account) return;
    try {
      app.accounts = await call('accounts.remove', { uuid: account.uuid });
      if (app.accounts.length === 0) app.route = { page: 'welcomeBack' };
    } catch (e) {
      app.error(e);
    }
  }

  function onWindowKey(e: KeyboardEvent) {
    if (e.key === 'Escape') {
      accountOpen = false;
      moreOpen = false;
    }
  }
</script>

<svelte:window
  onkeydown={onWindowKey}
  onmousedown={(e) => {
    const target = e.target as HTMLElement;
    if (accountOpen && !target.closest('.account-area')) accountOpen = false;
    if (moreOpen && !target.closest('.more-area')) moreOpen = false;
  }} />

<!-- svelte-ignore a11y_no_static_element_interactions -->
<header class="titlebar" class:minimal class:glow class:line {onmousedown}>
  <span class="accent-line" aria-hidden="true"></span>
  <div class="brand">
    {#if skeleton}
      <span class="skeleton sk-logo" aria-hidden="true"></span>
      <span class="skeleton sk-word" aria-hidden="true"></span>
    {:else}
    <span class="logo" aria-hidden="true">
      <img class="logo-layer white" class:on={logoStyle === 'white'} src="/img/logo.svg" alt="" width="30" height="30" draggable="false" />
      <img class="logo-layer" class:on={logoStyle === 'color'} src="/img/logo.svg" alt="" width="30" height="30" draggable="false" />
      <span class="logo-layer tint" class:on={logoStyle === 'tint'} style:background-color={logoTint}></span>
    </span>
    <span class="word">AXOCLIENT</span>
    {#if minimal}<span class="ver">v{app.shortVersion}</span>{/if}
    {/if}
  </div>
  {#if skeleton}
    <!-- Platzhalter für Navigation, Suche und Konto, bis der Launcher bereit ist -->
    <div class="sk-nav" aria-hidden="true">
      {#each [64, 84, 58, 50, 96, 74] as width, i (i)}<span class="skeleton sk-bar" style="width: {width}px; animation-delay: {i * 60}ms"></span>{/each}
    </div>
    <div class="grow"></div>
    <span class="skeleton sk-search" aria-hidden="true"></span>
    <span class="skeleton sk-avatar" aria-hidden="true"></span>
  {/if}

  {#if !minimal}
    <nav class="nav" aria-label={t('app.nav.main')} bind:this={navEl}>
      <!-- Unsichtbare Messzeile: wie breit wäre jeder Punkt? -->
      <span class="measure" aria-hidden="true" bind:this={measureEl}>
        {#each items as item (item.page)}<span class="nav-btn">{t(item.label)}{#if item.page === 'console' && app.running.length > 0}<i class="live"></i>{/if}</span>{/each}
      </span>
      {#each items.slice(0, fitting) as item (item.page)}
        <button
          class="nav-btn"
          class:on={isCurrent(item)}
          aria-current={isCurrent(item) ? 'page' : undefined}
          onclick={() => app.navigate({ page: item.page })}>
          {t(item.label)}
          {#if item.page === 'console' && app.running.length > 0}<i class="live" aria-hidden="true"></i>{/if}
        </button>
      {/each}
      {#if hidden.length > 0}
        <div class="more-area">
          <button
            class="nav-btn more"
            class:on={hidden.some(isCurrent)}
            aria-label={t('app.nav.more')}
            title={t('app.nav.more')}
            aria-haspopup="menu"
            aria-expanded={moreOpen}
            onclick={() => (moreOpen = !moreOpen)}>
            <Icon name="more" size={18} />
          </button>
          {#if moreOpen}
            <div class="menu more-menu" role="menu" in:pop={{ origin: 'top left', scale: 0.94, y: -6, duration: DUR.med }}>
              {#each hidden as item (item.page)}
                <button class="menu-item" class:active={isCurrent(item)} role="menuitem" onclick={() => { moreOpen = false; app.navigate({ page: item.page }); }}>
                  {t(item.label)}
                  {#if item.page === 'console' && app.running.length > 0}<i class="live" aria-hidden="true"></i>{/if}
                </button>
              {/each}
            </div>
          {/if}
        </div>
      {/if}
    </nav>
  {:else}
    <div class="grow"></div>
  {/if}

  <div class="actions">
    {#if !minimal}
      <!-- In Ansichten mit eigener Liste (Instanzen, Mods …) sucht das Feld zuerst dort -->
      <button
        class="search"
        class:filtering={app.pageSearch?.active}
        onclick={() => (app.paletteOpen = true)}
        aria-label={app.pageSearch ? t('palette.searchIn', { scope: app.pageSearch.label }) : t('palette.open')}
        title={app.pageSearch ? t('palette.scopeHint', { scope: app.pageSearch.label }) : t('palette.open')}>
        <Icon name="search" size={15} stroke={1.8} />
        <span class="search-label" style:width={searchWidth === null ? null : `${searchWidth}px`}>
          <span class="search-text truncate" bind:this={searchTextEl}>
            {#key searchText}<span in:fadeOnly>{searchText}</span>{/key}
          </span>
        </span>
        <kbd>{t('palette.key')}</kbd>
      </button>

      {#if online.length > 0}
        <button class="stack" onclick={() => app.navigate({ page: 'home' })} title={t('app.onlineCount', { count: online.length })} aria-label={t('app.onlineCount', { count: online.length })}>
          {#each online.slice(0, 3) as f (f.uuid)}<Head uuid={f.uuid} size={26} radius={13} />{/each}
          <span class="stack-count">{t('app.onlineCount', { count: online.length })}</span>
        </button>
      {/if}

      {#if app.update}
        <button class="update-pill" aria-haspopup="dialog" in:pop={{ scale: 0.85, duration: DUR.slow }} onclick={() => (app.dialog = { kind: 'update' })}>
          <Icon name="download" size={15} stroke={1.6} />{t('app.updateAvailable')}
        </button>
      {/if}
      {#if app.social.available}
        <button
          class="round"
          aria-label={app.unreadMessages > 0 ? t('chat.unread', { count: app.unreadMessages }) : t('chat.title')}
          title={t('chat.title')}
          aria-expanded={app.chat !== null}
          onclick={() => (app.chat = app.chat === null ? '' : null)}>
          <Icon name="chat" size={18} stroke={1.4} />
          {#if app.unreadMessages > 0}<span class="badge" in:bounce out:pop={{ scale: 0.5 }}>{app.unreadMessages > 9 ? '9+' : app.unreadMessages}</span>{/if}
        </button>
      {/if}
      <button
        class="round"
        aria-label={app.unread > 0 ? t('app.bellUnread', { count: app.unread }) : t('app.bell')}
        aria-haspopup="dialog"
        onclick={() => (app.dialog = { kind: 'notifications' })}>
        <Icon name="bell" size={18} stroke={1.6} />
        {#if app.unread > 0}<span class="badge" in:bounce out:pop={{ scale: 0.5 }}>{app.unread > 9 ? '9+' : app.unread}</span>{/if}
      </button>
      {#if account}
        <div class="account-area">
          <button
            class="account-btn"
            class:open={accountOpen}
            aria-label={t('app.accountMenu')}
            title={account.name}
            aria-haspopup="menu"
            aria-expanded={accountOpen}
            onclick={() => (accountOpen = !accountOpen)}>
            <Head uuid={account.uuid} size={34} radius={17} />
          </button>
          {#if accountOpen}
            <div
              class="menu account-menu"
              role="menu"
              aria-label={t('accounts.title')}
              in:pop={{ origin: 'top right', scale: 0.94, y: -6, duration: DUR.med }}
              out:pop={{ origin: 'top right', scale: 0.96, y: -4, duration: DUR.fast }}>
              <span class="section-label" style="padding: 8px 10px 6px">{t('accounts.title')}</span>
              {#each app.accounts as a (a.uuid)}
                <button class="menu-item acc" class:active={a.active} role="menuitemradio" aria-checked={a.active} onclick={() => switchTo(a.uuid)}>
                  <Head uuid={a.uuid} size={30} radius={15} />
                  <span class="acc-text">
                    <span class="acc-name truncate">{a.name}</span>
                    <span class="acc-type">{a.needsLogin ? t('accounts.needsLogin') : t(`accounts.type.${a.type}`)}</span>
                  </span>
                  {#if a.active}<span class="tick"><Icon name="check" size={11} stroke={2.6} /></span>{/if}
                </button>
              {/each}
              <div class="menu-sep"></div>
              <button class="menu-item" role="menuitem" onclick={addAccount} disabled={busy}>
                <span style="color: var(--accent-text); display: flex"><Icon name="addUser" stroke={1.6} /></span>{t('accounts.add')}
              </button>
              <button class="menu-item danger" role="menuitem" onclick={logout}>
                <Icon name="logout" stroke={1.6} />{t('accounts.logout', { name: account.name })}
              </button>
            </div>
          {/if}
        </div>
      {/if}
    {/if}
    <div class="win">
      <button class="win-btn" aria-label={t('app.window.minimize')} onclick={() => call('window.minimize')}><Icon name="minimize" size={24} /></button>
      <button class="win-btn" aria-label={app.maximized ? t('app.window.restore') : t('app.window.maximize')} onclick={() => call('window.toggleMaximize')}>
        <Icon name={app.maximized ? 'restore' : 'maximize'} size={24} />
      </button>
      <button class="win-btn close" aria-label={t('app.window.close')} onclick={() => call('window.close')}><Icon name="close" size={24} /></button>
    </div>
  </div>
</header>

<style>
  /* Eigene Leiste über dem Launcher: dunkler Grund mit einem Hauch Akzent von links (Logo) und rechts,
     unten eine Akzentlinie, die zu den Rändern ausläuft. Liegt über allen Overlays (die beginnen darunter),
     damit Menüs der Leiste auch bei offenem Dialog nach unten aufklappen können. */
  .titlebar {
    position: relative;
    z-index: 95;
    height: var(--titlebar-h);
    background: #0e0f13;
    box-shadow: 0 10px 28px rgba(0, 0, 0, 0.35);
    flex-shrink: 0;
    display: flex;
    align-items: center;
    gap: 20px;
    padding: 0 10px 0 28px;
    white-space: nowrap;
  }
  /* Akzentschimmer als eigene Ebene, damit er weich ein- und ausblenden kann (Verläufe selbst lassen sich nicht überblenden) */
  .titlebar::before {
    content: '';
    position: absolute;
    inset: 0;
    z-index: -1;
    pointer-events: none;
    background:
      radial-gradient(120% 220% at 0% 0%, color-mix(in srgb, var(--accent-from) 13%, transparent), transparent 42%),
      radial-gradient(90% 220% at 100% 0%, color-mix(in srgb, var(--accent-to) 9%, transparent), transparent 38%);
    opacity: 0;
    transition: opacity 1.2s var(--ease-out);
  }
  .titlebar.glow::before {
    opacity: 1;
  }
  /* Ohne Akzent bleibt unten nur eine feine graue Trennung */
  .titlebar::after {
    content: '';
    position: absolute;
    left: 0;
    right: 0;
    bottom: 0;
    height: 1px;
    pointer-events: none;
    background: rgba(255, 255, 255, 0.06);
  }
  /* Die Farblinie zieht sich beim Aufleuchten von der Mitte nach außen */
  .accent-line {
    position: absolute;
    left: 0;
    right: 0;
    bottom: 0;
    z-index: 1;
    height: 1px;
    pointer-events: none;
    background: linear-gradient(90deg, transparent, var(--accent-from) 22%, var(--accent-to) 78%, transparent);
    opacity: 0;
    transform: scaleX(0.2);
    transition:
      opacity 0.6s var(--ease-out),
      transform 1.1s var(--ease-out);
  }
  .titlebar.line .accent-line {
    opacity: 0.55;
    transform: none;
  }
  .brand {
    display: flex;
    align-items: center;
    gap: 10px;
    flex-shrink: 0;
  }
  /* Platzhalter-Gerüst im Ladebildschirm: gleiche Maße wie die echte Leiste, damit beim Übergang nichts springt */
  .sk-logo {
    width: 30px;
    height: 30px;
    flex-shrink: 0;
    border-radius: 8px;
  }
  .sk-word {
    width: 118px;
    height: 16px;
    border-radius: 5px;
  }
  .sk-nav {
    display: flex;
    align-items: center;
    gap: 14px;
    margin-left: 8px;
  }
  .sk-bar {
    height: 12px;
    border-radius: 4px;
  }
  .sk-search {
    width: 180px;
    height: 34px;
    flex-shrink: 0;
  }
  .sk-avatar {
    width: 30px;
    height: 30px;
    flex-shrink: 0;
    border-radius: 8px;
  }
  /* Drei übereinanderliegende Logos (weiß, Verlauf, eigene Farbe); sichtbar ist nur eins, gewechselt wird per Überblenden */
  .logo {
    position: relative;
    width: 30px;
    height: 30px;
    flex-shrink: 0;
    display: block;
  }
  .logo-layer {
    position: absolute;
    inset: 0;
    width: 100%;
    height: 100%;
    display: block;
    opacity: 0;
    transition: opacity 0.7s var(--ease-out);
  }
  .logo-layer.on {
    opacity: 1;
  }
  /* Rein weiß: aus jeder Farbe des Logos wird Weiß, die Form bleibt. Beim Start immer erst weiß */
  .logo-layer.white {
    filter: brightness(0) invert(1);
  }
  /* Eigene Farbe: die Form des Logos als Maske, gefüllt mit der gewählten Farbe */
  .logo-layer.tint {
    -webkit-mask: url('/img/logo.svg') center / contain no-repeat;
    mask: url('/img/logo.svg') center / contain no-repeat;
  }
  /* Beim Aufleuchten nacheinander: Logo, dann Schimmer, zuletzt die Linie */
  .titlebar.glow::before {
    transition-delay: 0.15s;
  }
  .titlebar.line .accent-line {
    transition-delay: 0.25s;
  }
  @media (prefers-reduced-motion: reduce) {
    .titlebar::before,
    .accent-line,
    .logo-layer {
      transition: none;
    }
  }
  .word {
    font-family: var(--display);
    font-weight: 700;
    font-size: 20px;
    letter-spacing: 0.14em;
    color: var(--text-strong);
  }
  .ver {
    font-family: var(--mono);
    font-size: 11px;
    color: var(--faint);
  }
  .nav {
    position: relative;
    flex: 1 1 0;
    min-width: 0;
    display: flex;
    align-items: center;
    gap: 4px;
    height: 100%;
    margin-left: 6px;
  }
  .measure {
    position: absolute;
    top: 0;
    left: 0;
    height: 0;
    display: flex;
    visibility: hidden;
    pointer-events: none;
    overflow: hidden;
  }
  .measure .nav-btn {
    height: auto;
    flex-shrink: 0;
  }
  .more-area {
    position: relative;
    flex-shrink: 0;
  }
  .more {
    width: 38px;
    padding: 0;
    justify-content: center;
  }
  .more-menu {
    position: absolute;
    top: 44px;
    left: 0;
    z-index: 40;
    min-width: 190px;
  }
  .more-menu .menu-item {
    justify-content: space-between;
  }
  /* Navigation: schlichte Reiter, die aktive Seite bekommt eine ruhige, flache Fläche */
  .nav-btn {
    position: relative;
    height: 34px;
    padding: 0 12px;
    border: 0;
    border-radius: 8px;
    background: transparent;
    font-family: var(--display);
    font-weight: 600;
    font-size: 14.5px;
    letter-spacing: 0.07em;
    text-transform: uppercase;
    color: var(--muted);
    display: flex;
    align-items: center;
    gap: 7px;
    flex-shrink: 0;
    cursor: pointer;
    transition:
      color var(--dur-fast) ease,
      background var(--dur-fast) ease;
  }
  .nav-btn:hover {
    color: var(--text-strong);
  }
  .nav-btn.on {
    color: var(--text-strong);
    background: rgba(255, 255, 255, 0.07);
  }
  .live {
    width: 6px;
    height: 6px;
    border-radius: 50%;
    background: var(--green);
  }
  .actions {
    flex-shrink: 0;
    display: flex;
    align-items: center;
    gap: 12px;
    height: 100%;
  }
  .actions > * {
    flex-shrink: 0;
  }
  .search {
    height: 36px;
    padding: 0 8px 0 12px;
    border: 0;
    border-radius: var(--radius-m);
    background: rgba(255, 255, 255, 0.07);
    color: var(--muted);
    display: flex;
    align-items: center;
    gap: 9px;
    font-size: 13.5px;
    font-weight: 500;
    cursor: pointer;
    transition:
      background var(--dur-med) ease,
      color var(--dur-med) ease,
      box-shadow var(--dur-med) ease;
  }
  .search:hover {
    background: rgba(255, 255, 255, 0.12);
    color: var(--text-strong);
  }
  .search-label {
    display: block;
    overflow: hidden;
    transition: width var(--dur-slow) var(--ease-out);
  }
  .search-text {
    display: block;
    width: max-content;
    max-width: 200px;
  }
  .search.filtering {
    background: var(--accent-soft);
    color: var(--accent-text);
    box-shadow: inset 0 0 0 1px var(--accent-ring);
  }
  kbd {
    font-family: var(--mono);
    font-size: 10.5px;
    color: var(--muted);
    background: rgba(255, 255, 255, 0.08);
    border-radius: 4px;
    padding: 2px 6px;
  }
  .stack {
    display: flex;
    align-items: center;
    padding: 0;
    border: 0;
    background: transparent;
    cursor: pointer;
  }
  .stack > :global(*:not(.stack-count)) {
    box-shadow: 0 0 0 2px #0e0f13;
  }
  .stack > :global(*:not(:first-child):not(.stack-count)) {
    margin-left: -8px;
  }
  .stack-count {
    margin-left: 9px;
    font-size: 12.5px;
    color: var(--muted);
  }
  .stack:hover .stack-count {
    color: var(--text-strong);
  }
  .update-pill {
    height: 32px;
    padding: 0 12px;
    border: 0;
    border-radius: var(--radius-m);
    background: var(--green-bg);
    color: var(--green);
    font-size: 12.5px;
    font-weight: 600;
    display: flex;
    align-items: center;
    gap: 7px;
    cursor: pointer;
  }
  .update-pill:hover {
    background: color-mix(in srgb, var(--green) 24%, transparent);
  }
  .round {
    position: relative;
    width: 36px;
    height: 36px;
    padding: 0;
    border: 0;
    border-radius: var(--radius-m);
    background: transparent;
    color: var(--muted);
    display: grid;
    place-items: center;
    cursor: pointer;
  }
  .round:hover {
    color: var(--text-strong);
    background: var(--hover);
  }
  .badge {
    position: absolute;
    top: 3px;
    right: 2px;
    min-width: 16px;
    height: 16px;
    padding: 0 4px;
    border-radius: 8px;
    background: var(--accent-light);
    color: #0d0d0f;
    font-size: 10px;
    font-weight: 700;
    line-height: 16px;
    text-align: center;
  }
  .account-area {
    position: relative;
  }
  .account-btn {
    width: 36px;
    height: 36px;
    padding: 0;
    border: 0;
    border-radius: 50%;
    background: transparent;
    display: grid;
    place-items: center;
    cursor: pointer;
    transition: box-shadow var(--dur-fast) ease;
  }
  .account-btn:hover,
  .account-btn.open {
    box-shadow: 0 0 0 2px var(--line-2);
  }
  .account-menu {
    position: absolute;
    top: 46px;
    right: 0;
    z-index: 40;
    width: 280px;
  }
  .acc {
    height: 48px;
  }
  .acc-text {
    flex-grow: 1;
    min-width: 0;
    display: flex;
    flex-direction: column;
    gap: 1px;
  }
  .acc-name {
    font-size: 13.5px;
    font-weight: 600;
    color: var(--text-strong);
  }
  .acc-type {
    font-size: 11.5px;
    color: var(--muted-2);
  }
  .tick {
    width: 20px;
    height: 20px;
    border-radius: 10px;
    background: var(--accent);
    color: #fff;
    display: flex;
    align-items: center;
    justify-content: center;
    flex-shrink: 0;
  }
  .win {
    display: flex;
    gap: 2px;
    margin-left: 4px;
  }
  .win-btn {
    width: 38px;
    height: 36px;
    padding: 0;
    border: 0;
    border-radius: var(--radius-m);
    background: transparent;
    color: var(--muted);
    display: grid;
    place-items: center;
    cursor: pointer;
  }
  .win-btn:hover {
    background: var(--hover);
    color: var(--text-strong);
  }
  .win-btn.close:hover {
    background: #c4372b;
    color: #fff;
  }
  /* Schmale Fenster: erst Beschriftungen, dann den Freunde-Stapel einklappen, damit nichts umbricht */
  @media (max-width: 1360px) {
    .search-label,
    .stack-count {
      display: none;
    }
    .nav-btn {
      padding: 0 11px;
    }
  }
  @media (max-width: 1140px) {
    .stack {
      display: none;
    }
    .nav-btn {
      padding: 0 9px;
      font-size: 13.5px;
      letter-spacing: 0.05em;
    }
  }
  @media (max-width: 1000px) {
    kbd {
      display: none;
    }
    .titlebar {
      gap: 14px;
      padding-left: 18px;
    }
  }
  @media (max-width: 860px) {
    .word {
      display: none;
    }
  }
</style>
