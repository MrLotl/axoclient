import { describe, expect, it } from 'vitest';
import { parseConfig, updateConfig, validateValue } from './modConfig';
import { adaptProperties, decodeProperty, encodeProperty } from './serverProperties';

const text = '#Minecraft server properties\nmotd=Gr\\u00fc\\u00dfe\ngamemode=survival\nserver-port=25565\nlevel-seed=123\nmein-plugin-wert=5\n';
const model = adaptProperties(parseConfig('properties', text)!);
const entry = (key: string) => model.entries.find((e) => e.key === key)!;

describe('server.properties', () => {
  it('zeigt lesbare Namen, Auswahl und Text statt Rohwerten', () => {
    expect(entry('motd').value).toBe('Grüße');
    expect(entry('motd').label).toBe('Beschreibung (MOTD)');
    expect(entry('gamemode').kind).toBe('enum');
    expect(entry('level-seed').kind).toBe('string');
  });

  it('ordnet jede Einstellung genau einer Kategorie zu', () => {
    const real = model.categories!.filter((c) => !c.shortcut);
    for (const e of model.entries) {
      expect(real.filter((c) => c.keys.includes(e.key))).toHaveLength(1);
    }
    expect(real.find((c) => c.id === 'other')!.keys).toEqual(['mein-plugin-wert']);
    expect(real.some((c) => c.id === 'remote')).toBe(false);
  });

  it('stellt die wichtigsten Einstellungen nach vorn', () => {
    expect(model.categories![0].keys).toEqual(['motd', 'gamemode']);
  });

  it('prüft den Port', () => {
    expect(validateValue(entry('server-port'), '80')).toBe('range');
    expect(validateValue(entry('server-port'), 'x')).toBe('number');
    expect(validateValue(entry('server-port'), '25570')).toBeNull();
  });

  it('ändert nur die eine Zeile', () => {
    const next = updateConfig('properties', text, entry('gamemode'), encodeProperty(entry('gamemode'), 'creative'));
    expect(next).toBe(text.replace('survival', 'creative'));
  });

  it('übersteht Sonderzeichen hin und zurück', () => {
    for (const value of [' Hallo', 'a\\b', '§aGrün', 'x=y:z', '']) {
      expect(decodeProperty(encodeProperty(entry('motd'), value))).toBe(value);
    }
  });
});
