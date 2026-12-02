<script lang="ts">
  import { onMount } from 'svelte';
  import Dialog from '../lib/components/Dialog.svelte';
  import Icon from '../lib/components/Icon.svelte';
  import { app } from '../lib/stores/app.svelte';
  import { call } from '../lib/bridge/bridge';
  import { t, has } from '../lib/i18n';
  import { keyLabel, keyFromEvent, keyFromMouse } from '../lib/util/keys';
  import type { KeyConflict } from '../lib/types';

  // Wie ein Merge-Konflikt: je Taste entscheiden, welche Aktion sie behält; die anderen bekommen eine neue oder keine Taste
  let { instanceId, name, onclose }: { instanceId: string; name: string; onclose: () => void } = $props();
  let conflicts = $state<KeyConflict[] | null>(null);
  let keep = $state<Record<string, string>>({});
  let target = $state<Record<string, string>>({});
  let capturing = $state<string | null>(null);
  let busy = $state(false);

  onMount(() => load());

  async function load(list?: KeyConflict[]) {
    try {
      conflicts = list ?? (await call<KeyConflict[]>('keys.conflicts', { id: instanceId }));
      for (const conflict of conflicts) {
        // Vorschlag: Minecraft behält die Taste, die Mods müssen weichen
        keep[conflict.key] = (conflict.bindings.find((b) => b.owner === 'minecraft') ?? conflict.bindings[0]).option;
      }
    } catch (e) {
      app.error(e);
    }
  }

  function actionLabel(action: string, owner: string) {
    if (has(`keys.actions.${action}`)) return t(`keys.actions.${action}`);
    const parts = action.split('.').slice(owner === 'minecraft' ? 1 : 2);
    const text = parts.join(' ').replace(/[_-]/g, ' ').replace(/([a-z])([A-Z])/g, '$1 $2');
    return text.charAt(0).toUpperCase() + text.slice(1);
  }

  const ownerLabel = (owner: string) => (owner === 'minecraft' ? 'Minecraft' : owner);

  function capture(option: string) {
    capturing = option;
  }

  function onkeydown(e: KeyboardEvent) {
    if (!capturing) return;
    e.preventDefault();
    e.stopPropagation();
    if (e.key === 'Escape') {
      capturing = null;
      return;
    }
    const key = keyFromEvent(e);
    if (key) {
      target[capturing] = key;
      capturing = null;
    }
  }

  function onmousedown(e: MouseEvent, option: string) {
    if (capturing !== option) return;
    e.preventDefault();
    target[option] = keyFromMouse(e.button);
    capturing = null;
  }

  const changes = $derived(
    (conflicts ?? []).flatMap((conflict) =>
      conflict.bindings
        .filter((b) => b.option !== keep[conflict.key])
        .map((b) => ({ option: b.option, key: target[b.option] ?? 'key.keyboard.unknown' }))
    )
  );

  async function save() {
    busy = true;
    try {
      const rest = await call<KeyConflict[]>('keys.resolve', { id: instanceId, changes });
      if (rest.length === 0) {
        app.toast(t('keys.solved'), 'success');
        onclose();
      } else {
        // Eine neue Taste war schon belegt: die neuen Konflikte gleich weiter lösen
        target = {};
        app.toast(t('keys.newConflicts', { count: rest.length }), 'info');
        await load(rest);
      }
    } catch (e) {
      app.error(e);
    } finally {
      busy = false;
    }
  }
</script>

<svelte:window onkeydowncapture={onkeydown} />

<Dialog title={t('keys.title')} subtitle={t('keys.subtitle', { name })} icon="grid" width={640} {onclose}>
  {#if conflicts === null}
    <p class="hint">{t('keys.loading')}</p>
  {:else if conflicts.length === 0}
    <p class="hint">{t('keys.none')}</p>
  {:else}
    <div class="list">
      {#each conflicts as conflict (conflict.key)}
        <div class="conflict">
          <div class="head"><kbd>{keyLabel(conflict.key)}</kbd><span>{t('keys.usedBy', { count: conflict.bindings.length })}</span></div>
          {#each conflict.bindings as binding (binding.option)}
            {@const keeps = keep[conflict.key] === binding.option}
            <div class="binding" class:keeps>
              <label class="radio">
                <input type="radio" name={conflict.key} checked={keeps} onchange={() => (keep[conflict.key] = binding.option)} />
                <span class="text">
                  <span class="action">{actionLabel(binding.action, binding.owner)}</span>
                  <span class="owner">{ownerLabel(binding.owner)}</span>
                </span>
              </label>
              {#if keeps}
                <span class="state ok"><Icon name="check" size={12} />{t('keys.keeps', { key: keyLabel(conflict.key) })}</span>
              {:else}
                <button
                  class="btn btn-flat sm capture"
                  class:active={capturing === binding.option}
                  onclick={() => capture(binding.option)}
                  onmousedown={(e) => onmousedown(e, binding.option)}
                  oncontextmenu={(e) => capturing === binding.option && e.preventDefault()}>
                  {#if capturing === binding.option}{t('keys.press')}{:else if target[binding.option]}<kbd>{keyLabel(target[binding.option])}</kbd>{:else}{t('keys.unbound')}{/if}
                </button>
                {#if target[binding.option]}
                  <button class="icon-btn flat" aria-label={t('keys.clear')} title={t('keys.clear')} onclick={() => delete target[binding.option]}><Icon name="x" size={12} /></button>
                {/if}
              {/if}
            </div>
          {/each}
        </div>
      {/each}
    </div>
    <p class="hint"><Icon name="info" size={12} />{t('keys.hint')}</p>
  {/if}

  {#snippet footer()}
    <button class="btn btn-ghost" onclick={onclose}>{t('common.cancel')}</button>
    <button class="btn btn-grad" disabled={busy || !conflicts?.length} onclick={save}>{t('keys.apply')}</button>
  {/snippet}
</Dialog>

<style>
  .list {
    max-height: 460px;
    overflow-y: auto;
    display: flex;
    flex-direction: column;
    gap: 12px;
  }
  .conflict {
    padding: 12px;
    border-radius: 10px;
    background: rgba(0, 0, 0, 0.2);
    box-shadow: inset 0 0 0 1px var(--line);
    display: flex;
    flex-direction: column;
    gap: 6px;
  }
  .head {
    display: flex;
    align-items: center;
    gap: 10px;
    font-size: 12px;
    color: var(--muted);
    margin-bottom: 2px;
  }
  kbd {
    display: inline-flex;
    align-items: center;
    min-width: 24px;
    height: 24px;
    padding: 0 7px;
    border-radius: 6px;
    background: var(--panel-4);
    box-shadow: inset 0 -2px 0 rgba(0, 0, 0, 0.35);
    font-family: var(--mono);
    font-size: 12px;
    color: var(--text-strong);
  }
  .binding {
    display: flex;
    align-items: center;
    gap: 10px;
    padding: 6px 8px;
    border-radius: 8px;
  }
  .binding.keeps {
    background: rgba(80, 200, 120, 0.08);
  }
  .radio {
    flex-grow: 1;
    min-width: 0;
    display: flex;
    align-items: center;
    gap: 10px;
    cursor: pointer;
  }
  .radio input {
    accent-color: var(--accent-from);
  }
  .text {
    min-width: 0;
    display: flex;
    flex-direction: column;
  }
  .action {
    font-size: 13px;
    color: var(--text-strong);
  }
  .owner {
    font-size: 11.5px;
    color: var(--muted-2);
  }
  .state.ok {
    display: flex;
    align-items: center;
    gap: 5px;
    font-size: 12px;
    color: #8fe0a8;
  }
  .capture {
    min-width: 150px;
    justify-content: center;
  }
  .capture.active {
    box-shadow: inset 0 0 0 1.5px var(--accent-from);
  }
  .hint {
    display: flex;
    align-items: flex-start;
    gap: 6px;
    margin-top: 10px;
    font-size: 12px;
    line-height: 1.45;
    color: var(--muted);
  }
</style>
