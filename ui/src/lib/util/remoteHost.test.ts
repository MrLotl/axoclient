import { describe, expect, it } from 'vitest';
import { addressOf, formatPairingCode, remoteHostId } from './remoteHost';

describe('Entfernte Rechner', () => {
  it('bringt einen abgetippten Code in Form', () => {
    expect(formatPairingCode('6xjv z1pf')).toBe('6XJV-Z1PF');
    expect(formatPairingCode('6XJV-Z1PF-XP74-766H-zuviel')).toBe('6XJV-Z1PF-XP74-766H');
    expect(formatPairingCode('oil!')).toBe('011');
    expect(formatPairingCode('')).toBe('');
  });

  it('erkennt Server auf einem anderen Rechner', () => {
    expect(remoteHostId('h12ab.survival-5da9')).toBe('h12ab');
    expect(remoteHostId('survival-5da9')).toBeNull();
  });

  it('baut die Adresse zum Beitreten', () => {
    const host = (address: string | null) => ({ port: 25566, host: { id: 'h1', name: 'vps', address } });
    expect(addressOf({ port: 25565, host: null })).toBe('localhost:25565');
    expect(addressOf(host('203.0.113.5'))).toBe('203.0.113.5:25566');
    expect(addressOf(host('mc.example.org:30000'))).toBe('mc.example.org:30000');
    expect(addressOf(host('2001:db8::1'))).toBe('[2001:db8::1]:25566');
    expect(addressOf(host(null))).toBe('vps:25566');
  });
});
