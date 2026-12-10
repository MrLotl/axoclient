import { describe, expect, it } from 'vitest';
import { humanize, parseConfig, updateConfig, validateValue } from './modConfig';

const forge = [
  '#Client settings',
  '[client]',
  '\t#Show extra tooltips',
  '\tenableTooltips = true',
  '\t#How far particles render',
  '\t#Range: 0 ~ 64',
  '\tparticleDistance = 16 # inline',
  '\t#Allowed Values: FAST, FANCY',
  '\tquality = "FAST"',
  '\tnames = ["a", "b"]',
  '\tbig = [',
  '\t\t"x",',
  '\t\t"y"',
  '\t]',
  '',
  '[client.sound]',
  "\tlabel = 'hi'",
  '\tafter = 1.5'
].join('\r\n');

describe('toml', () => {
  const model = parseConfig('toml', forge)!;
  const byKey = (key: string) => model.entries.find((e) => e.key === key)!;

  it('reads sections, types and comments', () => {
    expect(model.sections).toEqual(['client', 'client.sound']);
    expect(byKey('enableTooltips')).toMatchObject({ kind: 'bool', value: 'true', comment: 'Show extra tooltips', section: 'client' });
    expect(byKey('particleDistance')).toMatchObject({ kind: 'number', value: '16', min: 0, max: 64, integer: true });
    expect(byKey('quality')).toMatchObject({ kind: 'enum', value: 'FAST', options: ['FAST', 'FANCY'] });
    expect(byKey('names')).toMatchObject({ kind: 'list', editable: true });
    expect(byKey('big')).toMatchObject({ kind: 'raw', editable: false });
    expect(byKey('label')).toMatchObject({ kind: 'string', value: 'hi', section: 'client.sound' });
    expect(byKey('after')).toMatchObject({ kind: 'number', integer: false });
  });

  it('changes only the value and keeps comments and line endings', () => {
    let text = updateConfig('toml', forge, byKey('particleDistance'), '32');
    text = updateConfig('toml', text, parseConfig('toml', text)!.entries.find((e) => e.key === 'quality')!, 'FANCY');
    text = updateConfig('toml', text, parseConfig('toml', text)!.entries.find((e) => e.key === 'label')!, 'it\'s');
    const lines = text.split('\r\n');
    expect(lines[6]).toBe('\tparticleDistance = 32 # inline');
    expect(lines[8]).toBe('\tquality = "FANCY"');
    expect(lines[16]).toBe('\tlabel = "it\'s"');
    expect(lines.length).toBe(forge.split('\r\n').length);
  });
});

describe('properties', () => {
  it('reads and writes values', () => {
    const text = '# Comment\nenabled=true\nradius: 5\nname = Steve\n';
    const model = parseConfig('properties', text)!;
    expect(model.entries.map((e) => [e.key, e.kind, e.value])).toEqual([
      ['enabled', 'bool', 'true'],
      ['radius', 'number', '5'],
      ['name', 'string', 'Steve']
    ]);
    expect(updateConfig('properties', text, model.entries[1]!, '7')).toBe('# Comment\nenabled=true\nradius: 7\nname = Steve\n');
  });

  it('keeps escaped separators in keys', () => {
    const text = 'alexsmobs\\:banana_slug_hurt=1\n';
    const entry = parseConfig('properties', text)!.entries[0]!;
    expect(entry).toMatchObject({ key: 'alexsmobs:banana_slug_hurt', kind: 'number', value: '1' });
    expect(updateConfig('properties', text, entry, '0.5')).toBe('alexsmobs\\:banana_slug_hurt=0.5\n');
  });
});

describe('json', () => {
  const text = '{\n    "quality": {\n        "weather": "FAST",\n        "clouds": true\n    },\n    "fps": 60,\n    "list": [1, 2]\n}\n';

  it('flattens nested objects', () => {
    const model = parseConfig('json', text)!;
    expect(model.sections).toEqual(['', 'quality']);
    expect(model.entries.map((e) => [e.section, e.key, e.kind, e.line])).toEqual([
      ['quality', 'weather', 'string', 2],
      ['quality', 'clouds', 'bool', 3],
      ['', 'fps', 'number', 5],
      ['', 'list', 'list', 6]
    ]);
  });

  it('keeps indentation when writing', () => {
    const model = parseConfig('json', text)!;
    const updated = updateConfig('json', text, model.entries[1]!, 'false');
    expect(updated).toBe(text.replace('"clouds": true', '"clouds": false').replace('[1, 2]', '[\n        1,\n        2\n    ]'));
  });

  it('gives up on comments', () => {
    expect(parseConfig('json', '{ // x\n "a": 1 }')).toBeNull();
  });
});

describe('validation', () => {
  it('checks numbers and ranges', () => {
    const entry = parseConfig('toml', '#Range: 0 ~ 10\na = 1')!.entries[0]!;
    expect(validateValue(entry, '5')).toBeNull();
    expect(validateValue(entry, '11')).toBe('range');
    expect(validateValue(entry, '1.5')).toBe('integer');
    expect(validateValue(entry, 'abc')).toBe('number');
  });
});

describe('humanize', () => {
  it('splits keys into words', () => {
    expect(humanize('enableTooltips')).toBe('Enable Tooltips');
    expect(humanize('particle_distance')).toBe('Particle distance');
  });
});
