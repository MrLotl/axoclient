import { parseYaml, yamlItems, yamlToken } from './yamlConfig';

export type ConfigKind = 'bool' | 'number' | 'string' | 'enum' | 'list' | 'raw';

export interface ConfigEntry {
  id: string;
  section: string;
  key: string;
  kind: ConfigKind;
  value: string;
  line: number;
  comment: string;
  editable: boolean;
  integer?: boolean;
  min?: number;
  max?: number;
  options?: string[];
  defaultValue?: string;
  label?: string;
  optionLabels?: Record<string, string>;
  quote?: '"' | "'";
  start?: number;
  end?: number;
  jsonPath?: (string | number)[];
  // YAML-Liste mit einem Wert je Zeile.
  block?: { first: number; last: number; indent: number };
}

// Kategorie der Smart-Ansicht. Eine Auswahl ("shortcut") zeigt Einstellungen, die zusätzlich in ihrer eigentlichen Kategorie stehen.
export interface ConfigCategory {
  id: string;
  label: string;
  hint: string;
  icon: string;
  shortcut?: boolean;
  keys: string[];
}

export interface ConfigModel {
  format: 'toml' | 'properties' | 'json' | 'yaml';
  entries: ConfigEntry[];
  sections: string[];
  categories?: ConfigCategory[];
}

const numberPattern = /^[+-]?(\d[\d_]*)(\.\d[\d_]*)?([eE][+-]?\d+)?$/;

interface Line {
  text: string;
  cr: boolean;
}

function splitLines(text: string): Line[] {
  return text.split('\n').map((l) => (l.endsWith('\r') ? { text: l.slice(0, -1), cr: true } : { text: l, cr: false }));
}

function joinLines(lines: Line[]): string {
  return lines.map((l) => l.text + (l.cr ? '\r' : '')).join('\n');
}

function readComment(lines: string[]): Pick<ConfigEntry, 'comment' | 'min' | 'max' | 'options' | 'defaultValue'> {
  const text: string[] = [];
  const result: Pick<ConfigEntry, 'comment' | 'min' | 'max' | 'options' | 'defaultValue'> = { comment: '' };
  for (const raw of lines) {
    const line = raw.trim();
    const range = /^Range:\s*(.+)$/i.exec(line);
    const allowed = /^Allowed Values:\s*(.+)$/i.exec(line);
    const fallback = /^Default:\s*(.+)$/i.exec(line);
    if (range) {
      const between = /^(-?[\d.eE+]+)\s*~\s*(-?[\d.eE+]+)$/.exec(range[1]!.trim());
      const above = /^>\s*(-?[\d.eE+]+)$/.exec(range[1]!.trim());
      const below = /^<\s*(-?[\d.eE+]+)$/.exec(range[1]!.trim());
      if (between) {
        result.min = Number(between[1]);
        result.max = Number(between[2]);
      } else if (above) {
        result.min = Number(above[1]);
      } else if (below) {
        result.max = Number(below[1]);
      }
    } else if (allowed) {
      result.options = allowed[1]!.split(',').map((o) => o.trim()).filter((o) => o.length > 0);
    } else if (fallback) {
      result.defaultValue = fallback[1]!.trim().replace(/^"(.*)"$/, '$1');
    } else if (line.length > 0) {
      text.push(line);
    }
  }
  result.comment = text.join(' ');
  for (const key of ['min', 'max'] as const) {
    if (result[key] !== undefined && !Number.isFinite(result[key])) {
      delete result[key];
    }
  }
  return result;
}

function scanToken(line: string, from: number): { end: number; closed: boolean } {
  const first = line[from];
  if (first === '"' || first === "'") {
    for (let i = from + 1; i < line.length; i++) {
      if (first === '"' && line[i] === '\\') {
        i++;
        continue;
      }
      if (line[i] === first) {
        return { end: i + 1, closed: true };
      }
    }
    return { end: line.length, closed: false };
  }
  if (first === '[' || first === '{') {
    let depth = 0;
    let quote: string | null = null;
    for (let i = from; i < line.length; i++) {
      const c = line[i];
      if (quote) {
        if (c === '\\' && quote === '"') {
          i++;
        } else if (c === quote) {
          quote = null;
        }
        continue;
      }
      if (c === '"' || c === "'") {
        quote = c;
      } else if (c === '#') {
        break;
      } else if (c === '[' || c === '{') {
        depth++;
      } else if (c === ']' || c === '}') {
        depth--;
        if (depth === 0) {
          return { end: i + 1, closed: true };
        }
      }
    }
    return { end: line.length, closed: false };
  }
  const hash = line.indexOf('#', from);
  const end = hash < 0 ? line.length : hash;
  return { end: from + line.slice(from, end).trimEnd().length, closed: true };
}

function unquote(token: string): string {
  if (token.startsWith("'")) {
    return token.slice(1, -1);
  }
  try {
    return JSON.parse(token) as string;
  } catch {
    return token.slice(1, -1);
  }
}

function classify(token: string): Pick<ConfigEntry, 'kind' | 'value' | 'integer' | 'quote' | 'editable'> {
  if (token === 'true' || token === 'false') {
    return { kind: 'bool', value: token, editable: true };
  }
  if (numberPattern.test(token)) {
    return { kind: 'number', value: token.replace(/_/g, ''), integer: !/[.eE]/.test(token), editable: true };
  }
  if (token.startsWith('"') || token.startsWith("'")) {
    return { kind: 'string', value: unquote(token), quote: token[0] as '"' | "'", editable: true };
  }
  if (token.startsWith('[')) {
    return { kind: 'list', value: token, editable: true };
  }
  return { kind: 'raw', value: token, editable: false };
}

function sectionName(header: string): string {
  return header
    .replace(/^\[+|\]+$/g, '')
    .split('.')
    .map((p) => p.trim().replace(/^["'](.*)["']$/, '$1'))
    .join('.');
}

function parseToml(text: string): ConfigModel {
  const lines = splitLines(text);
  const entries: ConfigEntry[] = [];
  const sections: string[] = [];
  let section = '';
  let comments: string[] = [];
  for (let index = 0; index < lines.length; index++) {
    const line = lines[index]!.text;
    const trimmed = line.trim();
    if (trimmed.length === 0) {
      comments = [];
      continue;
    }
    if (trimmed.startsWith('#')) {
      comments.push(trimmed.replace(/^#+/, ''));
      continue;
    }
    if (trimmed.startsWith('[')) {
      section = sectionName(trimmed.replace(/#.*$/, '').trim());
      if (!sections.includes(section)) {
        sections.push(section);
      }
      comments = [];
      continue;
    }
    const match = /^(\s*)("(?:[^"\\]|\\.)*"|'[^']*'|[A-Za-z0-9_\-.]+)(\s*=\s*)/.exec(line);
    if (!match) {
      comments = [];
      continue;
    }
    const key = match[2]!.replace(/^["'](.*)["']$/, '$1');
    const start = match[0].length;
    const meta = readComment(comments);
    comments = [];
    if (line.startsWith('"""', start) || line.startsWith("'''", start)) {
      const fence = line.slice(start, start + 3);
      let last = index;
      if (line.indexOf(fence, start + 3) < 0) {
        while (last + 1 < lines.length && !lines[last + 1]!.text.includes(fence)) {
          last++;
        }
        last++;
      }
      entries.push({ id: `${index}`, section, key, kind: 'raw', value: line.slice(start), line: index, editable: false, ...meta });
      index = last;
      continue;
    }
    const token = scanToken(line, start);
    if (!token.closed) {
      let depth = 0;
      let last = index;
      for (let i = index; i < lines.length; i++) {
        const segment = i === index ? lines[i]!.text.slice(start) : lines[i]!.text;
        depth += (segment.replace(/"(?:[^"\\]|\\.)*"|'[^']*'|#.*$/g, '').match(/[[{]/g) ?? []).length;
        depth -= (segment.replace(/"(?:[^"\\]|\\.)*"|'[^']*'|#.*$/g, '').match(/[\]}]/g) ?? []).length;
        last = i;
        if (depth <= 0) {
          break;
        }
      }
      const value = lines.slice(index, last + 1).map((l, i) => (i === 0 ? l.text.slice(start) : l.text)).join('\n');
      entries.push({ id: `${index}`, section, key, kind: 'raw', value, line: index, editable: false, ...meta });
      index = last;
      continue;
    }
    const raw = line.slice(start, token.end);
    const typed = classify(raw);
    const entry: ConfigEntry = { id: `${index}`, section, key, line: index, start, end: token.end, ...typed, ...meta };
    if (entry.kind === 'string' && entry.options?.length) {
      entry.kind = 'enum';
    }
    entries.push(entry);
  }
  return { format: 'toml', entries, sections };
}

function parseProperties(text: string): ConfigModel {
  const lines = splitLines(text);
  const entries: ConfigEntry[] = [];
  let comments: string[] = [];
  lines.forEach((l, index) => {
    const trimmed = l.text.trim();
    if (trimmed.length === 0) {
      comments = [];
      return;
    }
    if (trimmed.startsWith('#') || trimmed.startsWith('!')) {
      comments.push(trimmed.replace(/^[#!]+/, ''));
      return;
    }
    const match = /^(\s*)((?:\\.|[^=:\s\\])+)(\s*[=:]\s*|\s+)/.exec(l.text);
    const meta = readComment(comments);
    comments = [];
    if (!match) {
      return;
    }
    const start = match[0].length;
    const value = l.text.slice(start);
    const kind: ConfigKind = value === 'true' || value === 'false' ? 'bool' : numberPattern.test(value) ? 'number' : 'string';
    entries.push({
      id: `${index}`,
      section: '',
      key: match[2]!.replace(/\\(.)/g, '$1'),
      kind,
      value,
      integer: kind === 'number' ? !/[.eE]/.test(value) : undefined,
      line: index,
      start,
      end: l.text.length,
      editable: true,
      ...meta
    });
  });
  return { format: 'properties', entries, sections: [] };
}

function parseJson(text: string): ConfigModel | null {
  let root: unknown;
  try {
    root = JSON.parse(text);
  } catch {
    return null;
  }
  if (typeof root !== 'object' || root === null || Array.isArray(root)) {
    return null;
  }
  const entries: ConfigEntry[] = [];
  const sections: string[] = [];
  let cursor = 0;
  const lineOf = (key: string) => {
    const found = text.indexOf(JSON.stringify(key), cursor);
    if (found < 0) {
      return 0;
    }
    cursor = found + 1;
    return text.slice(0, found).split('\n').length - 1;
  };
  const walk = (node: Record<string, unknown>, path: (string | number)[]) => {
    const section = path.join('.');
    for (const [key, value] of Object.entries(node)) {
      const line = lineOf(key);
      const at = [...path, key];
      const base = { id: at.join('\u0000'), section, key, line, comment: '', jsonPath: at };
      if (value !== null && typeof value === 'object' && !Array.isArray(value)) {
        const name = at.join('.');
        if (!sections.includes(name)) {
          sections.push(name);
        }
        walk(value as Record<string, unknown>, at);
      } else if (typeof value === 'boolean') {
        entries.push({ ...base, kind: 'bool', value: String(value), editable: true });
      } else if (typeof value === 'number') {
        entries.push({ ...base, kind: 'number', value: String(value), integer: Number.isInteger(value), editable: true });
      } else if (typeof value === 'string') {
        entries.push({ ...base, kind: 'string', value, editable: true });
      } else if (Array.isArray(value) && value.every((v) => v === null || typeof v !== 'object')) {
        entries.push({ ...base, kind: 'list', value: JSON.stringify(value), editable: true });
      } else {
        entries.push({ ...base, kind: 'raw', value: JSON.stringify(value), editable: false });
      }
    }
  };
  walk(root as Record<string, unknown>, []);
  if (!sections.includes('') && entries.some((e) => e.section === '')) {
    sections.unshift('');
  }
  return { format: 'json', entries, sections };
}

export function parseConfig(format: string, text: string): ConfigModel | null {
  if (format === 'toml') {
    return parseToml(text);
  }
  if (format === 'properties') {
    return parseProperties(text);
  }
  if (format === 'json') {
    return parseJson(text);
  }
  if (format === 'yaml') {
    return parseYaml(text, readComment);
  }
  return null;
}

export function validateValue(entry: ConfigEntry, value: string): string | null {
  if (entry.kind === 'number') {
    const trimmed = value.trim();
    if (!numberPattern.test(trimmed)) {
      return 'number';
    }
    const n = Number(trimmed.replace(/_/g, ''));
    if (entry.integer && !Number.isInteger(n)) {
      return 'integer';
    }
    if ((entry.min !== undefined && n < entry.min) || (entry.max !== undefined && n > entry.max)) {
      return 'range';
    }
  }
  if (entry.kind === 'list') {
    if (!value.trim().startsWith('[') || !value.trim().endsWith(']')) {
      return 'list';
    }
    if (entry.jsonPath || entry.block) {
      try {
        if (!Array.isArray(JSON.parse(value))) {
          return 'list';
        }
      } catch {
        return 'list';
      }
    }
  }
  return null;
}

function tomlToken(entry: ConfigEntry, value: string): string {
  if (entry.kind === 'bool' || entry.kind === 'number' || entry.kind === 'list') {
    return value.trim();
  }
  if (entry.quote === "'" && !value.includes("'") && !value.includes('\n')) {
    return `'${value}'`;
  }
  return JSON.stringify(value);
}

function jsonIndent(text: string): string | number {
  const match = /\n([ \t]+)"/.exec(text);
  if (!match) {
    return 2;
  }
  return match[1]!.startsWith('\t') ? '\t' : match[1]!.length;
}

function jsonValue(entry: ConfigEntry, value: string): unknown {
  if (entry.kind === 'bool') {
    return value === 'true';
  }
  if (entry.kind === 'number') {
    return Number(value.trim());
  }
  if (entry.kind === 'list') {
    return JSON.parse(value);
  }
  return value;
}

export function updateConfig(format: string, text: string, entry: ConfigEntry, value: string): string {
  if (!entry.editable) {
    return text;
  }
  if (format === 'json' && entry.jsonPath) {
    const root = JSON.parse(text) as Record<string, unknown>;
    let node: Record<string | number, unknown> = root;
    for (const part of entry.jsonPath.slice(0, -1)) {
      node = node[part] as Record<string | number, unknown>;
    }
    node[entry.jsonPath[entry.jsonPath.length - 1]!] = jsonValue(entry, value);
    const eol = text.includes('\r\n') ? '\r\n' : '\n';
    const trailing = /\r?\n$/.test(text) ? eol : '';
    return JSON.stringify(root, null, jsonIndent(text)).replace(/\n/g, eol) + trailing;
  }
  if (entry.block) {
    const lines = splitLines(text);
    const { first, last } = entry.block;
    const cr = lines[entry.line]?.cr ?? false;
    const items = yamlItems(entry, value);
    if (items.length === 0) {
      // Eine leere Liste braucht die Kurzform, sonst läse der Server "kein Wert".
      const head = lines[entry.line]!;
      head.text = head.text.replace(/:\s*(#.*)?$/, (_, comment?: string) => `: []${comment ? ` ${comment}` : ''}`);
    }
    lines.splice(first, last - first + 1, ...items.map((item) => ({ text: item, cr })));
    return joinLines(lines);
  }
  if (entry.start === undefined || entry.end === undefined) {
    return text;
  }
  const lines = splitLines(text);
  const line = lines[entry.line];
  if (!line) {
    return text;
  }
  const token = format === 'toml' ? tomlToken(entry, value) : format === 'yaml' ? (entry.start === entry.end ? ' ' : '') + yamlToken(entry, value) : value;
  line.text = line.text.slice(0, entry.start) + token + line.text.slice(entry.end);
  return joinLines(lines);
}

export function humanize(key: string): string {
  const spaced = key
    .replace(/[_\-.]+/g, ' ')
    .replace(/([a-z0-9])([A-Z])/g, '$1 $2')
    .replace(/\s+/g, ' ')
    .trim();
  return spaced.charAt(0).toUpperCase() + spaced.slice(1);
}
