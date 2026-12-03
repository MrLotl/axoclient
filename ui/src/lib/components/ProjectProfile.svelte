<script lang="ts">
  import { onMount } from 'svelte';
  import Dialog from './Dialog.svelte';
  import Icon from './Icon.svelte';
  import Segmented from './Segmented.svelte';
  import { app } from '../stores/app.svelte';
  import { call } from '../bridge/bridge';
  import { t } from '../i18n';
  import { compactNumber, ago } from '../util/format';
  import { projectBody } from '../util/richText';
  import { fadeSlide, DUR } from '../util/motion';
  import { portal } from '../util/portal';
  import type { ContentVersion, ProjectDetails } from '../types';

  // Profilseite einer Mod (bzw. eines Packs/Shaders) im Launcher: Beschreibung, Galerie, Versionen, Links.
  // Aus der Suche ("Inhalte hinzufügen") und aus der Liste der installierten Inhalte geöffnet.
  let {
    source,
    projectId,
    kind,
    instanceId = null,
    installed = false,
    installing = false,
    oninstall = undefined,
    onclose
  }: {
    source: string;
    projectId: string;
    kind: 'mod' | 'resourcePack' | 'shaderPack' | 'dataPack' | 'modpack';
    /** Versionen passend zu dieser Instanz zeigen */
    instanceId?: string | null;
    installed?: boolean;
    installing?: boolean;
    /** Ohne: nur ansehen, kein Installieren-Knopf */
    oninstall?: (versionId: string | null) => void;
    onclose: () => void;
  } = $props();

  let details = $state<ProjectDetails | null>(null);
  let failed = $state(false);
  let tab = $state<'about' | 'gallery' | 'versions'>('about');
  let versions = $state<ContentVersion[] | null>(null);
  let allVersions = $state(false);
  let viewing = $state<number | null>(null);

  const body = $derived(details ? projectBody(details.body, details.bodyIsHtml) : '');
  const sourceName = $derived(source === 'curseforge' ? 'CurseForge' : 'Modrinth');

  async function load() {
    failed = false;
    try {
      details = await call<ProjectDetails>('content.details', { source, id: projectId });
    } catch (e) {
      failed = true;
      app.error(e);
    }
  }

  async function loadVersions() {
    versions = null;
    try {
      versions = await call<ContentVersion[]>('content.projectVersions', { source, projectId, instanceId, kind, allVersions: allVersions || !instanceId });
    } catch (e) {
      versions = [];
      app.error(e);
    }
  }

  onMount(() => {
    load();
  });

  $effect(() => {
    if (tab === 'versions') {
      void allVersions;
      loadVersions();
    }
  });

  /** Links in der Beschreibung öffnen im Browser, nie im Launcher-Fenster. */
  function onBodyClick(e: MouseEvent) {
    const anchor = (e.target as HTMLElement).closest('a');
    if (!anchor) return;
    e.preventDefault();
    const href = anchor.getAttribute('href');
    if (href) openUrl(href);
  }

  function openUrl(url: string) {
    call('shell.openUrl', { url: url.replace(/^http:/, 'https:') }).catch((e) => app.error(e));
  }

  function sideLabel(side: string | null) {
    return side && side !== 'unknown' ? t(`profile.sides.${side}`) : null;
  }

  function onGalleryKey(e: KeyboardEvent) {
    if (viewing === null || !details) return;
    e.stopPropagation();
    if (e.key === 'ArrowRight') viewing = (viewing + 1) % details.gallery.length;
    else if (e.key === 'ArrowLeft') viewing = (viewing - 1 + details.gallery.length) % details.gallery.length;
    else if (e.key === 'Escape') viewing = null;
  }

  function focusOnMount(node: HTMLElement) {
    const previous = document.activeElement as HTMLElement | null;
    queueMicrotask(() => node.focus());
    return { destroy: () => previous?.focus?.() };
  }

  const linkIcons: Record<string, string> = { source: 'terminal', issues: 'warning', wiki: 'info', discord: 'send', website: 'globe', donation: 'heart' };
</script>


<Dialog title={details?.project.title ?? t('profile.title')} width={920} {onclose} padded={false}>
  {#snippet header()}
    <div class="head">
      {#if details}
        {#if details.project.iconUrl}
          <img class="icon" src={details.project.iconUrl} alt="" />
        {:else}
          <span class="icon none"><Icon name="puzzle" size={26} /></span>
        {/if}
        <div class="titles">
          <h2 class="truncate">{details.project.title}</h2>
          <span class="by">
            {#if details.project.author}{t('profile.by', { author: details.project.author })} · {/if}{sourceName}
          </span>
          <p class="summary">{details.project.description}</p>
        </div>
      {:else}
        <span class="icon skeleton"></span>
        <div class="titles">
          <span class="skeleton" style="width: 220px; height: 20px"></span>
          <span class="skeleton" style="width: 140px; height: 12px"></span>
          <span class="skeleton" style="width: 380px; height: 12px"></span>
        </div>
      {/if}
      <button class="icon-btn flat close" aria-label={t('common.close')} onclick={onclose}><Icon name="x" size={14} /></button>
    </div>
    {#if details}
      <div class="facts">
        <span class="fact"><Icon name="download" size={13} />{compactNumber(details.project.downloads)}</span>
        {#if details.followers}<span class="fact"><Icon name="heart" size={13} />{compactNumber(details.followers)}</span>{/if}
        {#if details.project.updated}<span class="fact"><Icon name="clock" size={13} />{t('profile.updated', { when: ago(details.project.updated) })}</span>{/if}
        {#if details.license}<span class="fact"><Icon name="shield" size={13} />{details.license}</span>{/if}
        {#if sideLabel(details.clientSide)}<span class="fact">{t('profile.client')}: {sideLabel(details.clientSide)}</span>{/if}
        {#if sideLabel(details.serverSide)}<span class="fact">{t('profile.server')}: {sideLabel(details.serverSide)}</span>{/if}
        {#each details.project.categories.slice(0, 4) as category (category)}<span class="tag">{category}</span>{/each}
        <div class="grow"></div>
        <button class="btn btn-ghost sm" onclick={() => openUrl(details!.project.webUrl)}><Icon name="external" size={13} />{t('profile.openOn', { source: sourceName })}</button>
        {#if oninstall}
          {#if installed}
            <span class="done"><Icon name="check" size={13} />{t('content.installed')}</span>
          {:else}
            <button class="btn btn-grad sm" disabled={installing} onclick={() => oninstall?.(null)}>
              {#if installing}<span class="spinner"></span>{:else}<Icon name="download" size={13} stroke={1.8} />{/if}{t('profile.install')}
            </button>
          {/if}
        {/if}
      </div>
      <div class="tabs">
        <Segmented
          bind:value={tab}
          label={t('profile.areas')}
          options={[
            { value: 'about', label: t('profile.tabs.about') },
            { value: 'gallery', label: t('profile.tabs.gallery', { count: details.gallery.length }) },
            { value: 'versions', label: t('profile.tabs.versions') }
          ]} />
        <div class="grow"></div>
        {#each details.links as link (link.kind + link.url)}
          <button class="link" title={link.url} onclick={() => openUrl(link.url)}>
            <Icon name={linkIcons[link.kind] ?? 'external'} size={13} />{link.label ?? t(`profile.links.${link.kind}`)}
          </button>
        {/each}
      </div>
    {/if}
  {/snippet}

  <div class="content">
    {#if failed}
      <div class="empty">
        <p>{t('profile.failed')}</p>
        <button class="btn btn-second sm" onclick={load}>{t('pipeline.action.retry')}</button>
      </div>
    {:else if !details}
      <div class="skel-body" aria-busy="true" aria-label={t('common.loading')}>
        {#each [96, 88, 92, 70, 84, 60] as width, index (index)}<span class="skeleton" style="width: {width}%; height: 13px"></span>{/each}
        <span class="skeleton" style="width: 100%; height: 220px; border-radius: 10px"></span>
      </div>
    {:else if tab === 'about'}
      <!-- svelte-ignore a11y_click_events_have_key_events, a11y_no_static_element_interactions -->
      <div class="rich" onclick={onBodyClick} in:fadeSlide={{ y: 6, duration: DUR.med }}>
        {#if body.trim()}
          <!-- Bereinigt (richText.ts): nur erlaubte Tags, keine Skripte oder Styles -->
          {@html body}
        {:else}
          <p class="empty-text">{t('profile.noDescription')}</p>
        {/if}
      </div>
    {:else if tab === 'gallery'}
      {#if details.gallery.length === 0}
        <p class="empty-text">{t('profile.noGallery')}</p>
      {:else}
        <div class="gallery" in:fadeSlide={{ y: 6, duration: DUR.med }}>
          {#each details.gallery as image, index (image.url)}
            <button class="shot" onclick={() => (viewing = index)} title={image.title ?? ''}>
              <img src={image.url} alt={image.title ?? ''} loading="lazy" referrerpolicy="no-referrer" />
              {#if image.title}<span class="shot-title truncate">{image.title}</span>{/if}
            </button>
          {/each}
        </div>
      {/if}
    {:else}
      <div class="versions" in:fadeSlide={{ y: 6, duration: DUR.med }}>
        {#if instanceId}
          <label class="all">
            <input type="checkbox" bind:checked={allVersions} />{t('profile.allVersions')}
          </label>
        {/if}
        {#if versions === null}
          {#each [0, 1, 2, 3] as index (index)}<span class="skeleton" style="height: 48px; border-radius: 10px"></span>{/each}
        {:else if versions.length === 0}
          <p class="empty-text">{t('profile.noVersions')}</p>
        {:else}
          {#each versions.slice(0, 60) as version (version.id)}
            <div class="version">
              <div class="v-main">
                <span class="v-name truncate">{version.name || version.versionNumber}</span>
                <span class="v-sub truncate">
                  {version.versionNumber} · {version.loaders.join(', ')} · {version.gameVersions.slice(0, 6).join(', ')}{version.gameVersions.length > 6 ? ' …' : ''}
                </span>
              </div>
              {#if version.channel !== 'release'}<span class="channel {version.channel}">{t(`profile.channels.${version.channel}`)}</span>{/if}
              <span class="v-date">{ago(version.published)}</span>
              {#if oninstall && !installed}
                <button class="btn btn-second sm" disabled={installing} onclick={() => oninstall?.(version.id)}>{t('profile.install')}</button>
              {/if}
            </div>
          {/each}
        {/if}
      </div>
    {/if}
  </div>
</Dialog>

{#if viewing !== null && details}
  {@const image = details.gallery[viewing]!}
  <!-- Eigene Ebene über dem Dialog; nimmt den Fokus, damit Pfeile und Esc hier ankommen statt beim Dialog -->
  <div class="lightbox-anchor">
  <!-- svelte-ignore a11y_click_events_have_key_events, a11y_no_static_element_interactions, a11y_no_noninteractive_tabindex -->
  <div
    class="lightbox"
    role="dialog"
    aria-modal="true"
    aria-label={image.title ?? t('profile.tabs.gallery', { count: details.gallery.length })}
    tabindex="-1"
    use:portal
    use:focusOnMount
    onkeydown={onGalleryKey}
    onclick={(e) => { if (e.target === e.currentTarget) viewing = null; }}
    transition:fadeSlide={{ y: 0, duration: DUR.fast }}>
    <img src={image.url} alt={image.title ?? ''} referrerpolicy="no-referrer" />
    {#if image.title || image.description}
      <div class="caption">
        {#if image.title}<b>{image.title}</b>{/if}
        {#if image.description}<span>{image.description}</span>{/if}
      </div>
    {/if}
    {#if details.gallery.length > 1}
      <button class="nav prev" aria-label={t('profile.previous')} onclick={() => (viewing = (viewing! - 1 + details!.gallery.length) % details!.gallery.length)}><Icon name="chevronLeft" size={20} /></button>
      <button class="nav next" aria-label={t('profile.next')} onclick={() => (viewing = (viewing! + 1) % details!.gallery.length)}><Icon name="chevronRight" size={20} /></button>
    {/if}
    <button class="nav shut" aria-label={t('common.close')} onclick={() => (viewing = null)}><Icon name="x" size={16} /></button>
  </div>
  </div>
{/if}

<style>
  .head {
    position: relative;
    padding: 22px 56px 14px 22px;
    display: flex;
    gap: 16px;
    align-items: flex-start;
  }
  .icon {
    width: 72px;
    height: 72px;
    border-radius: 14px;
    object-fit: cover;
    flex-shrink: 0;
    background: var(--panel-3);
  }
  .icon.none {
    display: grid;
    place-items: center;
    color: var(--muted);
  }
  .titles {
    min-width: 0;
    flex: 1;
    display: flex;
    flex-direction: column;
    gap: 5px;
  }
  h2 {
    font-family: var(--display);
    font-size: 24px;
    font-weight: 700;
    line-height: 1.05;
    letter-spacing: 0.04em;
    text-transform: uppercase;
    color: var(--text-strong);
  }
  .by {
    font-size: 12.5px;
    color: var(--muted-2);
  }
  .summary {
    font-size: 13.5px;
    color: var(--text-2);
    line-height: 1.45;
  }
  .close {
    position: absolute;
    top: 18px;
    right: 18px;
  }
  .facts,
  .tabs {
    padding: 0 22px 12px;
    display: flex;
    align-items: center;
    flex-wrap: wrap;
    gap: 8px;
  }
  .tabs {
    padding-bottom: 14px;
    border-bottom: 1px solid var(--line);
  }
  .fact,
  .tag {
    height: 24px;
    padding: 0 9px;
    border-radius: 6px;
    background: var(--panel-3);
    color: var(--text-2);
    font-size: 12px;
    font-weight: 600;
    display: inline-flex;
    align-items: center;
    gap: 5px;
  }
  .tag {
    background: transparent;
    box-shadow: inset 0 0 0 1px var(--line-2);
    color: var(--muted);
  }
  .done {
    display: inline-flex;
    align-items: center;
    gap: 6px;
    font-size: 12.5px;
    font-weight: 600;
    color: var(--green);
  }
  .link {
    height: 28px;
    padding: 0 10px;
    border: 0;
    border-radius: 7px;
    background: transparent;
    color: var(--muted);
    font-size: 12.5px;
    font-weight: 600;
    display: inline-flex;
    align-items: center;
    gap: 6px;
    cursor: pointer;
  }
  .link:hover {
    background: rgba(255, 255, 255, 0.07);
    color: var(--text-strong);
  }
  .content {
    height: min(62vh, 640px);
    overflow-y: auto;
    padding: 18px 22px 22px;
  }
  .skel-body,
  .versions {
    display: flex;
    flex-direction: column;
    gap: 10px;
  }
  .empty {
    padding: 50px 0;
    display: flex;
    flex-direction: column;
    align-items: center;
    gap: 12px;
    color: var(--muted);
  }
  .empty-text {
    padding: 40px 0;
    text-align: center;
    color: var(--muted-2);
    font-size: 13px;
  }

  /* Beschreibung: fremdes, bereinigtes HTML */
  .rich {
    font-size: 14px;
    line-height: 1.6;
    color: var(--text-2);
    overflow-wrap: anywhere;
  }
  .rich :global(h1),
  .rich :global(h2),
  .rich :global(h3),
  .rich :global(h4),
  .rich :global(h5),
  .rich :global(h6) {
    margin: 1.2em 0 0.5em;
    color: var(--text-strong);
    font-weight: 700;
    line-height: 1.25;
  }
  .rich :global(h1) {
    font-size: 22px;
  }
  .rich :global(h2) {
    font-size: 19px;
  }
  .rich :global(h3) {
    font-size: 16px;
  }
  .rich :global(:first-child) {
    margin-top: 0;
  }
  .rich :global(p),
  .rich :global(ul),
  .rich :global(ol),
  .rich :global(blockquote),
  .rich :global(pre),
  .rich :global(table),
  .rich :global(details) {
    margin: 0 0 0.9em;
  }
  .rich :global(ul),
  .rich :global(ol) {
    padding-left: 1.4em;
  }
  .rich :global(li) {
    margin: 0.2em 0;
  }
  .rich :global(a) {
    color: var(--accent-text);
    text-decoration: underline;
    text-underline-offset: 2px;
    cursor: pointer;
  }
  .rich :global(img) {
    max-width: 100%;
    height: auto;
    border-radius: 6px;
    vertical-align: middle;
  }
  .rich :global(a[data-video] img) {
    max-width: 480px;
    border-radius: 10px;
  }
  .rich :global(code) {
    font-family: var(--mono);
    font-size: 12.5px;
    padding: 1px 5px;
    border-radius: 4px;
    background: var(--panel-3);
  }
  .rich :global(pre) {
    padding: 12px 14px;
    border-radius: 10px;
    background: var(--panel-2);
    overflow-x: auto;
  }
  .rich :global(pre code) {
    padding: 0;
    background: transparent;
  }
  .rich :global(blockquote) {
    padding: 4px 14px;
    border-left: 3px solid var(--accent-ring);
    color: var(--muted);
  }
  .rich :global(hr) {
    margin: 1.4em 0;
    border: 0;
    border-top: 1px solid var(--line-2);
  }
  .rich :global(table) {
    border-collapse: collapse;
    display: block;
    overflow-x: auto;
  }
  .rich :global(th),
  .rich :global(td) {
    padding: 6px 10px;
    border: 1px solid var(--line-2);
  }
  .rich :global(th) {
    color: var(--text-strong);
    background: var(--panel-2);
  }
  .rich :global(summary) {
    cursor: pointer;
    color: var(--text-strong);
    font-weight: 600;
  }
  .rich :global([data-align='center']) {
    text-align: center;
  }
  .rich :global([data-align='right']) {
    text-align: right;
  }
  .rich :global(img[data-align='center']) {
    display: block;
    margin: 0 auto;
  }

  .gallery {
    display: grid;
    grid-template-columns: repeat(auto-fill, minmax(260px, 1fr));
    gap: 12px;
  }
  .shot {
    position: relative;
    padding: 0;
    border: 0;
    border-radius: 10px;
    overflow: hidden;
    background: var(--panel-2);
    aspect-ratio: 16 / 9;
    cursor: zoom-in;
  }
  .shot img {
    width: 100%;
    height: 100%;
    object-fit: cover;
    transition: transform 0.25s ease;
  }
  .shot:hover img {
    transform: scale(1.04);
  }
  .shot-title {
    position: absolute;
    left: 0;
    right: 0;
    bottom: 0;
    padding: 18px 10px 8px;
    background: linear-gradient(transparent, rgba(0, 0, 0, 0.75));
    color: #fff;
    font-size: 12px;
    font-weight: 600;
    text-align: left;
  }
  .all {
    display: flex;
    align-items: center;
    gap: 8px;
    font-size: 12.5px;
    color: var(--muted);
    accent-color: var(--accent-light);
  }
  .version {
    min-height: 52px;
    padding: 8px 12px;
    border-radius: 10px;
    background: var(--panel-2);
    display: flex;
    align-items: center;
    gap: 12px;
  }
  .v-main {
    flex: 1;
    min-width: 0;
    display: flex;
    flex-direction: column;
    gap: 2px;
  }
  .v-name {
    font-size: 13.5px;
    font-weight: 600;
    color: var(--text-strong);
  }
  .v-sub,
  .v-date {
    font-size: 12px;
    color: var(--muted-2);
  }
  .v-date {
    white-space: nowrap;
  }
  .channel {
    padding: 2px 7px;
    border-radius: 5px;
    font-size: 11px;
    font-weight: 700;
    color: var(--yellow);
    background: color-mix(in srgb, var(--yellow) 14%, transparent);
  }
  .channel.alpha {
    color: var(--red);
    background: var(--red-soft);
  }

  .lightbox {
    position: fixed;
    /* Unter der Titelleiste: die bleibt sichtbar und bedienbar */
    inset: var(--titlebar-h) 0 0 0;
    z-index: 400;
    background: rgba(5, 6, 8, 0.88);
    display: flex;
    flex-direction: column;
    align-items: center;
    justify-content: center;
    gap: 14px;
    padding: 40px 80px;
  }
  .lightbox img {
    max-width: 100%;
    max-height: calc(100% - 70px);
    border-radius: 10px;
    object-fit: contain;
  }
  .caption {
    max-width: 760px;
    display: flex;
    flex-direction: column;
    align-items: center;
    gap: 4px;
    text-align: center;
    color: var(--text-2);
    font-size: 13px;
  }
  .caption b {
    color: var(--text-strong);
  }
  .nav {
    position: absolute;
    width: 44px;
    height: 44px;
    border: 0;
    border-radius: 22px;
    background: rgba(255, 255, 255, 0.1);
    color: #fff;
    display: grid;
    place-items: center;
    cursor: pointer;
  }
  .nav:hover {
    background: rgba(255, 255, 255, 0.2);
  }
  .prev {
    left: 20px;
    top: 50%;
  }
  .next {
    right: 20px;
    top: 50%;
  }
  .shut {
    top: 20px;
    right: 20px;
  }
</style>
