<script lang="ts">
  import { untrack } from 'svelte';
  import { app } from '../../lib/stores/app.svelte';
  import { BridgeError, call } from '../../lib/bridge/bridge';
  import { t, tr } from '../../lib/i18n';
  import Dialog from '../../lib/components/Dialog.svelte';
  import Icon from '../../lib/components/Icon.svelte';
  import Checkbox from '../../lib/components/Checkbox.svelte';
  import { serverNameProblem, suggestServerName } from '../../lib/util/serverName';
  import type { ServerNameList, ServerView, TunnelView } from '../../lib/types';

  // Name im Internet: damit treten Freunde ohne IP und Port bei.
  let { server, names, tunnel, onclose }: { server: ServerView; names: ServerNameList; tunnel: TunnelView | null; onclose: () => void } = $props();

  const current = $derived(names.names.find((n) => n.server === server.id) ?? null);
  const others = $derived(names.names.filter((n) => n.server !== server.id));
  const full = $derived(!current && names.names.length >= names.max);

  let name = $state(untrack(() => current?.name ?? suggestServerName(server.name)));
  // Über AxoClient darf jeder beitreten, der den Namen kennt. Dann muss auch kein Port offen sein.
  const shareable = $derived(!!tunnel?.supported && tunnel.publicAddress !== undefined && server.software !== 'velocity');
  const wasOnly = untrack(() => !!current && !tunnel?.publicAddress);
  let inviteOnly = $state(wasOnly);
  let busy = $state(false);
  let failure = $state<string | null>(null);

  const errorText = (e: unknown) => (e instanceof BridgeError ? tr(e.text) : String(e));
  const problem = $derived(name ? serverNameProblem(name) : null);

  async function save() {
    busy = true;
    failure = null;
    const change = shareable && inviteOnly !== !tunnel?.publicAddress;
    try {
      if (change) {
        await call('localServers.setTunnelPublic', { id: server.id, enabled: !inviteOnly });
      }
      const saved = await call<{ address: string }>('serverNames.set', { id: server.id, name }).catch(async (e) => {
        if (change) {
          await call('localServers.setTunnelPublic', { id: server.id, enabled: inviteOnly }).catch(() => {});
        }
        throw e;
      });
      app.toast(t('serverNames.saved', { address: saved.address }), 'success');
      onclose();
    } catch (e) {
      failure = errorText(e);
    } finally {
      busy = false;
    }
  }

  async function release(id: string) {
    busy = true;
    failure = null;
    try {
      await call('serverNames.release', { id });
      if (id === server.id) {
        onclose();
      }
    } catch (e) {
      failure = errorText(e);
    } finally {
      busy = false;
    }
  }
</script>

<Dialog title={t('serverNames.title')} subtitle={t('serverNames.subtitle')} icon="globe" width={480} {onclose}>
  {#if full}
    <p class="hint">{t('serverNames.full', { count: names.max })}</p>
  {:else}
    <label class="label">
      <span>{t('serverNames.label')}</span>
      <span class="field" class:invalid={!!problem}>
        <input value={name} oninput={(e) => { name = e.currentTarget.value.toLowerCase().replace(/\s+/g, '-'); e.currentTarget.value = name; failure = null; }}
          maxlength="24" spellcheck="false" autocomplete="off" data-autofocus />
        <span class="domain">.{names.domain}</span>
      </span>
      <span class="hint" class:bad={!!problem}>{problem ? t(problem) : t(shareable ? 'serverNames.hintShort' : 'serverNames.hint')}</span>
    </label>
    {#if shareable}
      <div class="access">
        <Checkbox bind:checked={inviteOnly} label={t('tunnel.inviteOnly')} small />
        <p class="hint">{t(server.host ? (inviteOnly ? 'serverNames.onlyInvited' : 'serverNames.everyone') : inviteOnly ? 'serverNames.onlyInvitedLocal' : 'serverNames.everyoneLocal')}</p>
      </div>
    {/if}
  {/if}
  {#if others.length}
    <div class="others">
      <span class="caption">{t('serverNames.others')}</span>
      {#each others as other (other.server)}
        <div class="other"><span class="mono truncate">{other.address}</span><button class="btn btn-quiet sm" disabled={busy} onclick={() => release(other.server)}>{t('serverNames.release')}</button></div>
      {/each}
    </div>
  {/if}
  {#if failure}
    <p class="failure" role="alert"><Icon name="warning" size={14} />{failure}</p>
    {#if shareable && inviteOnly}<p class="hint">{t('serverNames.notNeeded')}</p>{/if}
  {/if}
  {#snippet footer()}
    {#if current}<button class="btn btn-quiet release" disabled={busy} onclick={() => release(server.id)}>{t('serverNames.release')}</button>{/if}
    <button class="btn btn-secondary" onclick={onclose}>{t('common.cancel')}</button>
    {#if !full}
      <button class="btn btn-primary" disabled={busy || !name || !!problem || (name === current?.name && inviteOnly === wasOnly)} onclick={save}>
        {#if busy}<span class="spinner"></span>{t('serverNames.checking')}{:else}{t('common.save')}{/if}
      </button>
    {/if}
  {/snippet}
</Dialog>

<style>
  .domain {
    flex-shrink: 0;
    font-size: 13px;
    color: var(--muted-2);
  }
  .bad {
    color: var(--red);
  }
  .access {
    display: flex;
    flex-direction: column;
    gap: 6px;
  }
  .others {
    display: flex;
    flex-direction: column;
    gap: 4px;
  }
  .caption {
    font-size: 13px;
    color: var(--muted);
  }
  .other {
    display: flex;
    align-items: center;
    justify-content: space-between;
    gap: 12px;
  }
  .mono {
    font-family: var(--mono);
    font-size: 12.5px;
  }
  .failure {
    font-size: 13px;
    line-height: 1.45;
    color: var(--yellow);
    display: flex;
    gap: 8px;
  }
  .failure :global(svg) {
    flex-shrink: 0;
    margin-top: 2px;
  }
  .release {
    margin-right: auto;
    color: var(--red);
  }
</style>
