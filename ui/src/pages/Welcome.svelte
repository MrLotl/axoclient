<script lang="ts">
  import { onMount, tick } from 'svelte';
  import { call } from '../lib/bridge/bridge';
  import ColorPicker from '../lib/components/ColorPicker.svelte';
  import DropZone from '../lib/components/DropZone.svelte';
  import Head from '../lib/components/Head.svelte';
  import Icon from '../lib/components/Icon.svelte';
  import MemorySlider from '../lib/components/MemorySlider.svelte';
  import Segmented from '../lib/components/Segmented.svelte';
  import Toggle from '../lib/components/Toggle.svelte';
  import VersionPicker from '../lib/components/VersionPicker.svelte';
  import { t } from '../lib/i18n';
  import { app, applyAppearance } from '../lib/stores/app.svelte';
  import type { AccountView, FileRef, ForeignLauncherView, Instance, LauncherSettings, LoaderType } from '../lib/types';
  import { isImportArchive, uploadImportDrop } from '../lib/util/importDrop';
  import { fadeSlide, DUR } from '../lib/util/motion';

  type Step = 'hello' | 'design' | 'launcher' | 'account' | 'instance' | 'done';
  type FirstInstance = Pick<Instance, 'id' | 'name'>;
  type LogoStyle = 'color' | 'white' | 'tint';

  const STEPS: Step[] = ['hello', 'design', 'launcher', 'account', 'instance', 'done'];
  const TRACKED: Step[] = ['design', 'launcher', 'account', 'instance'];

  const preview = app.route.id === 'preview';
  const original = $state.snapshot(app.settings) as LauncherSettings;
  let draft = $state<LauncherSettings>($state.snapshot(app.settings) as LauncherSettings);

  let step = $state<Step>('hello');
  let dir = $state(1);
  let busy = $state(false);
  let dropping = $state(false);
  let first = $state<FirstInstance | null>(null);
  let devName = $state('');

  let instanceMode = $state<'create' | 'import' | 'skip'>('create');
  let name = $state(t('welcome.firstInstance'));
  let loader = $state<LoaderType>('fabric');
  let minecraft = $state<string | null>(null);
  let loaderVersion = $state<string | null>(null);
  let nameInput: HTMLInputElement | undefined = $state();
  let foreign = $state<ForeignLauncherView[]>([]);

  const foundLaunchers = $derived(foreign.filter((l) => l.installed && l.instances.length > 0));
  const foundCount = $derived(foundLaunchers.reduce((sum, l) => sum + l.instances.length, 0));

  onMount(() => {
    call<ForeignLauncherView[]>('import.scan')
      .then((launchers) => (foreign = launchers))
      .catch(() => (foreign = []));
  });

  const index = $derived(STEPS.indexOf(step));
  const tracked = $derived(TRACKED.indexOf(step));
  const logoStyle = $derived<LogoStyle>(draft.appearance.whiteLogo ? 'white' : draft.appearance.tintLogo ? 'tint' : 'color');
  const presetName = $derived(draft.appearance.preset.startsWith('custom:') ? t('intro.design.custom') : t(`settings.presets.${draft.appearance.preset}`));

  function change(apply: (s: LauncherSettings) => void) {
    apply(draft);
    app.settings = $state.snapshot(draft) as LauncherSettings;
    applyAppearance(app.settings);
  }

  function setPreset(id: string) {
    const p = app.presets[id];
    if (!p) {
      return;
    }
    change((s) => {
      s.appearance.preset = id;
      s.appearance.accent = { ...p };
    });
  }

  function setLogo(style: LogoStyle) {
    change((s) => {
      s.appearance.whiteLogo = style === 'white';
      s.appearance.tintLogo = style === 'tint';
    });
  }

  async function persist() {
    if (preview) {
      return;
    }
    try {
      app.settings = await call<LauncherSettings>('settings.save', { settings: $state.snapshot(draft) });
      applyAppearance(app.settings);
    } catch (e) {
      app.error(e);
    }
  }

  async function go(next: Step) {
    if (step === 'design' || step === 'launcher') {
      await persist();
    }
    dir = STEPS.indexOf(next) >= index ? 1 : -1;
    step = next;
    if (next === 'done' && !preview) {
      try {
        await app.completeSetup();
      } catch (e) {
        app.error(e);
      }
    }
    if (next === 'instance' && instanceMode === 'create') {
      await tick();
      nameInput?.focus();
    }
  }

  const forward = () => go(STEPS[index + 1]);
  const backward = () => go(STEPS[index - 1]);

  function exitPreview() {
    app.settings = original;
    applyAppearance(original);
    app.route = { page: 'settings', tab: 'admin' };
  }

  async function skipAll() {
    if (preview) {
      exitPreview();
      return;
    }
    busy = true;
    try {
      await app.completeSetup();
      app.route = { page: app.instances.length ? 'instances' : 'home' };
    } catch (e) {
      app.error(e);
    } finally {
      busy = false;
    }
  }

  async function login() {
    if (preview || busy) {
      return;
    }
    busy = true;
    try {
      const result = await call<{ accounts: AccountView[] }>('accounts.login', { type: 'microsoft' });
      app.accounts = result.accounts;
      app.refreshSocial();
    } catch (e) {
      app.error(e);
    } finally {
      busy = false;
    }
  }

  async function devLogin() {
    if (preview || busy || devName.trim().length < 3) {
      return;
    }
    busy = true;
    try {
      const result = await call<{ accounts: AccountView[] }>('accounts.login', { type: 'dev', devName: devName.trim() });
      app.accounts = result.accounts;
      app.refreshSocial();
    } catch (e) {
      app.error(e);
    } finally {
      busy = false;
    }
  }

  async function finishWith(instance: FirstInstance | null) {
    first = instance;
    await go('done');
  }

  async function create() {
    if (busy || !minecraft || !name.trim()) {
      return;
    }
    busy = true;
    try {
      if (preview) {
        await new Promise((resolve) => setTimeout(resolve, 500));
        await finishWith({ id: 'preview', name: name.trim() });
        return;
      }
      const instance = await call<Instance>('instances.create', {
        name: name.trim(),
        minecraft,
        loader,
        loaderVersion: loader === 'vanilla' ? null : loaderVersion,
        memoryMb: null,
        iconRef: null
      });
      await app.refreshInstances();
      await finishWith(instance);
    } catch (e) {
      app.error(e);
    } finally {
      busy = false;
    }
  }

  function openImport(file?: FileRef) {
    if (preview) {
      return;
    }
    app.dialog = { kind: 'import', data: { file, onimported: (instance: FirstInstance) => finishWith(instance) } };
  }

  async function drop(files: File[], directories: FileSystemDirectoryEntry[]) {
    if (preview || dropping || app.dialog) {
      return;
    }
    dropping = true;
    try {
      openImport(await uploadImportDrop(files, directories));
    } catch (e) {
      app.error(e);
    } finally {
      dropping = false;
    }
  }

  async function enter(play = false) {
    if (preview) {
      exitPreview();
      return;
    }
    busy = true;
    try {
      await app.completeSetup();
      app.route = first ? { page: 'instance', id: first.id } : { page: app.instances.length ? 'instances' : 'home' };
      if (play && first) {
        await app.launch(first.id);
      }
    } catch (e) {
      app.error(e);
    } finally {
      busy = false;
    }
  }

  function typing(target: EventTarget | null): boolean {
    const element = target as HTMLElement | null;
    return !!element && (element.isContentEditable || ['INPUT', 'TEXTAREA', 'SELECT'].includes(element.tagName));
  }

  function keydown(e: KeyboardEvent) {
    if (e.defaultPrevented || e.altKey || e.ctrlKey || e.metaKey || app.dialog || busy) {
      return;
    }
    if (e.key === 'Escape' && index > 0 && step !== 'done') {
      setTimeout(() => {
        if (!e.defaultPrevented && !app.dialog && !busy) {
          void backward();
        }
      }, 0);
      return;
    }
    if (e.key !== 'Enter' || typing(e.target) || (e.target as HTMLElement | null)?.closest('button, a, [role="radio"], [role="option"]')) {
      return;
    }
    if (step === 'hello') {
      e.preventDefault();
      void forward();
    } else if (step !== 'done' && !primaryDisabled) {
      e.preventDefault();
      primary();
    }
  }

  function primary() {
    if (step === 'instance') {
      if (instanceMode === 'create') {
        void create();
      } else if (instanceMode === 'import') {
        openImport();
      } else {
        void finishWith(null);
      }
      return;
    }
    void forward();
  }

  const primaryLabel = $derived(
    step !== 'instance'
      ? t('intro.next')
      : instanceMode === 'create'
        ? t('intro.instance.createButton')
        : instanceMode === 'import'
          ? t('intro.instance.importButton')
          : t('intro.instance.skipButton')
  );
  const primaryDisabled = $derived(
    busy || dropping || (step === 'instance' && ((instanceMode === 'create' && (!minecraft || !name.trim())) || (instanceMode === 'import' && preview)))
  );
</script>

<svelte:window onkeydown={keydown} />

<main class="intro" class:testing={preview}>
  {#if preview}
    <div class="preview-bar" role="status">
      <Icon name="eye" size={14} />
      <span class="grow">{t('intro.preview')}</span>
      <button class="btn btn-secondary sm" onclick={exitPreview}>{t('intro.previewExit')}</button>
    </div>
  {/if}

  {#if step === 'hello'}
    <section class="hello" in:fadeSlide={{ y: 10, duration: DUR.slow }}>
      <img class="logo" src="/img/logo.svg" alt="" width="84" height="84" />
      <h1>{t('intro.title')} <span>AxoClient</span></h1>
      <p class="lead">{t('intro.lead')}</p>
      <ol class="outline" aria-label={t('intro.outline')}>
        {#each TRACKED as s, i (s)}
          <li><span class="num">{i + 1}</span>{t(`intro.steps.${s}`)}</li>
        {/each}
      </ol>
      <button class="btn btn-primary lg" aria-keyshortcuts="Enter" onclick={forward}>{t('intro.start')}<Icon name="arrowRight" size={15} /></button>
      <button class="btn btn-quiet sm" disabled={busy} onclick={skipAll}>{t('intro.skipAll')}</button>
    </section>
  {:else if step === 'done'}
    <section class="hello done" in:fadeSlide={{ y: 10, duration: DUR.slow }}>
      <span class="done-icon"><Icon name="check" size={26} /></span>
      <h1>{t('intro.done.title')}</h1>
      <p class="lead">{first ? t('create.created', { name: first.name }) : t('intro.done.noInstance')}</p>
      <div class="summary">
        <span class="chip"><span class="dot" aria-hidden="true"></span>{presetName}</span>
        {#if app.activeAccount}<span class="chip"><Head uuid={app.activeAccount.uuid} size={14} radius={3} />{app.activeAccount.name}</span>{/if}
        {#if first}<span class="chip"><Icon name="instances" size={12} />{first.name}</span>{/if}
      </div>
      <div class="actions">
        {#if preview}
          <button class="btn btn-primary lg" onclick={exitPreview}>{t('intro.previewExit')}</button>
        {:else if first}
          <button class="btn btn-secondary lg" disabled={busy} onclick={() => enter()}>{t('intro.done.open')}</button>
          <button class="btn btn-primary lg" disabled={busy} onclick={() => enter(true)}><Icon name="play" size={14} />{t('common.play')}</button>
        {:else}
          <button class="btn btn-primary lg" disabled={busy} onclick={() => enter()}>{t('intro.done.launcher')}<Icon name="arrowRight" size={15} /></button>
        {/if}
      </div>
    </section>
  {:else}
    <section class="panel" aria-labelledby="intro-step-title">
      <nav class="progress" aria-label={t('intro.outline')}>
        {#each TRACKED as s, i (s)}
          <span class="pstep" class:on={i === tracked} class:past={i < tracked} aria-current={i === tracked ? 'step' : undefined}>
            <span class="num">{#if i < tracked}<Icon name="check" size={11} />{:else}{i + 1}{/if}</span>
            <span class="plabel">{t(`intro.steps.${s}`)}</span>
          </span>
          {#if i < TRACKED.length - 1}<span class="pline" class:past={i < tracked}></span>{/if}
        {/each}
      </nav>

      {#key step}
        <div class="body" in:fadeSlide={{ x: 14 * dir, y: 0, duration: DUR.slow }}>
          {#if step === 'design'}
            <header class="head">
              <h2 id="intro-step-title">{t('intro.design.title')}</h2>
              <p>{t('intro.design.lead')}</p>
            </header>
            <div class="design">
              <div class="design-controls">
                <span class="label">{t('intro.design.accent')}</span>
                <div class="presets" role="radiogroup" aria-label={t('intro.design.accent')}>
                  {#each Object.entries(app.presets) as [id, p] (id)}
                    <button class="preset" class:on={draft.appearance.preset === id} role="radio" aria-checked={draft.appearance.preset === id} onclick={() => setPreset(id)}>
                      <span class="swatch" style="background: linear-gradient({p.angle}deg, {p.from}, {p.to})">
                        {#if draft.appearance.preset === id}<span class="tick"><Icon name="check" size={12} /></span>{/if}
                      </span>
                      <span class="preset-name">{t(`settings.presets.${id}`)}</span>
                    </button>
                  {/each}
                </div>
                <span class="label">{t('intro.design.logo')}</span>
                <div class="logo-choice" role="radiogroup" aria-label={t('intro.design.logo')}>
                  {#each ['color', 'white', 'tint'] as const as style (style)}
                    <button class="logo-option" class:on={logoStyle === style} role="radio" aria-checked={logoStyle === style} onclick={() => setLogo(style)}>
                      {#if style === 'tint'}
                        <span class="logo-mask" style:background-color={draft.appearance.logoTint}></span>
                      {:else}
                        <img src="/img/logo.svg" alt="" class:white={style === 'white'} draggable="false" />
                      {/if}
                      {t(`settings.logoStyles.${style}`)}
                    </button>
                  {/each}
                  {#if logoStyle === 'tint'}
                    <ColorPicker value={draft.appearance.logoTint} label={t('settings.logoTint')} onchange={(hex) => change((s) => (s.appearance.logoTint = hex))} />
                  {/if}
                </div>
                <div class="item">
                  <div class="text"><span class="name">{t('intro.design.motion')}</span><span class="desc">{t('intro.design.motionHint')}</span></div>
                  <Toggle checked={draft.appearance.stageMotion} label={t('intro.design.motion')} onchange={(v) => change((s) => (s.appearance.stageMotion = v))} />
                </div>
                <p class="more"><Icon name="info" size={13} />{t('intro.design.more')}</p>
              </div>
              <div class="sample" aria-label={t('intro.design.preview')}>
                <span class="sample-label">{t('intro.design.preview')}</span>
                <div class="sample-bar">
                  {#if logoStyle === 'tint'}
                    <span class="logo-mask small" style:background-color={draft.appearance.logoTint}></span>
                  {:else}
                    <img src="/img/logo.svg" alt="" class:white={logoStyle === 'white'} width="18" height="18" />
                  {/if}
                  <strong>AXOCLIENT</strong>
                  <span class="grow"></span>
                  <span class="sample-tab on">{t('intro.design.sampleHome')}</span>
                  <span class="sample-tab">{t('intro.design.sampleInstances')}</span>
                </div>
                <div class="sample-card">
                  <span class="sample-art"></span>
                  <div class="sample-info">
                    <strong>{t('intro.design.sampleTitle')}</strong>
                    <span>{t('intro.design.sampleMeta')}</span>
                    <span class="sample-progress"><span></span></span>
                  </div>
                </div>
                <div class="sample-actions">
                  <span class="chip accent">{t('settings.sampleChip')}</span>
                  <span class="grow"></span>
                  <span class="btn btn-primary sm" aria-hidden="true"><Icon name="play" size={12} />{t('common.play')}</span>
                </div>
              </div>
            </div>
          {:else if step === 'launcher'}
            <header class="head">
              <h2 id="intro-step-title">{t('intro.launcher.title')}</h2>
              <p>{t('intro.launcher.lead')}</p>
            </header>
            <div class="list">
              <div class="item column">
                <div class="text"><span class="name">{t('intro.launcher.memory')}</span><span class="desc">{t('settings.defaultMemoryHint')}</span></div>
                <MemorySlider bind:value={draft.defaults.memoryMb} />
              </div>
              <div class="item">
                <div class="text"><span class="name">{t('settings.afterLaunch')}</span><span class="desc">{t('settings.afterLaunchHint')}</span></div>
                <Segmented
                  bind:value={draft.afterLaunch}
                  label={t('settings.afterLaunch')}
                  options={(['open', 'minimize', 'hide', 'close'] as const).map((value) => ({ value, label: t(`settings.afterLaunchOptions.${value}`) }))} />
              </div>
              <div class="item">
                <div class="text"><span class="name">{t('settings.runInBackground')}</span><span class="desc">{t('intro.launcher.backgroundHint')}</span></div>
                <Toggle bind:checked={draft.runInBackground} label={t('settings.runInBackground')} />
              </div>
              <div class="item">
                <div class="text"><span class="name">{t('settings.autostart')}</span><span class="desc">{t('intro.launcher.autostartHint')}</span></div>
                <Toggle bind:checked={draft.autostart} label={t('settings.autostart')} />
              </div>
              <div class="item">
                <div class="text"><span class="name">{t('settings.sync.enabled')}</span><span class="desc">{t('intro.launcher.syncHint')}</span></div>
                <Toggle bind:checked={draft.sync.enabled} label={t('settings.sync.enabled')} />
              </div>
              <div class="item">
                <div class="text"><span class="name">{t('settings.discord')}</span><span class="desc">{t('settings.discordHint')}</span></div>
                <Toggle bind:checked={draft.integrations.discordRpc} label={t('settings.discord')} />
              </div>
              <div class="item">
                <div class="text"><span class="name">{t('updates.auto')}</span><span class="desc">{t('settings.updates.autoHint')}</span></div>
                <Toggle bind:checked={draft.updates.auto} label={t('updates.auto')} />
              </div>
            </div>
          {:else if step === 'account'}
            <header class="head">
              <h2 id="intro-step-title">{t('intro.account.title')}</h2>
              <p>{t('intro.account.lead')}</p>
            </header>
            {#if app.activeAccount}
              <div class="account">
                <Head uuid={app.activeAccount.uuid} size={48} radius={8} />
                <div class="text">
                  <span class="name">{t('intro.account.signedIn', { name: app.activeAccount.name })}</span>
                  <span class="desc">{t('intro.account.signedInHint')}</span>
                </div>
                <span class="ok"><Icon name="check" size={14} /></span>
              </div>
            {:else}
              <div class="account-actions">
                <button class="btn btn-primary lg" disabled={busy || preview} onclick={login}>
                  {#if busy}<span class="spinner"></span>{:else}<Icon name="microsoft" size={15} />{/if}{t('welcome.login')}
                </button>
                <span class="desc">{preview ? t('intro.account.previewNote') : t('intro.account.window')}</span>
                {#if app.devAuth}
                  <div class="dev">
                    <input class="field" bind:value={devName} aria-label={t('welcome.devName')} placeholder={t('welcome.devName')} maxlength="16" disabled={busy || preview} />
                    <button class="btn btn-quiet" disabled={busy || preview || devName.trim().length < 3} onclick={devLogin}>{t('welcome.devLogin')}</button>
                  </div>
                {/if}
              </div>
              <ul class="perks">
                <li><Icon name="play" size={13} />{t('intro.account.perkPlay')}</li>
                <li><Icon name="user" size={13} />{t('intro.account.perkFriends')}</li>
                <li><Icon name="sparkle" size={13} />{t('intro.account.perkCapes')}</li>
              </ul>
            {/if}
          {:else if step === 'instance'}
            <header class="head">
              <h2 id="intro-step-title">{t('intro.instance.title')}</h2>
              <p>{t('intro.instance.lead')}{app.instances.length ? ` ${t('intro.instance.existing', { count: app.instances.length })}` : ''}</p>
            </header>
            {#if foundCount > 0}
              <div class="found" in:fadeSlide={{ y: 6, duration: DUR.med }}>
                <span class="found-icon"><Icon name="search" size={16} /></span>
                <span class="text">
                  <span class="name">{t('intro.instance.found', { count: foundCount })}</span>
                  <span class="desc">{foundLaunchers.map((l) => `${l.name} (${l.instances.length})`).join(' · ')}</span>
                </span>
                <button class="btn btn-secondary sm" disabled={preview || busy} onclick={() => openImport()}>{t('intro.instance.adopt')}<Icon name="arrowRight" size={13} /></button>
              </div>
            {/if}
            <div class="modes" role="radiogroup" aria-label={t('intro.instance.title')}>
              {#each [{ id: 'create', icon: 'plus' }, { id: 'import', icon: 'import' }, { id: 'skip', icon: 'clock' }] as const as m (m.id)}
                <button class="mode" class:on={instanceMode === m.id} role="radio" aria-checked={instanceMode === m.id} onclick={() => (instanceMode = m.id)}>
                  <span class="mode-icon"><Icon name={m.icon} size={16} /></span>
                  <span class="text">
                    <span class="name">{t(`intro.instance.${m.id}`)}</span>
                    <span class="desc">{m.id === 'import' && foundCount > 0 ? t('intro.instance.importFound', { count: foundCount }) : t(`intro.instance.${m.id}Text`)}</span>
                  </span>
                </button>
              {/each}
            </div>
            {#if instanceMode === 'create'}
              <div class="create">
                <label class="col">
                  <span class="label">{t('create.name')}</span>
                  <span class="field"><input bind:this={nameInput} bind:value={name} maxlength="64" disabled={busy} onkeydown={(e) => e.key === 'Enter' && create()} /></span>
                </label>
                <VersionPicker bind:loader bind:minecraft bind:loaderVersion />
              </div>
            {:else if instanceMode === 'import'}
              <div class="drop-area">
                <DropZone accept={isImportArchive} directories disabled={preview || dropping || busy || !!app.dialog} padding={18} ondrop={drop}>
                  <span class="drop-hint" aria-live="polite">
                    {#if dropping}<span class="spinner dark"></span>{:else}<Icon name="upload" size={15} />{/if}
                    {t(dropping ? 'welcome.preparingImport' : 'welcome.dropHint')}
                  </span>
                </DropZone>
              </div>
            {:else}
              <p class="skip-note"><Icon name="info" size={14} />{t('intro.instance.skipNote')}</p>
            {/if}
            {#if preview && instanceMode !== 'skip'}<p class="more"><Icon name="info" size={13} />{t('intro.instance.previewNote')}</p>{/if}
          {/if}
        </div>
      {/key}

      <footer class="foot">
        <button class="btn btn-secondary" disabled={busy} title={t('intro.keys.back')} aria-keyshortcuts="Escape" onclick={backward}><Icon name="chevronLeft" size={15} />{t('common.back')}</button>
        <span class="count">{t('intro.stepOf', { n: tracked + 1, total: TRACKED.length })}</span>
        <button class="btn btn-primary" disabled={primaryDisabled} title={t('intro.keys.next')} aria-keyshortcuts="Enter" onclick={primary}>
          {#if busy && step === 'instance'}<span class="spinner"></span>{/if}{step === 'account' && !app.activeAccount ? t('intro.account.later') : primaryLabel}<Icon name="arrowRight" size={15} />
        </button>
      </footer>
    </section>
  {/if}
</main>

<style>
  .intro {
    position: relative;
    flex-grow: 1;
    min-height: 0;
    overflow: auto;
    display: grid;
    place-items: center;
    padding: 28px clamp(16px, 5vw, 48px);
  }
  /* Platz für die Leiste des Testmodus, damit sie nichts verdeckt. */
  .intro.testing {
    padding-top: 72px;
  }
  .preview-bar {
    position: absolute;
    top: 14px;
    left: 50%;
    z-index: 3;
    transform: translateX(-50%);
    width: min(calc(100% - 32px), 640px);
    padding: 8px 8px 8px 14px;
    border-radius: var(--radius-m);
    background: color-mix(in srgb, var(--yellow) 14%, var(--glass-strong));
    box-shadow: inset 0 0 0 1px color-mix(in srgb, var(--yellow) 40%, transparent);
    backdrop-filter: blur(10px);
    color: var(--yellow);
    font-size: 13px;
    display: flex;
    align-items: center;
    gap: 10px;
  }
  .preview-bar .grow {
    color: var(--text);
  }
  h1,
  h2 {
    font-family: var(--display);
    text-transform: uppercase;
    line-height: 1;
    color: var(--text-strong);
  }
  h1 {
    font-size: clamp(38px, 6.5vw, 66px);
  }
  h1 span {
    color: var(--accent-text);
  }
  h2 {
    font-size: 30px;
  }
  .hello {
    width: min(100%, 620px);
    display: flex;
    flex-direction: column;
    align-items: center;
    gap: 14px;
    text-align: center;
  }
  .lead {
    max-width: 520px;
    color: var(--muted);
    font-size: 15px;
    line-height: 1.5;
  }
  .outline {
    margin: 6px 0 10px;
    padding: 0;
    list-style: none;
    display: flex;
    flex-wrap: wrap;
    justify-content: center;
    gap: 8px;
  }
  .outline li {
    height: 34px;
    padding: 0 14px 0 6px;
    border-radius: 999px;
    background: var(--glass);
    box-shadow: inset 0 0 0 1px var(--line);
    color: var(--text-2);
    font-size: 13px;
    font-weight: 600;
    display: flex;
    align-items: center;
    gap: 8px;
  }
  .num {
    width: 22px;
    height: 22px;
    border-radius: 50%;
    background: rgba(255, 255, 255, 0.08);
    color: var(--text-2);
    font-size: 11.5px;
    font-weight: 700;
    display: grid;
    place-items: center;
    flex-shrink: 0;
  }
  .done-icon {
    width: 58px;
    height: 58px;
    border-radius: 16px;
    background: var(--green-bg);
    color: var(--green);
    display: grid;
    place-items: center;
  }
  .summary {
    display: flex;
    flex-wrap: wrap;
    justify-content: center;
    gap: 8px;
  }
  .summary .chip {
    display: inline-flex;
    align-items: center;
    gap: 6px;
  }
  .dot {
    width: 10px;
    height: 10px;
    border-radius: 50%;
    background: linear-gradient(var(--accent-angle), var(--accent-from), var(--accent-to));
  }
  .actions {
    margin-top: 8px;
    display: flex;
    flex-wrap: wrap;
    justify-content: center;
    gap: 10px;
  }
  .panel {
    width: min(100%, clamp(1080px, 50vw, 1320px));
    height: min(100%, clamp(720px, 58vh, 860px));
    min-height: 520px;
    border-radius: var(--radius-xl);
    background: var(--glass-strong);
    border: 1px solid var(--line);
    box-shadow: 0 30px 80px rgba(0, 0, 0, 0.45);
    backdrop-filter: blur(14px);
    display: flex;
    flex-direction: column;
    overflow: hidden;
  }
  .progress {
    flex-shrink: 0;
    padding: 18px 24px;
    border-bottom: 1px solid var(--line);
    display: flex;
    align-items: center;
    gap: 10px;
  }
  .pstep {
    display: flex;
    align-items: center;
    gap: 8px;
    color: var(--muted-2);
    font-size: 13px;
    font-weight: 600;
    white-space: nowrap;
    transition: color var(--dur-med) ease;
  }
  .pstep .num {
    transition: background-color var(--dur-med) ease, color var(--dur-med) ease;
  }
  .pstep.on {
    color: var(--text-strong);
  }
  .pstep.on .num {
    background: var(--accent);
    color: #fff;
  }
  .pstep.past {
    color: var(--text-2);
  }
  .pstep.past .num {
    background: var(--accent-soft-strong);
    color: var(--accent-text);
  }
  .pline {
    flex-grow: 1;
    min-width: 16px;
    height: 2px;
    border-radius: 1px;
    background: var(--line-2);
    transition: background-color var(--dur-med) ease;
  }
  .pline.past {
    background: var(--accent-ring);
  }
  .body {
    flex-grow: 1;
    min-height: 0;
    overflow-y: auto;
    padding: 22px 24px;
    display: flex;
    flex-direction: column;
    gap: 18px;
  }
  .head {
    display: flex;
    flex-direction: column;
    gap: 6px;
  }
  .head p {
    color: var(--muted);
    font-size: 14px;
    line-height: 1.5;
  }
  .label {
    font-size: 12px;
    font-weight: 600;
    letter-spacing: 0.06em;
    text-transform: uppercase;
    color: var(--muted-2);
  }
  .design {
    display: grid;
    grid-template-columns: minmax(0, 1.15fr) minmax(0, 1fr);
    gap: 22px;
    align-items: start;
  }
  .design-controls {
    display: flex;
    flex-direction: column;
    gap: 12px;
  }
  .presets {
    display: grid;
    grid-template-columns: repeat(auto-fit, minmax(96px, 1fr));
    gap: 10px;
    margin-bottom: 6px;
  }
  .preset {
    padding: 0;
    border: 0;
    background: transparent;
    display: flex;
    flex-direction: column;
    gap: 7px;
    color: var(--muted);
    font-size: 13px;
    font-weight: 600;
    text-align: left;
    cursor: pointer;
  }
  .preset .swatch {
    position: relative;
    aspect-ratio: 16 / 9;
    border-radius: var(--radius-m);
    box-shadow: inset 0 0 0 1px var(--line);
    transition: box-shadow var(--dur-fast) ease, transform var(--dur-med) var(--ease-out);
  }
  .preset:hover .swatch {
    transform: translateY(-2px);
  }
  .preset.on .swatch {
    box-shadow: 0 0 0 2px var(--bg), 0 0 0 4px var(--text-strong);
  }
  .preset:hover,
  .preset.on {
    color: var(--text-strong);
  }
  .preset-name {
    padding: 0 2px;
  }
  .tick {
    position: absolute;
    left: 7px;
    bottom: 7px;
    width: 20px;
    height: 20px;
    border-radius: 10px;
    background: var(--text-strong);
    color: #0d0d0f;
    display: grid;
    place-items: center;
  }
  .logo-choice {
    display: flex;
    flex-wrap: wrap;
    align-items: center;
    gap: 6px;
    margin-bottom: 4px;
  }
  .logo-option {
    height: 36px;
    padding: 0 12px 0 8px;
    border: 0;
    border-radius: var(--radius-m);
    background: rgba(255, 255, 255, 0.06);
    color: var(--text-2);
    font-size: 13px;
    font-weight: 600;
    display: flex;
    align-items: center;
    gap: 8px;
    cursor: pointer;
  }
  .logo-option:hover {
    background: rgba(255, 255, 255, 0.1);
  }
  .logo-option.on {
    color: var(--text-strong);
    background: var(--accent-soft);
    box-shadow: inset 0 0 0 1.5px var(--accent-ring);
  }
  .logo-option img,
  .sample-bar img {
    width: 20px;
    height: 20px;
  }
  img.white {
    filter: brightness(0) invert(1);
  }
  .logo-mask {
    width: 20px;
    height: 20px;
    flex-shrink: 0;
    -webkit-mask: url('/img/logo.svg') center / contain no-repeat;
    mask: url('/img/logo.svg') center / contain no-repeat;
  }
  .logo-mask.small {
    width: 18px;
    height: 18px;
  }
  .more,
  .skip-note {
    display: flex;
    gap: 8px;
    color: var(--muted);
    font-size: 12.5px;
    line-height: 1.45;
  }
  .sample {
    padding: 14px;
    border-radius: var(--radius-l);
    background: rgba(0, 0, 0, 0.25);
    box-shadow: inset 0 0 0 1px var(--line);
    display: flex;
    flex-direction: column;
    gap: 12px;
  }
  .sample-label {
    font-size: 11px;
    font-weight: 600;
    letter-spacing: 0.08em;
    text-transform: uppercase;
    color: var(--muted-2);
  }
  .sample-bar {
    height: 34px;
    padding: 0 10px;
    border-radius: var(--radius-m);
    background: rgba(255, 255, 255, 0.04);
    display: flex;
    align-items: center;
    gap: 8px;
  }
  .sample-bar strong {
    font-family: var(--display);
    font-size: 13px;
    letter-spacing: 0.12em;
    color: var(--text-strong);
  }
  .sample-tab {
    padding: 4px 8px;
    border-radius: 6px;
    font-family: var(--display);
    font-size: 11px;
    letter-spacing: 0.06em;
    text-transform: uppercase;
    color: var(--muted-2);
  }
  .sample-tab.on {
    background: rgba(255, 255, 255, 0.1);
    color: var(--text-strong);
  }
  .sample-card {
    padding: 10px;
    border-radius: var(--radius-m);
    background: var(--panel);
    display: flex;
    gap: 12px;
    align-items: center;
  }
  .sample-art {
    width: 56px;
    height: 56px;
    border-radius: 10px;
    flex-shrink: 0;
    background: linear-gradient(var(--accent-angle), var(--accent-from), var(--accent-to));
  }
  .sample-info {
    flex-grow: 1;
    min-width: 0;
    display: flex;
    flex-direction: column;
    gap: 4px;
    font-size: 12px;
    color: var(--muted);
  }
  .sample-info strong {
    font-size: 14px;
    color: var(--text-strong);
  }
  .sample-progress {
    height: 5px;
    border-radius: 3px;
    background: rgba(255, 255, 255, 0.08);
    overflow: hidden;
  }
  .sample-progress span {
    display: block;
    width: 64%;
    height: 100%;
    border-radius: 3px;
    background: linear-gradient(90deg, var(--accent-from), var(--accent-to));
  }
  .sample-actions {
    display: flex;
    align-items: center;
    gap: 8px;
  }
  .list {
    display: flex;
    flex-direction: column;
  }
  .item {
    min-height: 58px;
    padding: 12px 0;
    border-top: 1px solid var(--line);
    display: flex;
    align-items: center;
    gap: 16px;
  }
  .list .item:first-child {
    border-top: 0;
    padding-top: 0;
  }
  .item.column {
    flex-direction: column;
    align-items: stretch;
    gap: 10px;
  }
  .design-controls .item {
    padding-bottom: 0;
  }
  .text {
    flex-grow: 1;
    min-width: 0;
    display: flex;
    flex-direction: column;
    gap: 3px;
  }
  .name {
    font-size: 14px;
    font-weight: 600;
    color: var(--text);
  }
  .desc {
    font-size: 12.5px;
    line-height: 1.45;
    color: var(--muted-2);
  }
  .account {
    padding: 16px;
    border-radius: var(--radius-l);
    background: var(--accent-soft);
    box-shadow: inset 0 0 0 1px var(--accent-ring);
    display: flex;
    align-items: center;
    gap: 14px;
  }
  .ok {
    width: 28px;
    height: 28px;
    border-radius: 50%;
    background: var(--green-bg);
    color: var(--green);
    display: grid;
    place-items: center;
    flex-shrink: 0;
  }
  .account-actions {
    display: flex;
    flex-direction: column;
    align-items: flex-start;
    gap: 10px;
  }
  .dev {
    display: flex;
    gap: 8px;
  }
  .dev .field {
    height: 36px;
    width: 220px;
  }
  .perks {
    margin: 0;
    padding: 0;
    list-style: none;
    display: flex;
    flex-direction: column;
    gap: 8px;
    color: var(--text-2);
    font-size: 13.5px;
  }
  .perks li {
    display: flex;
    align-items: center;
    gap: 10px;
  }
  .perks :global(svg) {
    color: var(--accent-text);
  }
  .found {
    padding: 12px 12px 12px 14px;
    border-radius: var(--radius-m);
    background: var(--accent-soft);
    box-shadow: inset 0 0 0 1px var(--accent-ring);
    display: flex;
    align-items: center;
    gap: 12px;
  }
  .found-icon {
    width: 32px;
    height: 32px;
    border-radius: var(--radius-s);
    background: var(--accent-soft-strong);
    color: var(--accent-text);
    display: grid;
    place-items: center;
    flex-shrink: 0;
  }
  .found .text {
    flex-grow: 1;
    min-width: 0;
  }
  .found .btn {
    flex-shrink: 0;
  }
  .modes {
    display: grid;
    grid-template-columns: repeat(3, minmax(0, 1fr));
    gap: 10px;
  }
  .mode {
    padding: 12px 14px;
    border: 0;
    border-radius: var(--radius-m);
    background: rgba(255, 255, 255, 0.04);
    box-shadow: inset 0 0 0 1px var(--line);
    color: var(--text);
    display: flex;
    align-items: flex-start;
    gap: 12px;
    text-align: left;
    cursor: pointer;
    transition: background-color var(--dur-fast) ease, box-shadow var(--dur-fast) ease;
  }
  .mode:not(.on):hover {
    background: rgba(255, 255, 255, 0.07);
  }
  .mode.on {
    background: var(--accent-soft);
    box-shadow: inset 0 0 0 1.5px var(--accent-ring);
  }
  .mode-icon {
    width: 32px;
    height: 32px;
    border-radius: var(--radius-s);
    background: rgba(255, 255, 255, 0.06);
    color: var(--muted);
    display: grid;
    place-items: center;
    flex-shrink: 0;
  }
  .mode.on .mode-icon {
    background: var(--accent-soft-strong);
    color: var(--accent-text);
  }
  .create {
    display: flex;
    flex-direction: column;
    gap: 14px;
  }
  .create .col {
    display: flex;
    flex-direction: column;
    gap: 6px;
  }
  .drop-area {
    border-radius: var(--radius-l);
    background: rgba(255, 255, 255, 0.03);
  }
  .drop-hint {
    min-height: 120px;
    display: flex;
    align-items: center;
    justify-content: center;
    gap: 8px;
    color: var(--muted);
    font-size: 13.5px;
    text-align: center;
  }
  .foot {
    flex-shrink: 0;
    padding: 14px 24px;
    border-top: 1px solid var(--line);
    display: flex;
    align-items: center;
    gap: 12px;
  }
  .count {
    flex-grow: 1;
    text-align: center;
    font-size: 12.5px;
    color: var(--muted-2);
  }
  /* Im großen Fenster wächst der Inhalt mit, statt Leere zu lassen. */
  @media (min-width: 1200px) and (min-height: 800px) {
    h2 {
      font-size: 38px;
    }
    .progress,
    .foot {
      padding-inline: 36px;
    }
    .body {
      padding: 32px 36px;
      gap: 26px;
    }
    .head p {
      font-size: 15px;
    }
    .design {
      gap: 40px;
    }
    .design-controls {
      gap: 16px;
    }
    .presets {
      gap: 14px;
      margin-bottom: 12px;
    }
    .logo-choice {
      gap: 8px;
      margin-bottom: 10px;
    }
    .item {
      min-height: 66px;
    }
    .sample {
      padding: 20px;
      gap: 18px;
    }
    .sample-bar {
      height: 44px;
      padding: 0 14px;
    }
    .sample-card {
      padding: 16px;
      gap: 18px;
    }
    .sample-art {
      width: 96px;
      height: 96px;
    }
    .sample-info {
      gap: 8px;
      font-size: 13px;
    }
    .sample-info strong {
      font-size: 17px;
    }
  }
  @media (max-width: 760px) {
    .design,
    .modes {
      grid-template-columns: minmax(0, 1fr);
    }
    .plabel {
      display: none;
    }
  }
</style>
