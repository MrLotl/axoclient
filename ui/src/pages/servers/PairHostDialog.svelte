<script lang="ts">
  import Dialog from '../../lib/components/Dialog.svelte';
  import Icon from '../../lib/components/Icon.svelte';
  import { app } from '../../lib/stores/app.svelte';
  import { BridgeError, call } from '../../lib/bridge/bridge';
  import { t, tr } from '../../lib/i18n';
  import { copyText } from '../../lib/util/clipboard';
  import { formatPairingCode } from '../../lib/util/remoteHost';
  import type { RemoteHost } from '../../lib/types';

  // Verbindet AxoClient mit dem Server-Programm auf einem anderen Rechner: Befehl dort ausführen, Code hier eingeben.
  let { onclose, onpaired }: { onclose: () => void; onpaired: (host: RemoteHost) => void } = $props();

  // Das Programm heißt je Prozessor anders, den richtigen Namen setzt die Konsole selbst ein.
  const command =
    'curl -fLo axoserver https://github.com/MrLotl/AxoClient/releases/latest/download/axoserver-linux-$(uname -m) && chmod +x axoserver && ./axoserver';

  let code = $state('');
  let busy = $state(false);
  let copied = $state(false);
  let problem = $state<string | null>(null);
  const complete = $derived(code.length === 19);

  async function copy() {
    await copyText(command);
    copied = true;
    setTimeout(() => (copied = false), 1500);
  }

  async function pair() {
    if (!complete || busy) {
      return;
    }
    busy = true;
    problem = null;
    try {
      const host = await call<RemoteHost>('remoteHosts.pair', { code });
      app.toast(t('remote.pair.done', { name: host.name }), 'success');
      onclose();
      onpaired(host);
    } catch (e) {
      if (e instanceof BridgeError) {
        problem = tr(e.text);
      } else {
        app.error(e);
      }
    } finally {
      busy = false;
    }
  }
</script>

<Dialog title={t('remote.pair.title')} subtitle={t('remote.pair.subtitle')} icon="globe" width={560} {onclose}>
  <ol class="steps">
    <li>
      <span class="number" aria-hidden="true">1</span>
      <div class="step">
        <span class="name">{t('remote.pair.runTitle')}</span>
        <span class="hint">{t('remote.pair.runHint')}</span>
        <div class="command">
          <code>{command}</code>
          <button class="icon-btn small" aria-label={t('remote.pair.copy')} title={t('remote.pair.copy')} onclick={copy}><Icon name={copied ? 'check' : 'copy'} size={14} /></button>
        </div>
      </div>
    </li>
    <li>
      <span class="number" aria-hidden="true">2</span>
      <div class="step">
        <label class="name" for="pair-code">{t('remote.pair.codeTitle')}</label>
        <span class="field code" class:invalid={!!problem}>
          <input
            id="pair-code"
            value={code}
            oninput={(e) => {
              code = e.currentTarget.value = formatPairingCode(e.currentTarget.value);
              problem = null;
            }}
            onkeydown={(e) => e.key === 'Enter' && pair()}
            placeholder="XXXX-XXXX-XXXX-XXXX"
            autocomplete="off"
            spellcheck="false"
            data-autofocus />
        </span>
        {#if problem}<span class="error-text" role="alert">{problem}</span>{/if}
      </div>
    </li>
  </ol>
  <p class="secure"><Icon name="lock" size={14} />{t('remote.pair.secure')}</p>
  {#snippet footer()}
    <button class="btn btn-ghost" onclick={onclose}>{t('common.cancel')}</button>
    <button class="btn btn-grad" disabled={!complete || busy} onclick={pair}>{#if busy}<span class="spinner"></span>{/if}{t('remote.pair.connect')}</button>
  {/snippet}
</Dialog>

<style>
  .steps {
    margin: 0;
    padding: 0;
    list-style: none;
    display: flex;
    flex-direction: column;
    gap: 20px;
  }
  li {
    display: flex;
    gap: 14px;
  }
  .number {
    width: 26px;
    height: 26px;
    flex-shrink: 0;
    border-radius: 50%;
    background: var(--accent-soft);
    color: var(--accent-text);
    font-size: 13px;
    font-weight: 700;
    display: grid;
    place-items: center;
  }
  .step {
    flex-grow: 1;
    min-width: 0;
    padding-top: 3px;
    display: flex;
    flex-direction: column;
    gap: 8px;
  }
  .name {
    font-size: 14px;
    font-weight: 600;
    color: var(--text);
  }
  .command {
    padding: 10px 8px 10px 12px;
    border-radius: var(--radius-m);
    background: var(--field);
    display: flex;
    align-items: flex-start;
    gap: 8px;
  }
  .command code {
    flex-grow: 1;
    min-width: 0;
    font-family: var(--mono);
    font-size: 12px;
    line-height: 1.5;
    color: var(--text-2);
    overflow-wrap: anywhere;
    user-select: text;
  }
  .code {
    height: 46px;
  }
  .code input {
    font-family: var(--mono);
    font-size: 18px;
    letter-spacing: 0.06em;
    text-transform: uppercase;
  }
  .secure {
    font-size: 12.5px;
    line-height: 1.45;
    color: var(--muted-2);
    display: flex;
    gap: 8px;
  }
  .secure :global(svg) {
    flex-shrink: 0;
    margin-top: 2px;
  }
</style>
