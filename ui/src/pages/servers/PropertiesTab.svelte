<script lang="ts">
  import { onMount } from 'svelte';
  import { app } from '../../lib/stores/app.svelte';
  import { call } from '../../lib/bridge/bridge';
  import { t } from '../../lib/i18n';
  import Icon from '../../lib/components/Icon.svelte';
  import Toggle from '../../lib/components/Toggle.svelte';
  import Select from '../../lib/components/Select.svelte';
  import type { ServerView } from '../../lib/types';

  let { server, onrestart }: { server: ServerView; onrestart: () => void } = $props();

  type Props = Record<string, string>;

  let saved = $state<Props | null>(null);
  let values = $state<Props>({});
  let saving = $state(false);
  let changedWhileRunning = $state(false);

  const dirty = $derived(saved !== null && Object.keys(saved).some((k) => saved![k] !== values[k]));

  async function load() {
    try {
      saved = await call<Props>('localServers.properties', { id: server.id });
      values = { ...saved };
    } catch (e) {
      app.error(e);
    }
  }

  onMount(load);

  async function save() {
    saving = true;
    try {
      saved = await call<Props>('localServers.saveProperties', { id: server.id, values });
      values = { ...saved };
      if (server.running) {
        changedWhileRunning = true;
      } else {
        app.toast(t('localServers.properties.saved'), 'success');
      }
    } catch (e) {
      app.error(e);
    } finally {
      saving = false;
    }
  }

  const flag = (key: string) => values[key] === 'true';
  const setFlag = (key: string, v: boolean) => (values[key] = v ? 'true' : 'false');

  const choices = {
    gamemode: ['survival', 'creative', 'adventure', 'spectator'],
    difficulty: ['peaceful', 'easy', 'normal', 'hard']
  };

  const groups: { title: string; hint: string; rows: { key: string; kind: 'flag' | 'number' | 'text' | 'choice'; min?: number; max?: number }[] }[] = [
    {
      title: 'world',
      hint: 'worldHint',
      rows: [
        { key: 'gamemode', kind: 'choice' },
        { key: 'difficulty', kind: 'choice' },
        { key: 'hardcore', kind: 'flag' },
        { key: 'level-seed', kind: 'text' }
      ]
    },
    {
      title: 'rules',
      hint: 'rulesHint',
      rows: [
        { key: 'pvp', kind: 'flag' },
        { key: 'allow-flight', kind: 'flag' },
        { key: 'allow-nether', kind: 'flag' },
        { key: 'enable-command-block', kind: 'flag' },
        { key: 'spawn-protection', kind: 'number', min: 0, max: 256 }
      ]
    },
    {
      title: 'access',
      hint: 'accessHint',
      rows: [
        { key: 'motd', kind: 'text' },
        { key: 'online-mode', kind: 'flag' }
      ]
    },
    {
      title: 'performance',
      hint: 'performanceHint',
      rows: [
        { key: 'view-distance', kind: 'number', min: 2, max: 32 },
        { key: 'simulation-distance', kind: 'number', min: 2, max: 32 }
      ]
    }
  ];

  const label = (key: string) => t(`localServers.properties.keys.${key}`);
  const hint = (key: string) => t(`localServers.properties.hints.${key}`);
</script>

<div class="wrap">
  <div class="scroll">
    {#if changedWhileRunning && server.running}
      <div class="banner">
        <Icon name="info" size={15} />
        <span class="grow">{t('localServers.properties.restartNeeded')}</span>
        <button class="btn btn-secondary sm" onclick={() => { changedWhileRunning = false; onrestart(); }}><Icon name="refresh" size={13} />{t('localServers.properties.restart')}</button>
      </div>
    {/if}
    {#if saved}
      <div class="layout">
        {#each groups as group (group.title)}
          <section class="group">
            <header class="panel-head stacked flush">
              <h2 class="panel-title">{t(`localServers.properties.groups.${group.title}`)}</h2>
              <p class="panel-hint">{t(`localServers.properties.groups.${group.hint}`)}</p>
            </header>
            {#each group.rows as row (row.key)}
              <div class="item">
                <div class="text">
                  <span class="name">{label(row.key)}</span>
                  <span class="desc">{hint(row.key)}</span>
                </div>
                {#if row.kind === 'flag'}
                  <Toggle checked={flag(row.key)} label={label(row.key)} onchange={(v) => setFlag(row.key, v)} />
                {:else if row.kind === 'choice'}
                  <Select value={values[row.key]} label={label(row.key)} width="170px"
                    options={choices[row.key as keyof typeof choices].map((v) => ({ value: v, label: t(`localServers.properties.values.${v}`) }))}
                    onchange={(v) => (values[row.key] = v)} />
                {:else if row.kind === 'number'}
                  <span class="field num">
                    <input type="number" min={row.min} max={row.max} value={values[row.key]} aria-label={label(row.key)}
                      oninput={(e) => (values[row.key] = (e.currentTarget as HTMLInputElement).value)} />
                  </span>
                {:else}
                  <span class="field text-field">
                    <input value={values[row.key]} maxlength={row.key === 'motd' ? 120 : 64} spellcheck="false" aria-label={label(row.key)}
                      oninput={(e) => (values[row.key] = (e.currentTarget as HTMLInputElement).value)} />
                  </span>
                {/if}
              </div>
            {/each}
          </section>
        {/each}
      </div>
    {/if}
  </div>

  <div class="savebar" class:visible={dirty}>
    <span class="grow">{server.running ? t('localServers.properties.unsavedRunning') : t('instance.settings.unsaved')}</span>
    <button class="btn btn-secondary" onclick={() => saved && (values = { ...saved })}>{t('common.cancel')}</button>
    <button class="btn btn-primary" disabled={saving} onclick={save}>{t('common.save')}</button>
  </div>
</div>

<style>
  .wrap {
    position: relative;
    flex-grow: 1;
    min-height: 0;
    display: flex;
    flex-direction: column;
  }
  .scroll {
    flex-grow: 1;
    min-height: 0;
    overflow-y: auto;
    padding-bottom: 72px;
    display: flex;
    flex-direction: column;
    gap: 12px;
  }
  .banner {
    padding: 10px 12px 10px 14px;
    border-radius: var(--radius-l);
    background: var(--accent-soft);
    color: var(--text);
    font-size: 13px;
    display: flex;
    align-items: center;
    gap: 10px;
  }
  .grow {
    flex-grow: 1;
    min-width: 0;
  }
  .layout {
    display: grid;
    grid-template-columns: repeat(2, minmax(0, 1fr));
    gap: 12px;
    align-items: start;
  }
  @media (max-width: 1000px) {
    .layout {
      grid-template-columns: minmax(0, 1fr);
    }
  }
  .group {
    padding: 4px 20px 6px;
    border-radius: var(--radius-l);
    background: var(--glass);
    border: 1px solid var(--line);
    display: flex;
    flex-direction: column;
    min-width: 0;
  }
  .flush {
    padding-left: 0;
    padding-right: 0;
  }
  .item {
    min-height: 58px;
    padding: 12px 0;
    border-top: 1px solid var(--line);
    display: flex;
    align-items: center;
    gap: 16px;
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
    color: var(--muted-2);
    line-height: 1.45;
  }
  .num {
    width: 90px;
    flex-shrink: 0;
  }
  .text-field {
    width: 240px;
    flex-shrink: 1;
    min-width: 120px;
  }
  .savebar {
    position: absolute;
    left: 0;
    right: 0;
    bottom: 0;
    padding: 10px 12px 10px 18px;
    border-radius: var(--radius-l);
    background: var(--glass-strong);
    backdrop-filter: blur(14px);
    box-shadow: 0 16px 40px rgba(0, 0, 0, 0.45), inset 0 0 0 1px var(--line-2);
    font-size: 13px;
    display: flex;
    align-items: center;
    gap: 8px;
    transform: translateY(calc(100% + 16px));
    opacity: 0;
    pointer-events: none;
    transition:
      transform var(--dur-med) ease,
      opacity var(--dur-med) ease;
  }
  .savebar.visible {
    transform: none;
    opacity: 1;
    pointer-events: auto;
  }
</style>
