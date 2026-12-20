import { app } from '../stores/app.svelte';
import { call } from '../bridge/bridge';
import { t } from '../i18n';
import { backdrop, type BackdropSource } from './art';
import { addressOf } from './remoteHost';
import type { ServerSoftware, ServerView } from '../types';

export type ServerPhase = 'stopped' | 'starting' | 'running' | 'stopping';

export const softwareName: Record<ServerSoftware, string> = { vanilla: 'Vanilla', paper: 'Paper', fabric: 'Fabric', velocity: 'Velocity' };

export const localAddress = (s: ServerView) => addressOf(s);

export const backdropSource = (s: ServerView): BackdropSource => ({
  id: s.id,
  minecraftVersion: s.software === 'velocity' ? '' : s.version,
  bannerUrl: s.bannerUrl,
  gradientOnly: s.gradientOnly,
  panoramaView: s.panoramaView
});

export const serverArt = (s: ServerView) => backdrop(backdropSource(s), app.settings?.appearance.versionPanorama ?? true);

export function phaseOf(s: ServerView): ServerPhase {
  if (s.running) {
    return s.stopping ? 'stopping' : 'running';
  }
  return app.jobFor('server.start', s.id) ? 'starting' : 'stopped';
}

export function phaseLabel(phase: ServerPhase): string {
  return phase === 'running' ? t('common.running') : phase === 'stopping' ? t('servers.stopping') : phase === 'starting' ? t('servers.starting') : t('common.stopped');
}

// Ohne akzeptierte EULA startet kein Server: dann direkt hier nachfragen statt auf eine Einstellung zu verweisen.
export async function startServer(s: ServerView): Promise<void> {
  if (!s.eulaAccepted && s.software !== 'velocity') {
    app.dialog = {
      kind: 'confirm',
      data: {
        title: t('localServers.eulaTitle'),
        text: t('localServers.eulaText'),
        confirm: t('localServers.eulaConfirm'),
        icon: 'shield',
        onconfirm: async () => {
          try {
            await call('localServers.crashAction', { id: s.id, action: 'acceptEula', file: null });
            await call('localServers.start', { id: s.id });
          } catch (e) {
            app.error(e);
          }
        }
      }
    };
    return;
  }
  try {
    await call('localServers.start', { id: s.id });
  } catch (e) {
    app.error(e);
  }
}

export async function stopServer(s: ServerView): Promise<void> {
  try {
    await call('localServers.stop', { id: s.id });
  } catch (e) {
    app.error(e);
  }
}

export async function toggleServer(s: ServerView): Promise<void> {
  const phase = phaseOf(s);
  if (phase === 'running') {
    await stopServer(s);
  } else if (phase === 'stopped') {
    await startServer(s);
  }
}

export const joinServer = (s: ServerView) => app.joinAddress(localAddress(s), s.name);

export function deleteServer(s: ServerView, ondeleted: () => void): void {
  app.dialog = {
    kind: 'confirm',
    data: {
      title: t('localServers.deleteTitle', { name: s.name }),
      text: s.host ? t('remote.deleteText', { name: s.host.name }) : t('localServers.deleteText'),
      confirm: t('common.delete'),
      danger: true,
      icon: 'trash',
      onconfirm: async () => {
        try {
          await call('localServers.delete', { id: s.id });
          // Klappt das nicht, lässt sich der Name später beim nächsten Server freigeben.
          call('serverNames.release', { id: s.id }).catch(() => {});
          ondeleted();
        } catch (e) {
          app.error(e);
        }
      }
    }
  };
}
