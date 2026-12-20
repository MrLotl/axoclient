import { describe, expect, it } from 'vitest';
import { serverNameProblem, suggestServerName } from './serverName';

describe('Servernamen', () => {
  it('nimmt nur, was der Dienst auch nimmt', () => {
    for (const name of ['abc', 'lukas-welt', '1a2', 'x'.repeat(24)]) {
      expect(serverNameProblem(name)).toBeNull();
    }
    for (const name of ['ab', 'x'.repeat(25)]) {
      expect(serverNameProblem(name)).toBe('serverNames.length');
    }
    for (const name of ['-abc', 'abc-', 'a--b', 'a.bc', 'größe']) {
      expect(serverNameProblem(name)).toBe('serverNames.characters');
    }
  });

  it('schlägt einen gültigen Namen vor', () => {
    expect(suggestServerName('Survival mit Freunden')).toBe('survival-mit-freunden');
    expect(suggestServerName('  Größe & Spaß!! ')).toBe('groesse-spass');
    expect(suggestServerName('Ein wirklich sehr langer Name')).toBe('ein-wirklich-sehr-langer');
    expect(suggestServerName('日本')).toBe('');
  });
});
