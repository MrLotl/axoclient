import type { ServerView } from '../types';

// Die Zeichen eines Codes aus der Konsole. O, I und L gibt es nicht, sie werden als 0 und 1 gelesen.
export function formatPairingCode(input: string): string {
  const text = input
    .toUpperCase()
    .replace(/O/g, '0')
    .replace(/[IL]/g, '1')
    .replace(/[^0-9A-HJKMNP-TV-Z]/g, '')
    .slice(0, 16);
  return text.match(/.{1,4}/g)?.join('-') ?? '';
}

// Server auf einem anderen Rechner haben dessen Kennung vor einem Punkt in ihrer id.
export const remoteHostId = (serverId: string): string | null => (serverId.includes('.') ? serverId.slice(0, serverId.indexOf('.')) : null);

// Unter dieser Adresse tritt man dem Server bei. Eine selbst eingetragene darf schon einen Port haben.
export function addressOf(server: Pick<ServerView, 'port' | 'host'>): string {
  if (!server.host) {
    return `localhost:${server.port}`;
  }
  const address = server.host.address ?? server.host.name;
  if (/^[^:]+:\d+$/.test(address)) {
    return address;
  }
  return address.includes(':') && !address.startsWith('[') ? `[${address}]:${server.port}` : `${address}:${server.port}`;
}
