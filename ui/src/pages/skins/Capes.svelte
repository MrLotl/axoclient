<script lang="ts">
  import { onMount } from 'svelte';
  import { flip } from 'svelte/animate';
  import { fadeSlide, pop, stagger, reducedMotion, DUR } from '../../lib/util/motion';

  const delay = stagger(30, 12, 700);
  const flipMs = reducedMotion() ? 0 : DUR.slow;
  import { app } from '../../lib/stores/app.svelte';
  import { call, on } from '../../lib/bridge/bridge';
  import { t } from '../../lib/i18n';
  import Icon from '../../lib/components/Icon.svelte';
  import SkinViewer from '../../lib/components/SkinViewer.svelte';
  import Segmented from '../../lib/components/Segmented.svelte';
  import CapeEditor from './CapeEditor.svelte';
  import CapeUpload from './CapeUpload.svelte';
  import type { CapeView, MojangProfile, OfficialCape } from '../../lib/types';

  let { profile, onchange }: { profile: MojangProfile | null; onchange: () => void } = $props();

  let own = $state<CapeView[]>([]);
  let official = $state<OfficialCape[]>([]);
  let serviceOk = $state(true);
  let editor = $state<null | { cape: CapeView | null } | 'upload'>(null);
  let elytra = $state<'cape' | 'elytra'>('cape');
  // Wie bei Skins: Anklicken zeigt das Cape nur in der Vorschau, erst "Verwenden" setzt es.
  // Mojang sperrt das Cape-Wechseln bei zu vielen Anfragen kurz, deshalb nie direkt beim Klicken.
  type Choice = { kind: 'mojang' | 'official' | 'custom' | 'noMojang' | 'noAxo'; id: string | null; name: string; url: string | null };
  let selected = $state<Choice | null>(null);
  let applying = $state(false);

  async function load() {
    try {
      own = await call<CapeView[]>('capes.list');
    } catch (e) {
      app.error(e);
    }
    try {
      official = await call<OfficialCape[]>('capes.official');
      serviceOk = true;
    } catch {
      official = [];
      serviceOk = false;
    }
  }

  onMount(() => {
    load();
    return on('capes.changed', load);
  });

  const account = $derived(app.activeAccount);
  const mojangActive = $derived(profile?.capes.find((c) => c.active) ?? null);
  const activeOwn = $derived(own.find((c) => c.active));
  const activeOfficial = $derived(official.find((c) => c.active));
  const activeAxoUrl = $derived(activeOwn?.url ?? activeOfficial?.url ?? null);
  const hasAxo = $derived(!!activeOwn || !!activeOfficial);

  function isSelected(kind: Choice['kind'], id: string | null) {
    return selected?.kind === kind && selected.id === id;
  }

  /** Ist die Auswahl schon das, was getragen wird? Dann gibt es nichts zu verwenden. */
  const selectedIsCurrent = $derived(
    !selected
      ? true
      : selected.kind === 'noMojang'
        ? !mojangActive
        : selected.kind === 'noAxo'
          ? !hasAxo
          : selected.kind === 'mojang'
            ? mojangActive?.id === selected.id
            : selected.kind === 'official'
              ? activeOfficial?.id === selected.id
              : activeOwn?.id === selected.id
  );

  // Vorschau: Auswahl, sonst das getragene Cape (Axo geht vor Mojang, so sehen es andere AxoClient-Spieler)
  const previewUrl = $derived(
    !selected
      ? (activeAxoUrl ?? mojangActive?.url ?? null)
      : selected.kind === 'noAxo'
        ? (mojangActive?.url ?? null)
        : selected.kind === 'noMojang'
          ? activeAxoUrl
          : selected.url
  );

  async function applySelected() {
    if (!selected || applying) return;
    const choice = selected;
    applying = true;
    try {
      const ok =
        choice.kind === 'mojang' || choice.kind === 'noMojang'
          ? await setMojang(choice.id)
          : choice.kind === 'noAxo'
            ? await setAxo(null, null)
            : await setAxo(choice.kind, choice.id);
      if (ok) selected = null;
    } finally {
      applying = false;
    }
  }

  async function setMojang(id: string | null): Promise<boolean> {
    try {
      await call('skins.mojangCape', { capeId: id });
      onchange();
      app.toast(t('capes.activeSet'), 'success');
      return true;
    } catch (e) {
      app.error(e);
      return false;
    }
  }

  async function setAxo(source: 'official' | 'custom' | null, id: string | null): Promise<boolean> {
    try {
      await call('capes.setActive', { source, id });
      await load();
      app.toast(t('capes.activeSet'), 'success');
      return true;
    } catch (e) {
      app.error(e);
      return false;
    }
  }

  async function submit(c: CapeView) {
    try {
      own = await call<CapeView[]>('capes.submit', { id: c.id });
      app.toast(t('capes.submitted'), 'success');
    } catch (e) {
      app.error(e);
    }
  }

  async function withdraw(c: CapeView) {
    try {
      own = await call<CapeView[]>('capes.withdraw', { id: c.id });
    } catch (e) {
      app.error(e);
    }
  }

  function remove(c: CapeView) {
    app.dialog = {
      kind: 'confirm',
      data: {
        title: t('capes.deleteTitle', { name: c.name }),
        confirm: t('common.delete'),
        danger: true,
        icon: 'trash',
        onconfirm: async () => {
          try {
            own = await call<CapeView[]>('capes.remove', { id: c.id });
          } catch (e) {
            app.error(e);
          }
        }
      }
    };
  }

  const status = (c: CapeView) => t(`capes.status.${c.status}`);
</script>

<div class="body">
  <div class="stage panel">
    {#if account}
      <SkinViewer
        skin={`/axo/head/${account.uuid.replaceAll('-', '')}`}
        cape={previewUrl}
        elytra={elytra === 'elytra'}
        model={profile?.model === 'slim' ? 'slim' : 'default'}
        width={300}
        height={420}
        facing="back"
        label={t('capes.previewLabel')} />
    {/if}
    <Segmented bind:value={elytra} label={t('capes.previewMode')} options={[{ value: 'cape', label: t('capes.cape') }, { value: 'elytra', label: 'Elytra' }]} />
    <span class="hint" style="text-align: center">{selected ? t('capes.previewOf', { name: selected.name }) : t('capes.howOthersSee')}</span>
    {#if selected}
      <div class="row" in:fadeSlide={{ y: 6 }}>
        <button class="btn btn-ghost sm" onclick={() => (selected = null)}>{t('skins.backToCurrent')}</button>
        <button class="btn btn-grad sm" disabled={applying || selectedIsCurrent} onclick={applySelected}>
          {#if applying}<span class="spinner"></span>{/if}{selectedIsCurrent ? t('skins.active') : t('skins.use')}
        </button>
      </div>
    {/if}
  </div>

  <div class="sections">
    <section class="panel sec">
      <div class="sec-head">
        <h2>{t('capes.mojangTitle')}</h2>
        <span class="hint">{t('capes.mojangHint')}</span>
      </div>
      <div class="capes">
        <button class="cape" class:on={!mojangActive} class:selected={isSelected('noMojang', null)} aria-pressed={isSelected('noMojang', null)}
          onclick={() => (selected = { kind: 'noMojang', id: null, name: t('capes.noCape'), url: null })}>
          <span class="cape-img none"><Icon name="x" size={18} /></span>
          <span class="cape-name">{t('capes.noCape')}</span>
          {#if !mojangActive}<span class="worn">{t('skins.active')}</span>{/if}
        </button>
        {#each profile?.capes ?? [] as c (c.id)}
          <button class="cape" class:on={c.active} class:selected={isSelected('mojang', c.id)} aria-pressed={isSelected('mojang', c.id)}
            onclick={() => (selected = { kind: 'mojang', id: c.id, name: c.alias, url: c.url })}>
            {#if c.url}<span class="cape-img" style="background-image: url('{c.url}')"></span>{/if}
            <span class="cape-name truncate">{c.alias}</span>
            {#if c.active}<span class="worn">{t('skins.active')}</span>{/if}
          </button>
        {:else}
          <span class="hint">{profile ? t('capes.noMojangCapes') : t('service.notSignedIn')}</span>
        {/each}
      </div>
    </section>

    <section class="panel sec">
      <div class="sec-head">
        <h2>{t('capes.axoTitle')}</h2>
        <span class="hint">{t('capes.axoHint')}</span>
      </div>
      {#if !serviceOk}
        <p class="hint">{t('service.unavailable')}</p>
      {:else}
        <div class="capes">
          <button class="cape" class:on={!hasAxo} class:selected={isSelected('noAxo', null)} aria-pressed={isSelected('noAxo', null)}
            onclick={() => (selected = { kind: 'noAxo', id: null, name: t('capes.noAxoCape'), url: null })}>
            <span class="cape-img none"><Icon name="x" size={18} /></span>
            <span class="cape-name">{t('capes.noAxoCape')}</span>
            {#if !hasAxo}<span class="worn">{t('skins.active')}</span>{/if}
          </button>
          {#each official as c (c.id)}
            <button class="cape" class:on={c.active} class:selected={isSelected('official', c.id)} aria-pressed={isSelected('official', c.id)}
              onclick={() => (selected = { kind: 'official', id: c.id, name: c.name, url: c.url })}>
              <span class="cape-img" style="background-image: url('{c.url}')"></span>
              <span class="cape-name truncate">{c.name}</span>
              {#if c.active}<span class="worn">{t('skins.active')}</span>{/if}
            </button>
          {/each}
        </div>
      {/if}
    </section>

    <section class="panel sec">
      <div class="own-head">
        <div class="sec-head grow">
          <h2>{t('capes.ownTitle')}</h2>
          <span class="hint">{t('capes.ownHint')}</span>
        </div>
        <button class="btn btn-second sm" onclick={() => (editor = { cape: null })}><Icon name="pencil" size={13} />{t('capes.paint')}</button>
        <button class="btn btn-second sm" onclick={() => (editor = 'upload')}><Icon name="upload" size={13} />{t('capes.uploadFile')}</button>
      </div>
      <div class="own">
        {#each own as c, i (c.id)}
          <div animate:flip={{ duration: flipMs }} in:fadeSlide|global={{ delay: delay(i), y: -6 }} out:pop={{ scale: 0.94, duration: DUR.med }} class="own-card" class:on={c.active} class:selected={isSelected('custom', c.id)} role="group" aria-label={c.name}>
            <div class="own-tools">
              {#if c.hasEditState}<button class="tool" aria-label={t('common.edit')} title={t('common.edit')} onclick={() => (editor = { cape: c })}><Icon name="edit" size={12} /></button>{/if}
              <button class="tool trash" aria-label={t('capes.deleteNamed', { name: c.name })} title={t('common.delete')} onclick={() => remove(c)}><Icon name="trash" size={12} /></button>
            </div>
            <button class="cape-pick" aria-label={t('capes.previewNamed', { name: c.name })} aria-pressed={isSelected('custom', c.id)}
              onclick={() => (selected = { kind: 'custom', id: c.id, name: c.name, url: c.url })}>
              <span class="cape-img" style="background-image: url('{c.url}')"></span>
            </button>
            <span class="cape-name truncate">{c.name}</span>
            <span class="st {c.status}" title={c.reason ?? ''}>{c.active ? t('skins.active') : status(c)}</span>
            {#if c.status === 'approved'}
              <button class="btn {c.active ? 'btn-ghost' : 'btn-second'} sm full" disabled={c.active} onclick={() => setAxo('custom', c.id)}>{c.active ? t('skins.active') : t('skins.use')}</button>
            {:else if c.status === 'pending'}
              <button class="btn btn-ghost sm full" onclick={() => withdraw(c)}>{t('capes.withdraw')}</button>
            {:else}
              <button class="btn btn-second sm full" disabled={!serviceOk} title={serviceOk ? t('capes.submitHint') : t('service.unavailable')} onclick={() => submit(c)}>
                <Icon name="send" size={12} />{t('capes.submitShort')}
              </button>
            {/if}
          </div>
        {:else}
          <p class="hint">{t('capes.noOwn')}</p>
        {/each}
      </div>
    </section>
  </div>
</div>

{#if editor === 'upload'}
  <CapeUpload onclose={() => (editor = null)} onsaved={load} />
{:else if editor}
  <CapeEditor cape={editor.cape} onclose={() => (editor = null)} onsaved={load} />
{/if}

<style>
  .body {
    flex-grow: 1;
    min-height: 0;
    display: flex;
    gap: 20px;
  }
  .stage {
    width: 340px;
    flex-shrink: 0;
    padding: 20px;
    display: flex;
    flex-direction: column;
    align-items: center;
    justify-content: center;
    gap: 14px;
    background: radial-gradient(120% 70% at 50% 85%, var(--panel-4) 0%, var(--panel-2) 55%, var(--panel) 100%);
  }
  .sections {
    flex-grow: 1;
    min-width: 0;
    overflow-y: auto;
    display: flex;
    flex-direction: column;
    gap: 14px;
  }
  .sec {
    padding: 16px 18px;
    display: flex;
    flex-direction: column;
    gap: 14px;
  }
  .sec-head {
    display: flex;
    flex-direction: column;
    gap: 3px;
  }
  h2 {
    font-family: var(--display);
    font-size: 16px;
    font-weight: 700;
    line-height: 1.1;
    letter-spacing: 0.08em;
    text-transform: uppercase;
    color: var(--text-strong);
  }
  .capes {
    display: flex;
    flex-wrap: wrap;
    gap: 10px;
  }
  .cape {
    width: 124px;
    padding: 12px 10px 10px;
    border: 0;
    border-radius: 10px;
    background: var(--panel-2);
    display: flex;
    flex-direction: column;
    align-items: center;
    gap: 6px;
    cursor: pointer;
    color: var(--text);
  }
  .cape:hover {
    background: var(--panel-3);
  }
  .cape.on {
    background: var(--accent-soft);
    box-shadow: inset 0 0 0 1.5px var(--accent-ring);
  }
  /* Ausgewählt zur Vorschau (noch nicht verwendet): heller Rahmen; getragen: Akzentfläche */
  .cape.selected,
  .own-card.selected {
    box-shadow: inset 0 0 0 2px var(--text-strong);
  }
  .cape.on.selected,
  .own-card.on.selected {
    box-shadow: inset 0 0 0 2px var(--accent-ring);
  }
  .worn {
    font-size: 10.5px;
    font-weight: 600;
    color: var(--accent-text);
  }
  .cape-pick {
    padding: 0;
    border: 0;
    border-radius: 4px;
    background: transparent;
    cursor: pointer;
  }
  .cape-pick:hover .cape-img {
    filter: brightness(1.12);
  }
  .row {
    display: flex;
    gap: 8px;
  }
  .cape-img {
    display: block;
    flex-shrink: 0;
    width: 55px;
    height: 88px;
    border-radius: 4px;
    background-size: 640% 200%;
    background-position: 1.85% 6.25%;
    image-rendering: pixelated;
    background-color: var(--surface);
  }
  .cape-img.small {
    width: 25px;
    height: 40px;
    flex-shrink: 0;
  }
  .cape-img.none {
    display: flex;
    align-items: center;
    justify-content: center;
    color: var(--muted-2);
  }
  .cape-name {
    font-size: 12px;
    font-weight: 600;
    max-width: 100%;
  }
  .own-head {
    display: flex;
    align-items: center;
    gap: 8px;
  }
  .own {
    display: flex;
    flex-wrap: wrap;
    gap: 10px;
  }
  .own-card {
    position: relative;
    width: 150px;
    padding: 12px 10px 10px;
    border-radius: 12px;
    background: var(--panel-2);
    display: flex;
    flex-direction: column;
    align-items: center;
    gap: 6px;
  }
  .own-card.on {
    background: var(--accent-soft);
    box-shadow: inset 0 0 0 1.5px var(--accent-ring);
  }
  .own-card .cape-img {
    margin-bottom: 2px;
  }
  .own-tools {
    position: absolute;
    top: 6px;
    right: 6px;
    display: flex;
    gap: 4px;
    opacity: 0;
    transition: opacity 0.15s ease;
  }
  .own-card:hover .own-tools,
  .own-tools:focus-within {
    opacity: 1;
  }
  .tool {
    width: 24px;
    height: 24px;
    padding: 0;
    border: 0;
    border-radius: 6px;
    background: var(--line-2);
    color: var(--text-2);
    display: flex;
    align-items: center;
    justify-content: center;
    cursor: pointer;
  }
  .tool:hover {
    background: #454545;
  }
  .tool.trash:hover {
    background: var(--red-soft);
    color: var(--red);
  }
  .full {
    width: 100%;
    justify-content: center;
    margin-top: 2px;
  }
  .st {
    font-size: 11.5px;
    color: var(--muted-2);
  }
  .st.pending {
    color: var(--yellow);
  }
  .st.approved {
    color: var(--green);
  }
  .st.rejected {
    color: var(--red);
  }
  .icon-btn.small {
    width: 30px;
    height: 30px;
    color: var(--muted);
  }
</style>
