import { call } from '../bridge/bridge';
import { app } from '../stores/app.svelte';
import { t } from '../i18n';
import { copyText } from './clipboard';

// Lädt ein Log geschwärzt zu mclo.gs hoch und legt den Link in die Zwischenablage.
export async function shareLog(key: string, max = 5000): Promise<string | null> {
  try {
    const url = await call<string>('console.share', { key, max });
    await copyText(url);
    app.toast(t('console.shared'), 'success', { label: t('common.open'), run: () => call('shell.openUrl', { url }) });
    return url;
  } catch (e) {
    app.error(e);
    return null;
  }
}
