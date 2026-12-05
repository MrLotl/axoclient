<script lang="ts">
  import { onMount } from 'svelte';
  import { app } from './lib/stores/app.svelte';
  import { t } from './lib/i18n';
  import TitleBar from './lib/components/TitleBar.svelte';
  import Stage from './lib/components/Stage.svelte';
  import CommandPalette from './lib/components/CommandPalette.svelte';
  import Toasts from './lib/components/Toasts.svelte';
  import ResizeHandles from './lib/components/ResizeHandles.svelte';
  import JobBar from './lib/components/JobBar.svelte';
  import ChatDrawer from './lib/components/ChatDrawer.svelte';
  import Home from './pages/Home.svelte';
  import Instances from './pages/Instances.svelte';
  import InstanceView from './pages/instance/InstanceView.svelte';
  import InstanceCreate from './pages/InstanceCreate.svelte';
  import Modpacks from './pages/Modpacks.svelte';
  import LocalServers from './pages/LocalServers.svelte';
  import Skins from './pages/Skins.svelte';
  import Console from './pages/Console.svelte';
  import Screenshots from './pages/Screenshots.svelte';
  import Stats from './pages/Stats.svelte';
  import Settings from './pages/Settings.svelte';
  import Welcome from './pages/Welcome.svelte';
  import WelcomeBack from './pages/WelcomeBack.svelte';
  import GlobalDialogs from './dialogs/GlobalDialogs.svelte';
  import { trackFileDrag } from './lib/util/drop';
  import { fadeOnly } from './lib/util/motion';
  import { fadeSlide, DUR } from './lib/util/motion';

  let failed = $state(false);

  onMount(() => {
    app.init().catch((e) => {
      console.error(e);
      failed = true;
    });
    // Rechtsklick-Menü des Browsers aus, Drag & Drop von Dateien nur dort, wo eine Seite es erlaubt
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

  const fullscreenPage = $derived(app.route.page === 'welcome' || app.route.page === 'welcomeBack');
</script>

<ResizeHandles />

{#if !app.ready}
  <div class="boot">
    <TitleBar minimal skeleton={!failed} />
    {#if failed}
      <div class="boot-body">
        <p>{t('errors.unexpected', { detail: 'Bridge' })}</p>
      </div>
    {:else}
      <!-- Platzhalter-Gerüst statt Ladekreis: Überschrift, Kacheln, großer Bereich – wie Seiten, deren Inhalt noch lädt -->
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
    <Stage mode="home" />
    <TitleBar minimal />
    {#key app.route.page}
      <div class="full-slot" in:fadeSlide={{ y: 10, duration: DUR.slow }}>
        {#if app.route.page === 'welcome'}<Welcome />{:else}<WelcomeBack />{/if}
      </div>
    {/key}
  </div>
  <GlobalDialogs />
{:else}
  <div class="shell" in:fadeSlide={{ y: 0, duration: DUR.slow }}>
    <Stage mode={app.route.page === 'home' ? 'home' : app.route.page === 'instance' || app.route.page === 'instanceCreate' ? 'instance' : 'page'} />
    <TitleBar />
    <div class="frame">
      <main class="content">
        {#key app.route.page + (app.route.id ?? '')}
          <!-- Alte und neue Seite liegen kurz übereinander: die alte blendet aus, die neue gleitet herein -->
          <div class="page-slot" in:fadeOnly={{ duration: 170, delay: 40 }} out:fadeOnly={{ duration: 120 }}>
          {#if app.route.page === 'home'}
            <Home />
          {:else if app.route.page === 'instances'}
            <Instances />
          {:else if app.route.page === 'instance' && app.route.id}
            <InstanceView id={app.route.id} />
          {:else if app.route.page === 'instanceCreate'}
            <InstanceCreate />
          {:else if app.route.page === 'modpacks'}
            <Modpacks />
          {:else if app.route.page === 'localServers'}
            <LocalServers />
          {:else if app.route.page === 'skins'}
            <Skins />
          {:else if app.route.page === 'screenshots'}
            <Screenshots />
          {:else if app.route.page === 'stats'}
            <Stats />
          {:else if app.route.page === 'console'}
            <Console />
          {:else if app.route.page === 'settings'}
            <Settings />
          {/if}
          </div>
        {/key}
        <JobBar />
        {#if app.chat !== null}<ChatDrawer />{/if}
      </main>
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
