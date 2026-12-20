import { describe, expect, it } from 'vitest';
import { parseConfig, updateConfig, validateValue, type ConfigEntry } from './modConfig';

const file = `# Kopfzeile

# Wie viele Homes ein Spieler haben darf
homes: 3
prefix: '&7[Server]'
motd: "Hallo \\"Welt\\""
welcome: Willkommen auf dem Server   # freundlich
debug: false
update-check: yes
empty:
nothing: null

settings:
    # Sekunden
    delay: 2.5
    worlds:
    - world
    - 'world_nether'
    deep:
        "minecraft:stone": 5
        time: 12:30
    flow: [a, b]   # kurz
block: |
  Zeile: 1
  Zeile: 2
long: ein Text
  über zwei Zeilen
groups:
  - name: admin
    rank: 1
  - name: gast
last: 1
`;

const model = (text = file) => parseConfig('yaml', text)!;
const entry = (key: string, text = file): ConfigEntry => model(text).entries.find((e) => e.key === key)!;
const change = (key: string, value: string, text = file) => updateConfig('yaml', text, entry(key, text), value);
// Unterschiedliche Zeilen zweier gleich langer Texte.
const changed = (next: string, text = file) => next.split('\n').filter((line, i) => line !== text.split('\n')[i]);

describe('yaml lesen', () => {
  it('erkennt Werte, Abschnitte und Kommentare', () => {
    const found = model().entries.map((e) => [e.section, e.key, e.kind, e.value]);
    expect(found).toEqual([
      ['', 'homes', 'number', '3'],
      ['', 'prefix', 'string', '&7[Server]'],
      ['', 'motd', 'string', 'Hallo "Welt"'],
      ['', 'welcome', 'string', 'Willkommen auf dem Server'],
      ['', 'debug', 'bool', 'false'],
      ['', 'update-check', 'enum', 'yes'],
      ['', 'empty', 'string', ''],
      ['', 'nothing', 'raw', 'null'],
      ['settings', 'delay', 'number', '2.5'],
      ['settings', 'worlds', 'list', '["world", "world_nether"]'],
      ['settings.deep', 'minecraft:stone', 'number', '5'],
      ['settings.deep', 'time', 'string', '12:30'],
      ['settings', 'flow', 'list', '[a, b]'],
      ['', 'block', 'raw', '|\n  Zeile: 1\n  Zeile: 2'],
      ['', 'long', 'raw', 'ein Text\n  über zwei Zeilen'],
      ['', 'groups', 'raw', '- name: admin\n    rank: 1\n  - name: gast'],
      ['', 'last', 'number', '1']
    ]);
    expect(entry('homes').comment).toBe('Wie viele Homes ein Spieler haben darf');
    expect(entry('delay').comment).toBe('Sekunden');
    expect(model().sections).toEqual(['settings', 'settings.deep']);
  });

  it('überlässt Dateien mit Tabulatoren der Textansicht', () => {
    expect(parseConfig('yaml', 'a:\n\tb: 1\n')).toBeNull();
  });

  it('liest Schlüssel mit Doppelpunkt und Farbcodes', () => {
    expect(entry('minecraft:stone', 'minecraft:stone: 5\n').value).toBe('5');
    expect(entry('a', 'a: http://example.com/#x\n').value).toBe('http://example.com/#x');
  });
});

describe('yaml schreiben', () => {
  it('ändert nur die betroffene Zeile', () => {
    expect(changed(change('homes', '5'))).toEqual(['homes: 5']);
    expect(changed(change('welcome', 'Moin'))).toEqual(['welcome: Moin   # freundlich']);
    expect(changed(change('delay', '3'))).toEqual(['    delay: 3']);
    expect(changed(change('update-check', 'no'))).toEqual(['update-check: no']);
    expect(changed(change('flow', '[c]'))).toEqual(['    flow: [c]   # kurz']);
    expect(changed(change('empty', 'voll'))).toEqual(['empty: voll']);
  });

  it('behält Anführungszeichen und setzt sie, wo YAML sonst etwas anderes liest', () => {
    expect(changed(change('prefix', "it's"))).toEqual(["prefix: 'it''s'"]);
    expect(changed(change('motd', 'a "b"'))).toEqual(['motd: "a \\"b\\""']);
    for (const value of ['true', 'no', '12', '12:30', '&a', '- x', 'a: b', 'a #b', '', ' x', 'null', '*', '1.21.4', '0x1F']) {
      const next = change('welcome', value);
      expect(next).toContain(`welcome: '${value}'`);
      expect(entry('welcome', next)).toMatchObject({ kind: 'string', value });
    }
  });

  it('schreibt Listen mit einem Wert je Zeile', () => {
    const next = change('worlds', '["world", "true", 3]');
    expect(next).toContain("    worlds:\n    - world\n    - 'true'\n    - 3\n    deep:");
    expect(entry('worlds', next).value).toBe('["world", "true", 3]');
    expect(entry('last', next).value).toBe('1');
  });

  it('schreibt leere Listen als [] und behält Windows-Zeilenenden', () => {
    const text = 'a:\r\n  - x\r\n  - y\r\nb: 1\r\n';
    expect(change('a', '[]', text)).toBe('a: []\r\nb: 1\r\n');
    expect(change('a', '["z"]', text)).toBe('a:\r\n  - z\r\nb: 1\r\n');
  });

  it('verlangt bei Listen gültiges JSON', () => {
    expect(validateValue(entry('worlds'), '[world]')).toBe('list');
    expect(validateValue(entry('worlds'), '["world"]')).toBeNull();
  });
});
