<script lang="ts">
  import { app } from '../stores/app.svelte';
  import { call, inBrowser } from '../bridge/bridge';
  import { t } from '../i18n';
  import Icon from './Icon.svelte';
  import { gradient } from '../util/art';
  import { navItems, isCurrentNav } from '../util/nav';

  const logoStyle = $derived<'white' | 'color' | 'tint'>(app.settings?.appearance.whiteLogo ? 'white' : app.settings?.appearance.tintLogo ? 'tint' : 'color');
  const logoTint = $derived(app.settings?.appearance.logoTint ?? '#a78bfa');
  const main = navItems.filter((item) => item.page !== 'settings');
  const settingsItem = navItems.find((item) => item.page === 'settings')!;

  const recent = $derived(
    [...app.instances]
      .filter((i) => i.lastPlayed)
      .sort((a, b) => (b.lastPlayed ?? '').localeCompare(a.lastPlayed ?? ''))
      .slice(0, 4)
  );

  const settingsCurrent = $derived(isCurrentNav(settingsItem, app.route.page));
  const collapsed = $derived(app.settings?.appearance.sidebarCollapsed ?? false);

  function toggle() {
    app.saveSettings((x) => (x.appearance.sidebarCollapsed = !collapsed));
  }
  const browser = inBrowser();

  function onmousedown(e: MouseEvent) {
    if (browser || e.button !== 0 || (e.target as HTMLElement).closest('button, a, input')) {
      return;
    }
    call('window.drag');
  }
</script>

<!-- svelte-ignore a11y_no_static_element_interactions -->
<aside class="sidebar" class:collapsed aria-label={t('app.nav.main')}>
  <div class="brand" {onmousedown}>
    <span class="logo" aria-hidden="true">
      {#if logoStyle === 'tint'}
        <span class="logo-tint" style:background-color={logoTint}></span>
      {:else}
        <img src="/img/logo.svg" alt="" width="28" height="28" draggable="false" class:white={logoStyle === 'white'} />
      {/if}
    </span>
    <span class="word">AXOCLIENT</span>
  </div>

  <nav class="nav">
    {#each main as item (item.page)}
      {@const current = isCurrentNav(item, app.route.page)}
      <button class="nav-item" class:on={current} aria-current={current ? 'page' : undefined} title={collapsed ? t(item.label) : undefined} onclick={() => app.navigate({ page: item.page })}>
        <Icon name={item.icon} size={17} stroke={1.7} />
        <span class="label">{t(item.label)}</span>
        {#if item.page === 'console' && app.running.length > 0}<i class="live" aria-hidden="true"></i>{/if}
        {#if item.page === 'instances' && app.instances.length > 0}<span class="count">{app.instances.length}</span>{/if}
      </button>
    {/each}
  </nav>

  {#if recent.length > 0}
    <div class="recent" aria-label={t('sidebar.recent')}>
      <span class="recent-title">{t('sidebar.recent')}</span>
      {#each recent as i (i.id)}
        <div class="recent-item" class:on={app.route.page === 'instance' && app.route.id === i.id}>
          <button class="recent-open" title={i.name} onclick={() => app.navigate({ page: 'instance', id: i.id })}>
            {#if i.hasIcon}
              <img class="recent-icon" src={i.iconUrl} alt="" draggable="false" />
            {:else}
              <span class="recent-icon" style:background={gradient(i.artSeed || i.id)}></span>
            {/if}
            <span class="recent-name truncate">{i.name}</span>
          </button>
          {#if app.running.includes(i.id)}
            <span class="running" title={t('common.running')}><i class="live" aria-hidden="true"></i></span>
          {:else}
            <button class="icon-btn play" aria-label={t('sidebar.play', { name: i.name })} title={t('common.play')} onclick={() => app.launch(i.id)}><Icon name="play" size={11} /></button>
          {/if}
        </div>
      {/each}
    </div>
  {/if}

  <div class="bottom">
    <button class="nav-item" class:on={settingsCurrent} aria-current={settingsCurrent ? 'page' : undefined} title={collapsed ? t(settingsItem.label) : undefined} onclick={() => app.navigate({ page: 'settings' })}>
      <Icon name={settingsItem.icon} size={17} stroke={1.7} />
      <span class="label">{t(settingsItem.label)}</span>
    </button>
    <button class="nav-item fold" aria-expanded={!collapsed} title={collapsed ? t('sidebar.expand') : undefined} onclick={toggle}>
      <Icon name={collapsed ? 'chevronRight' : 'chevronLeft'} size={16} />
      <span class="label">{t('sidebar.collapse')}</span>
    </button>
  </div>
</aside>

<style>
  .sidebar {
    position: relative;
    z-index: 96;
    width: 232px;
    flex-shrink: 0;
    height: 100%;
    display: flex;
    flex-direction: column;
    background: #0e0f13;
    box-shadow: 10px 0 28px rgba(0, 0, 0, 0.3);
    border-right: 1px solid rgba(255, 255, 255, 0.06);
    transition: width var(--dur-med) ease;
    overflow: hidden;
  }
  .sidebar.collapsed {
    width: 64px;
    box-shadow: none;
    border-right-color: rgba(255, 255, 255, 0.09);
  }
  .collapsed .brand {
    padding: 0 18px;
  }
  .collapsed .word,
  .collapsed .label,
  .collapsed .count,
  .collapsed .recent-title,
  .collapsed .recent-name,
  .collapsed .play,
  .collapsed .running {
    display: none;
  }
  .collapsed .nav-item {
    position: relative;
    justify-content: center;
    padding: 0;
  }
  .collapsed .nav-item .live {
    position: absolute;
    top: 8px;
    right: 9px;
  }
  .collapsed .recent {
    margin: 14px 12px 0;
  }
  .collapsed .recent-item {
    padding: 0;
    justify-content: center;
  }
  .collapsed .recent-open {
    flex-grow: 0;
    justify-content: center;
  }
  .word,
  .label,
  .recent-name {
    white-space: nowrap;
  }
  .fold {
    color: var(--muted-2);
  }
  .brand {
    height: var(--titlebar-h);
    flex-shrink: 0;
    display: flex;
    align-items: center;
    gap: 10px;
    padding: 0 22px;
  }
  .logo {
    width: 28px;
    height: 28px;
    flex-shrink: 0;
    display: block;
  }
  .logo img {
    display: block;
  }
  .logo img.white {
    filter: brightness(0) invert(1);
  }
  .logo-tint {
    display: block;
    width: 100%;
    height: 100%;
    -webkit-mask: url('/img/logo.svg') center / contain no-repeat;
    mask: url('/img/logo.svg') center / contain no-repeat;
  }
  .word {
    font-family: var(--display);
    font-weight: 700;
    font-size: 19px;
    letter-spacing: 0.14em;
    color: var(--text-strong);
  }
  .nav {
    padding: 4px 12px;
    display: flex;
    flex-direction: column;
    gap: 2px;
  }
  .nav-item {
    height: 38px;
    padding: 0 10px;
    border: 0;
    border-radius: var(--radius-m);
    background: transparent;
    color: var(--muted);
    font-size: 13.5px;
    font-weight: 600;
    display: flex;
    align-items: center;
    gap: 11px;
    cursor: pointer;
    text-align: left;
    transition:
      color var(--dur-fast) ease,
      background var(--dur-fast) ease;
  }
  .nav-item:hover {
    color: var(--text-strong);
    background: var(--hover);
  }
  .nav-item.on {
    color: var(--text-strong);
    background: rgba(255, 255, 255, 0.1);
  }
  .label {
    flex-grow: 1;
  }
  .count {
    font-family: var(--mono);
    font-size: 11px;
    color: var(--muted-2);
  }
  .live {
    width: 6px;
    height: 6px;
    border-radius: 50%;
    background: var(--green);
  }
  .recent {
    margin: 14px 12px 0;
    padding-top: 12px;
    border-top: 1px solid var(--line);
    display: flex;
    flex-direction: column;
    gap: 2px;
    min-height: 0;
  }
  .recent-title {
    padding: 0 10px 6px;
    font-family: var(--display);
    font-size: 12px;
    font-weight: 600;
    letter-spacing: 0.1em;
    text-transform: uppercase;
    color: var(--muted-2);
  }
  .recent-item {
    height: 40px;
    padding: 0 6px 0 8px;
    border-radius: var(--radius-m);
    display: flex;
    align-items: center;
    gap: 8px;
  }
  .recent-item:hover,
  .recent-item.on {
    background: var(--hover);
  }
  .recent-open {
    flex-grow: 1;
    min-width: 0;
    height: 100%;
    padding: 0;
    border: 0;
    background: transparent;
    color: var(--text-2);
    display: flex;
    align-items: center;
    gap: 10px;
    cursor: pointer;
    text-align: left;
    font-size: 13px;
    font-weight: 600;
  }
  .recent-item.on .recent-open {
    color: var(--text-strong);
  }
  .recent-icon {
    width: 26px;
    height: 26px;
    flex-shrink: 0;
    border-radius: var(--radius-m);
    object-fit: cover;
    image-rendering: pixelated;
  }
  .recent-name {
    min-width: 0;
  }
  .play {
    width: 28px;
    height: 28px;
    opacity: 0;
  }
  .recent-item:hover .play,
  .play:focus-visible {
    opacity: 1;
  }
  .running {
    width: 28px;
    display: flex;
    justify-content: center;
  }
  .bottom {
    margin-top: auto;
    padding: 12px;
    border-top: 1px solid var(--line);
    display: flex;
    flex-direction: column;
  }
</style>
