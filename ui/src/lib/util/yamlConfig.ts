import type { ConfigEntry, ConfigModel } from './modConfig';

// Liest YAML zeilenweise statt über einen vollständigen Parser: so bleiben Kommentare, Einrückung und Reihenfolge der Datei beim Speichern unberührt.
// Was sich nicht als einfacher Wert lesen lässt (mehrzeilige Texte, Listen aus Objekten, Anker), steht nur in der Textansicht zur Änderung.

type Comment = Pick<ConfigEntry, 'comment' | 'min' | 'max' | 'options' | 'defaultValue'>;
type Scalar = Pick<ConfigEntry, 'kind' | 'value' | 'integer' | 'quote' | 'editable' | 'options'>;

const numberPattern = /^[+-]?(0|[1-9]\d*)(\.\d+)?([eE][+-]?\d+)?$/;
const keyPattern = /^( *)("(?:[^"\\]|\\.)*"|'(?:[^']|'')*'|[^\s#"'\-[\]{}&*!|>%@,?][^#]*?|-[^\s][^#]*?)\s*:(?=\s|$)/;
const SWITCHES = [['yes', 'no'], ['on', 'off'], ['Yes', 'No'], ['On', 'Off']];

const indentOf = (line: string) => line.length - line.trimStart().length;
const isFiller = (line: string) => line.trim().length === 0 || line.trimStart().startsWith('#');
const isItem = (line: string) => /^ *-(\s|$)/.test(line);

// Ende eines Textes in Anführungszeichen ab "from", -1 wenn er in dieser Zeile nicht endet.
function quotedEnd(line: string, from: number): number {
  const quote = line[from];
  for (let i = from + 1; i < line.length; i++) {
    if (quote === '"' && line[i] === '\\') {
      i++;
    } else if (line[i] === quote) {
      if (quote === "'" && line[i + 1] === "'") {
        i++;
      } else {
        return i + 1;
      }
    }
  }
  return -1;
}

function flowEnd(line: string, from: number): number {
  let depth = 0;
  for (let i = from; i < line.length; i++) {
    const c = line[i]!;
    if ((c === '"' || c === "'") && /[[{,:\s]/.test(line[i - 1] ?? ' ')) {
      const end = quotedEnd(line, i);
      if (end < 0) {
        return -1;
      }
      i = end - 1;
    } else if (c === '[' || c === '{') {
      depth++;
    } else if ((c === ']' || c === '}') && --depth === 0) {
      return i + 1;
    }
  }
  return -1;
}

function plainEnd(line: string, from: number): number {
  const comment = line.slice(from).search(/\s#/);
  return from + line.slice(from, comment < 0 ? undefined : from + comment).trimEnd().length;
}

function unquote(token: string): string {
  if (token.startsWith("'")) {
    return token.slice(1, -1).replace(/''/g, "'");
  }
  try {
    return JSON.parse(token) as string;
  } catch {
    return token.slice(1, -1);
  }
}

function classify(token: string): Scalar {
  if (token.startsWith('"') || token.startsWith("'")) {
    return { kind: 'string', value: unquote(token), quote: token[0] as '"' | "'", editable: true };
  }
  if (/^(true|false)$/i.test(token)) {
    return { kind: 'bool', value: token.toLowerCase(), editable: true };
  }
  const pair = SWITCHES.find((s) => s.includes(token));
  if (pair) {
    return { kind: 'enum', value: token, options: pair, editable: true };
  }
  if (numberPattern.test(token)) {
    return { kind: 'number', value: token, integer: !/[.eE]/.test(token), editable: true };
  }
  if (token.startsWith('[')) {
    return { kind: 'list', value: token, editable: true };
  }
  if (/^[{&*!|>]/.test(token) || /^(null|~)$/i.test(token)) {
    return { kind: 'raw', value: token, editable: false };
  }
  return { kind: 'string', value: token, editable: true };
}

// Eine Liste aus einfachen Werten, jeder in einer eigenen Zeile, erscheint im Formular als ["a", "b"].
function readBlockList(lines: string[], first: number, last: number): { value: string; quote?: '"' | "'" } | null {
  const items: unknown[] = [];
  const quotes = new Set<'"' | "'" | undefined>();
  for (let i = first; i <= last; i++) {
    const match = /^ *-\s+(\S.*)$/.exec(lines[i]!);
    if (!match) {
      return null;
    }
    const body = match[1]!.trimEnd();
    const quoted = body[0] === '"' || body[0] === "'";
    const end = quoted ? quotedEnd(body, 0) : plainEnd(body, 0);
    if (end !== body.length || (!quoted && (/^(- |[[{&*!|>])/.test(body) || keyPattern.test(body)))) {
      return null;
    }
    const item = classify(body);
    if (!item.editable) {
      return null;
    }
    if (item.kind === 'string' || item.kind === 'enum') {
      quotes.add(item.quote);
    }
    items.push(item.kind === 'bool' ? item.value === 'true' : item.kind === 'number' ? Number(item.value) : item.value);
  }
  return { value: JSON.stringify(items).replace(/,(?=["\d\-tf])/g, ', '), quote: quotes.size === 1 ? [...quotes][0] : undefined };
}

export function parseYaml(text: string, readComment: (lines: string[]) => Comment): ConfigModel | null {
  const lines = text.split('\n').map((line) => (line.endsWith('\r') ? line.slice(0, -1) : line));
  const entries: ConfigEntry[] = [];
  const sections: string[] = [];
  const path: { indent: number; key: string }[] = [];
  let comments: string[] = [];

  const nextLine = (from: number) => {
    let i = from;
    while (i < lines.length && isFiller(lines[i]!)) {
      i++;
    }
    return i;
  };
  // Letzte Zeile, die noch zum Wert eines Schlüssels mit dieser Einrückung gehört.
  const blockEnd = (from: number, indent: number, list: boolean) => {
    let last = from;
    for (let i = from + 1; i < lines.length; i++) {
      if (lines[i]!.trim().length === 0) {
        continue;
      }
      const own = indentOf(lines[i]!);
      if (own > indent || (list && own === indent && isItem(lines[i]!))) {
        last = i;
      } else {
        break;
      }
    }
    return last;
  };

  for (let index = 0; index < lines.length; index++) {
    const line = lines[index]!;
    const trimmed = line.trim();
    if (trimmed.length === 0) {
      comments = [];
      continue;
    }
    if (trimmed.startsWith('#')) {
      comments.push(trimmed.replace(/^#+/, ''));
      continue;
    }
    if (/^\s*\t/.test(line)) {
      return null;
    }
    const match = keyPattern.exec(line);
    const meta = readComment(comments);
    comments = [];
    if (!match) {
      continue;
    }
    const indent = match[1]!.length;
    const rawKey = match[2]!;
    const key = /^["']/.test(rawKey) ? unquote(rawKey) : rawKey;
    while (path.length && path.at(-1)!.indent >= indent) {
      path.pop();
    }
    const section = path.map((p) => p.key).join('.');
    const after = match[0].length;
    const start = after + (line.slice(after).length - line.slice(after).trimStart().length);
    const base = { id: `${index}`, section, key, line: index, ...meta };
    const raw = (last: number) => {
      entries.push({ ...base, kind: 'raw', value: [line.slice(start), ...lines.slice(index + 1, last + 1)].join('\n').trim(), editable: false });
      index = last;
    };

    if (start >= line.length || line[start] === '#') {
      const next = nextLine(index + 1);
      const follows = next < lines.length ? lines[next]! : null;
      if (follows !== null && isItem(follows) && indentOf(follows) >= indent) {
        const last = blockEnd(next, indent, true);
        const list = readBlockList(lines, next, last);
        if (list) {
          entries.push({ ...base, kind: 'list', value: list.value, quote: list.quote, editable: true, block: { first: next, last, indent: indentOf(follows) } });
          index = last;
        } else {
          raw(last);
        }
      } else if (follows !== null && indentOf(follows) > indent) {
        path.push({ indent, key });
        const name = path.map((p) => p.key).join('.');
        if (!sections.includes(name)) {
          sections.push(name);
        }
      } else {
        entries.push({ ...base, kind: 'string', value: '', start: after, end: after, editable: true });
      }
      continue;
    }

    const first = line[start]!;
    const quoted = first === '"' || first === "'";
    const flow = first === '[' || first === '{';
    const end = quoted ? quotedEnd(line, start) : flow ? flowEnd(line, start) : plainEnd(line, start);
    const last = blockEnd(index, indent, false);
    const continues = nextLine(index + 1) <= last;
    if (end < 0 || continues || /^[|>]/.test(first)) {
      raw(last);
      continue;
    }
    const value = classify(line.slice(start, end));
    const entry: ConfigEntry = { ...base, start, end, ...value, options: value.options ?? meta.options };
    if (entry.kind === 'string' && entry.options?.length) {
      entry.kind = 'enum';
    }
    entries.push(entry);
  }
  return { format: 'yaml', entries, sections };
}

// Ohne Anführungszeichen nur, wenn YAML den Text sicher wieder als denselben Text liest.
function isSafePlain(value: string): boolean {
  return (
    /^[^\s\-?:,[\]{}#&*!|>'"%@`]/.test(value) &&
    !/\s$|:\s|:$|\s#|[\n\r\t]/.test(value) &&
    !/^(true|false|yes|no|on|off|y|n|null|~)$/i.test(value) &&
    !/^[+.\d][\d.,_:eExXa-fA-F+\-]*$/.test(value)
  );
}

function textToken(value: string, quote: '"' | "'" | undefined): string {
  if (quote === '"' || /[\n\r\t]/.test(value)) {
    return JSON.stringify(value);
  }
  return quote === "'" || !isSafePlain(value) ? `'${value.replace(/'/g, "''")}'` : value;
}

export function yamlToken(entry: ConfigEntry, value: string): string {
  if (entry.kind === 'bool' || entry.kind === 'number' || entry.kind === 'list') {
    return value.trim();
  }
  if (entry.kind === 'enum' && SWITCHES.some((s) => s.includes(value)) && !entry.quote) {
    return value;
  }
  return textToken(value, entry.quote);
}

export function yamlItems(entry: ConfigEntry, value: string): string[] {
  const indent = ' '.repeat(entry.block!.indent);
  return (JSON.parse(value) as unknown[]).map((item) => `${indent}- ${typeof item === 'string' ? textToken(item, entry.quote) : JSON.stringify(item)}`);
}
