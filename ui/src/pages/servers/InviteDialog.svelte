<script lang="ts">
  import { onMount, untrack } from 'svelte';
  import { app } from '../../lib/stores/app.svelte';
  import { call } from '../../lib/bridge/bridge';
  import { t } from '../../lib/i18n';
  import Dialog from '../../lib/components/Dialog.svelte';
  import FriendPicker from '../../lib/components/FriendPicker.svelte';
  import Checkbox from '../../lib/components/Checkbox.svelte';
  import Icon from '../../lib/components/Icon.svelte';
  import Segmented from '../../lib/components/Segmented.svelte';
  import { localAddress } from '../../lib/util/localServer';
  import type { ServerPlayers, ServerView, TunnelView } from '../../lib/types';

  let { server, name, tunnel, ontunnel, onclose, onsent }: { server: ServerView; name: string | null; tunnel: TunnelView | null; ontunnel: (enabled: boolean) => Promise<TunnelView>; onclose: () => void; onsent: () => void } = $props();

  // Über AxoClient klappt es immer. Eine Adresse ist nur dann besser, wenn der Server von außen sicher erreichbar ist.
  type Way = 'axoclient' | 'address';
  let picked = $state<Way | null>(null);
  const way = $derived<Way>(!tunnel?.supported ? 'address' : (picked ?? (name ? 'address' : 'axoclient')));

  let selected = $state<string[]>([]);
  let address = $state(untrack(() => name ?? (server.host ? localAddress(server) : '')));
  let edited = $state(false);
  // Der Name führt über AxoClient zum Server, ganz ohne offenen Port.
  const viaName = $derived(!!name && !!tunnel?.publicAddress && address.trim() === name);
  let whitelist = $state(true);
  let whitelistOn = $state<boolean | null>(null);
  let busy = $state(false);

  onMount(async () => {
    try {
      const [players, lan] = await Promise.all([
        call<ServerPlayers>('localServers.players', { id: server.id }),
        call<string | null>('localServers.lanAddress')
      ]);
      whitelistOn = players.whitelistOn;
      whitelist = players.whitelistOn;
      if (!address && !edited && lan) {
        address = `${lan}:${server.port}`;
      }
    } catch (e) {
      app.error(e);
    }
  });

  async function send() {
    busy = true;
    try {
      const target = way === 'address' ? address.trim() : (tunnel?.address ?? (await ontunnel(true)).address);
      await call('localServers.invite', { id: server.id, address: target, recipients: selected, whitelist });
      app.toast(t('localServers.invite.sent', { count: selected.length }), 'success');
      onsent();
      onclose();
    } catch (e) {
      app.error(e);
    } finally {
      busy = false;
    }
  }
</script>

<Dialog title={t('localServers.invite.title', { name: server.name })} subtitle={t('share.hint')} icon="addUser" width={480} {onclose}>
  {#if tunnel?.supported}
    <div class="way">
      <Segmented value={way} label={t('tunnel.way')} onchange={(v) => (picked = v)}
        options={[{ value: 'axoclient', label: t('tunnel.viaAxoclient') }, { value: 'address', label: t('tunnel.viaAddress') }]} />
    </div>
  {/if}
  {#if way === 'axoclient'}
    <p class="hint">{t('tunnel.inviteHint')} {server.host ? t('tunnel.inviteHost', { name: server.host.name }) : t('tunnel.inviteLocal')}</p>
    {#if !server.running}<p class="hint">{t('localServers.invite.off')}</p>{/if}
  {:else}
  <label class="label">
    <span>{t('share.inviteAddress')}</span>
    <span class="field"><input bind:value={address} oninput={() => (edited = true)} placeholder={t('servers.addressPlaceholder')} spellcheck="false" /></span>
  </label>
  {#if server.host}
    {#if !server.running}<p class="hint">{t('localServers.invite.off')}</p>{/if}
  {:else if viaName}
    <p class="hint">{t('tunnel.nameHint')}</p>
    {#if !server.running}<p class="hint">{t('localServers.invite.off')}</p>{/if}
  {:else if !edited}
    <div class="reach">
      <Icon name="warning" size={15} />
      <p>{t('localServers.invite.lanOnly')}</p>
    </div>
  {:else if !server.running}
    <p class="hint">{t('localServers.invite.off')}</p>
  {/if}
  {/if}
  <FriendPicker bind:selected />
  <div class="col" style="gap: 6px">
    <Checkbox bind:checked={whitelist} label={t('localServers.invite.whitelist')} small />
    {#if whitelistOn === false}<p class="hint">{t('localServers.invite.whitelistOff')}</p>{/if}
  </div>
  {#snippet footer()}
    <button class="btn btn-secondary" onclick={onclose}>{t('common.cancel')}</button>
    <button class="btn btn-primary" disabled={selected.length === 0 || busy || (way === 'address' && !address.trim())} onclick={send}>
      {#if busy}<span class="spinner"></span>{/if}{t('localServers.invite.send')}
    </button>
  {/snippet}
</Dialog>

<style>
  /* Nur so breit wie die beiden Optionen, nicht über das ganze Fenster. */
  .way {
    display: flex;
  }
  .reach {
    padding: 10px 12px;
    border-radius: 10px;
    background: color-mix(in srgb, var(--yellow) 10%, transparent);
    font-size: 12.5px;
    line-height: 1.45;
    color: var(--text);
    display: flex;
    align-items: center;
    gap: 10px;
  }
  .reach :global(svg) {
    flex-shrink: 0;
    color: var(--yellow);
  }
  .reach p {
    flex-grow: 1;
  }
</style>
