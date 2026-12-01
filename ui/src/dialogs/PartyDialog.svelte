<script lang="ts">
  import Dialog from '../lib/components/Dialog.svelte';
  import Icon from '../lib/components/Icon.svelte';
  import Head from '../lib/components/Head.svelte';
  import FriendPicker from '../lib/components/FriendPicker.svelte';
  import { app } from '../lib/stores/app.svelte';
  import { call } from '../lib/bridge/bridge';
  import { t } from '../lib/i18n';
  import type { Party } from '../lib/types';

  let { onclose }: { onclose: () => void } = $props();

  let selected = $state<string[]>([]);
  // Ohne Gruppe geht es gleich ums Einladen
  let inviting = $state(app.party === null);
  let address = $state(app.party?.address ?? '');
  let busy = $state(false);

  const party = $derived(app.party);
  const leading = $derived(party !== null && party.leader === app.social.me?.uuid);

  async function run(work: () => Promise<unknown>, done?: () => void) {
    busy = true;
    try {
      await work();
      done?.();
    } catch (e) {
      app.error(e);
    } finally {
      busy = false;
    }
  }

  function invite() {
    run(
      async () => (app.party = await call<Party>('party.invite', { uuids: selected })),
      () => {
        app.toast(t('party.invited', { count: selected.length }), 'success');
        selected = [];
        inviting = false;
      }
    );
  }

  function move() {
    run(
      () => call('party.move', { address: address.trim(), minecraft: null }),
      () => {
        app.toast(t('party.moved'), 'success');
        onclose();
        app.joinAddress(address.trim());
      }
    );
  }

  function leave() {
    run(() => call('party.leave'), onclose);
  }
</script>

<Dialog title={t('party.title')} subtitle={t('party.hint')} icon="party" width={480} {onclose}>
  {#if party}
    <div class="members">
      {#each party.members as member (member.uuid)}
        <div class="member">
          <Head uuid={member.uuid} size={32} radius={6} />
          <span class="name truncate">{member.name}</span>
          {#if member.uuid === party.leader}<span class="chip">{t('party.leader')}</span>{/if}
          {#if leading && member.uuid !== party.leader}
            <button class="icon-btn flat" aria-label={t('party.kick', { name: member.name })} title={t('party.kick', { name: member.name })} onclick={() => run(() => call('party.kick', { uuid: member.uuid }))}>
              <Icon name="x" size={13} />
            </button>
          {/if}
        </div>
      {/each}
      {#each party.invited as member (member.uuid)}
        <div class="member pending">
          <Head uuid={member.uuid} size={32} radius={6} dim />
          <span class="name truncate">{member.name}</span>
          <span class="chip">{t('party.pending')}</span>
        </div>
      {/each}
    </div>
    {#if leading}
      <label class="label">
        <span>{t('party.moveLabel')}</span>
        <span class="row">
          <span class="field grow"><input bind:value={address} placeholder={t('servers.addressPlaceholder')} spellcheck="false" /></span>
          <button class="btn btn-second" disabled={busy || !address.trim()} onclick={move}><Icon name="play" size={13} />{t('party.move')}</button>
        </span>
      </label>
      <p class="hint">{t('party.moveHint')}</p>
    {/if}
  {/if}
  {#if inviting}
    <FriendPicker bind:selected />
  {/if}
  {#snippet footer()}
    {#if party}
      <button class="btn btn-danger" disabled={busy} onclick={leave}>{t('party.leave')}</button>
      <div class="grow"></div>
      <button class="btn btn-second" onclick={() => { onclose(); app.chat = 'party'; }}><Icon name="chat" size={14} />{t('chat.open')}</button>
    {:else}
      <button class="btn btn-ghost" onclick={onclose}>{t('common.cancel')}</button>
    {/if}
    {#if inviting}
      <button class="btn btn-grad" disabled={busy || selected.length === 0} onclick={invite}>{#if busy}<span class="spinner"></span>{/if}{t('party.invite')}</button>
    {:else}
      <button class="btn btn-grad" onclick={() => (inviting = true)}><Icon name="addUser" size={14} />{t('party.inviteMore')}</button>
    {/if}
  {/snippet}
</Dialog>

<style>
  .members {
    display: flex;
    flex-direction: column;
    gap: 4px;
  }
  .member {
    padding: 6px 8px;
    border-radius: 8px;
    background: var(--panel-3);
    display: flex;
    align-items: center;
    gap: 10px;
  }
  .member.pending {
    background: transparent;
    box-shadow: inset 0 0 0 1px var(--line);
  }
  .name {
    flex-grow: 1;
    min-width: 0;
    font-size: 13.5px;
    font-weight: 600;
  }
</style>
