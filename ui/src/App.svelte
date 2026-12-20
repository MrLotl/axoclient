<script lang="ts">
  import { onMount, type Component } from 'svelte';
  import { app } from './lib/stores/app.svelte';
  import { inBrowser } from './lib/bridge/bridge';
  import { t } from './lib/i18n';
  import TitleBar from './lib/components/TitleBar.svelte';
  import Sidebar from './lib/components/Sidebar.svelte';
  import Stage from './lib/components/Stage.svelte';
  import CommandPalette from './lib/components/CommandPalette.svelte';
  import Toasts from './lib/components/Toasts.svelte';
  import ResizeHandles from './lib/components/ResizeHandles.svelte';
  import JobBar from './lib/components/JobBar.svelte';
  import ChatDrawer from './lib/components/ChatDrawer.svelte';
  import Home from './pages/Home.svelte';
  import GlobalDialogs from './dialogs/GlobalDialogs.svelte';
  import { trackFileDrag } from './lib/util/drop';
  import { fadeOnly } from './lib/util/motion';
  import { fadeSlide, DUR } from './lib/util/motion';

  let failed = $state(false);

  const pageLoaders: Record<string, () => Promise<{ default: Component<any> }>> = {
    instances: () => import('./pages/Instances.svelte'),
    instance: () => import('./pages/instance/InstanceView.svelte'),
    instanceCreate: () => import('./pages/InstanceCreate.svelte'),
    modpacks: () => import('./pages/Modpacks.svelte'),
    localServers: () => import('./pages/LocalServers.svelte'),
    localServer: () => import('./pages/servers/LocalServerView.svelte'),
    skins: () => import('./pages/Skins.svelte'),
    screenshots: () => import('./pages/Screenshots.svelte'),
    stats: () => import('./pages/Stats.svelte'),
    console: () => import('./pages/Console.svelte'),
    settings: () => import('./pages/Settings.svelte'),
    welcome: () => import('./pages/Welcome.svelte'),
    welcomeBack: () => import('./pages/WelcomeBack.svelte')
  };
  const requested = new Set<string>();
  let pages = $state.raw<Record<string, Component<any>>>({});

  function loadPage(page: string): void {
    const loader = pageLoaders[page];
    if (!loader || requested.has(page)) {
      return;
    }
    requested.add(page);
    loader()
      .then((module) => (pages = { ...pages, [page]: module.default }))
      .catch((error) => {
        requested.delete(page);
        console.error(error);
      });
  }

  function preloadPages(): void {
    const order = ['instances', 'instance', 'settings', 'instanceCreate', 'modpacks', 'screenshots', 'stats', 'skins', 'localServers', 'console', 'welcomeBack', 'welcome'];
    const next = () => {
      const page = order.shift();
      if (!page) {
        return;
      }
      loadPage(page);
      setTimeout(next, 30);
    };
    setTimeout(next, 400);
  }

  $effect(() => {
    if (app.ready) {
      loadPage(app.route.page);
    }
  });

  $effect(() => {
    if (app.ready) {
      preloadPages();
    }
  });

  const Page = $derived(pages[app.route.page] ?? null);

  onMount(() => {
    app.init().catch((e) => {
      console.error(e);
      failed = true;
    });
    const prevent = (e: Event) => e.preventDefault();
    const stopTracking = trackFileDrag();
    document.addEventListener('contextmenu', prevent);
    document.addEventListener('dragover', prevent);
    document.addEventListener('drop', prevent);
    return () => {
      document.removeEventListener('contextmenu', prevent);
      document.removeEventListener('dragover', prevent);
      document.removeEventListener('drop', prevent);
      stopTracking();
    };
  });

  const sideNav = $derived(app.settings?.appearance.navLayout === 'side');
  const fullscreenPage = $derived(app.route.page === 'welcome' || app.route.page === 'welcomeBack');
</script>

{#if !inBrowser()}
  <ResizeHandles />
{/if}

{#if !app.ready}
  <div class="boot">
    <TitleBar minimal skeleton={!failed} />
    {#if failed}
      <div class="boot-body">
        <p>{t('errors.unexpected', { detail: 'Bridge' })}</p>
      </div>
    {:else}
      <div class="boot-page" aria-busy="true" aria-label={t('common.loading')}>
        <span class="skeleton boot-title"></span>
        <div class="boot-tiles">
          {#each Array(4) as _, i (i)}<span class="skeleton boot-tile" style="animation-delay: {i * 60}ms"></span>{/each}
        </div>
        <span class="skeleton boot-main"></span>
      </div>
    {/if}
  </div>
{:else if fullscreenPage}
  <div class="shell" in:fadeSlide={{ y: 0, duration: DUR.slow }}>
    <Stage mode={app.route.page === 'welcome' ? 'intro' : 'home'} />
    <TitleBar minimal />
    {#key app.route.page}
      <div class="full-slot" in:fadeSlide={{ y: 10, duration: DUR.slow }}>
        {#if Page}<Page />{/if}
      </div>
    {/key}
  </div>
  <GlobalDialogs />
{:else}
  <div class="shell" class:side={sideNav} in:fadeSlide={{ y: 0, duration: DUR.slow }}>
    {#if sideNav}<Sidebar />{/if}
    <div class="column">
    <Stage mode={app.route.page === 'home' ? 'home' : app.route.page === 'instance' || app.route.page === 'instanceCreate' || app.route.page === 'localServer' ? 'instance' : 'page'} />
    <TitleBar side={sideNav} />
    <div class="frame">
      <main class="content">
        {#key app.route.page + (app.route.id ?? '')}
          <div class="page-slot" in:fadeOnly={{ duration: 170, delay: 40 }} out:fadeOnly={{ duration: 120 }}>
          {#if app.route.page === 'home'}
            <Home />
          {:else if (app.route.page === 'instance' || app.route.page === 'localServer') && app.route.id}
            {#if Page}<Page id={app.route.id} />{/if}
          {:else if Page}
            <Page />
          {/if}
          </div>
        {/key}
        <JobBar />
        {#if app.chat !== null}<ChatDrawer />{/if}
      </main>
    </div>
    </div>
  </div>
  <GlobalDialogs />
  <CommandPalette />
{/if}

<Toasts />

<style>
  .shell,
  .boot {
    position: relative;
    height: 100%;
    display: flex;
    flex-direction: column;
    background: var(--bg);
  }
  .boot-page {
    flex-grow: 1;
    min-height: 0;
    padding: 24px 28px;
    display: flex;
    flex-direction: column;
    gap: 16px;
  }
  .boot-title {
    width: 220px;
    height: 34px;
  }
  .boot-tiles {
    display: grid;
    grid-template-columns: repeat(4, minmax(0, 1fr));
    gap: 12px;
  }
  .boot-tile {
    height: 104px;
    border-radius: 12px;
  }
  .boot-main {
    flex-grow: 1;
    max-height: 340px;
    border-radius: 12px;
  }
  .boot-body {
    flex-grow: 1;
    display: flex;
    align-items: center;
    justify-content: center;
    color: var(--muted);
  }
  .shell.side {
    flex-direction: row;
  }
  .column {
    position: relative;
    flex-grow: 1;
    min-width: 0;
    min-height: 0;
    display: flex;
    flex-direction: column;
  }
  .frame {
    position: relative;
    z-index: 1;
    flex-grow: 1;
    min-height: 0;
    display: flex;
  }
  .content {
    position: relative;
    flex-grow: 1;
    min-width: 0;
    background: transparent;
    overflow: hidden;
    display: flex;
    flex-direction: column;
  }
  .page-slot {
    position: absolute;
    inset: 0;
  }
  .full-slot {
    position: relative;
    z-index: 1;
    flex-grow: 1;
    min-height: 0;
    display: flex;
    flex-direction: column;
  }
</style>
