// Kleiner Markdown-Umwandler für Mod-Beschreibungen (Modrinth). Deckt ab, was dort üblich ist:
// Überschriften, Absätze, Listen (auch verschachtelt), Zitate, Code, Tabellen, Trennlinien,
// Bilder, Links, fett/kursiv/durchgestrichen. Eingebettetes HTML bleibt stehen.
// Das Ergebnis ist NICHT sicher: vor der Anzeige immer durch sanitizeHtml (richText.ts).

const ITEM = /^(\s*)([-*+]|\d{1,9}[.)])\s+(.*)$/;
const TABLE_RULE = /^\s*\|?\s*:?-{1,}:?\s*(\|\s*:?-{1,}:?\s*)*\|?\s*$/;

export function escapeHtml(text: string): string {
  return text.replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;').replace(/"/g, '&quot;');
}

function indentOf(line: string): number {
  return /^\s*/.exec(line)![0].replace(/\t/g, '    ').length;
}

function isFence(line: string) {
  return /^\s*(```|~~~)/.test(line);
}

function isHeading(line: string) {
  return /^\s{0,3}#{1,6}\s/.test(line);
}

function isRule(line: string) {
  return /^\s{0,3}([-*_])(\s*\1){2,}\s*$/.test(line);
}

function isQuote(line: string) {
  return /^\s{0,3}>/.test(line);
}

function isHtmlBlock(line: string) {
  return /^\s{0,3}<\/?[a-zA-Z][\w-]*(\s[^>]*)?\/?>/.test(line);
}

function isTableStart(line: string, next: string | undefined) {
  return line.includes('|') && next !== undefined && TABLE_RULE.test(next) && next.includes('-');
}

/** Beginnt hier ein neuer Block (beendet einen Absatz)? */
function isBlockStart(line: string, next?: string) {
  return isFence(line) || isHeading(line) || isRule(line) || isQuote(line) || ITEM.test(line) || isHtmlBlock(line) || isTableStart(line, next);
}

export function markdownToHtml(source: string): string {
  const lines = source.replace(/\r\n?/g, '\n').split('\n');
  const out: string[] = [];
  let i = 0;
  while (i < lines.length) {
    const line = lines[i]!;

    if (isFence(line)) {
      const marker = line.trim().slice(0, 3);
      const code: string[] = [];
      i++;
      while (i < lines.length && !lines[i]!.trim().startsWith(marker)) {
        code.push(lines[i]!);
        i++;
      }
      i++;
      out.push(`<pre><code>${escapeHtml(code.join('\n'))}</code></pre>`);
      continue;
    }

    if (!line.trim()) {
      i++;
      continue;
    }

    const heading = /^\s{0,3}(#{1,6})\s+(.*?)\s*#*\s*$/.exec(line);
    if (heading) {
      const level = heading[1]!.length;
      out.push(`<h${level}>${inline(heading[2]!)}</h${level}>`);
      i++;
      continue;
    }

    if (isRule(line)) {
      out.push('<hr>');
      i++;
      continue;
    }

    if (isQuote(line)) {
      const quoted: string[] = [];
      while (i < lines.length && lines[i]!.trim() && (isQuote(lines[i]!) || !isBlockStart(lines[i]!))) {
        quoted.push(lines[i]!.replace(/^\s{0,3}>\s?/, ''));
        i++;
      }
      out.push(`<blockquote>${markdownToHtml(quoted.join('\n'))}</blockquote>`);
      continue;
    }

    if (isTableStart(line, lines[i + 1])) {
      const cells = (row: string) =>
        row
          .trim()
          .replace(/^\|/, '')
          .replace(/\|$/, '')
          .split('|')
          .map((cell) => cell.trim());
      const aligns = cells(lines[i + 1]!).map((cell) => (cell.startsWith(':') && cell.endsWith(':') ? 'center' : cell.endsWith(':') ? 'right' : ''));
      const cell = (tag: string, text: string, column: number) =>
        `<${tag}${aligns[column] ? ` align="${aligns[column]}"` : ''}>${inline(text)}</${tag}>`;
      const head = cells(line).map((text, column) => cell('th', text, column)).join('');
      i += 2;
      const rows: string[] = [];
      while (i < lines.length && lines[i]!.trim() && lines[i]!.includes('|')) {
        rows.push(`<tr>${cells(lines[i]!).map((text, column) => cell('td', text, column)).join('')}</tr>`);
        i++;
      }
      out.push(`<table><thead><tr>${head}</tr></thead><tbody>${rows.join('')}</tbody></table>`);
      continue;
    }

    if (ITEM.test(line)) {
      const [html, next] = list(lines, i);
      out.push(html);
      i = next;
      continue;
    }

    if (isHtmlBlock(line)) {
      // HTML-Block bis zur Leerzeile; Markdown darin (z. B. Bilder in <p align="center">) wird mit umgewandelt
      const block: string[] = [];
      while (i < lines.length && lines[i]!.trim()) {
        block.push(lines[i]!);
        i++;
      }
      out.push(inline(block.join('\n')));
      continue;
    }

    const paragraph: string[] = [];
    while (i < lines.length && lines[i]!.trim() && (paragraph.length === 0 || !isBlockStart(lines[i]!, lines[i + 1]))) {
      paragraph.push(lines[i]!);
      i++;
    }
    out.push(`<p>${inline(paragraph.join('\n'))}</p>`);
  }
  return out.join('\n');
}

/** Liste ab Zeile start; gibt HTML und die erste Zeile danach zurück. */
function list(lines: string[], start: number): [string, number] {
  const first = ITEM.exec(lines[start]!)!;
  const base = indentOf(lines[start]!);
  const ordered = /\d/.test(first[2]!);
  const startNumber = ordered ? parseInt(first[2]!, 10) : 1;
  const items: string[][] = [];
  let i = start;
  while (i < lines.length) {
    const line = lines[i]!;
    const item = ITEM.exec(line);
    const indent = indentOf(line);
    if (item && indent === base) {
      items.push([item[3]!]);
      i++;
      continue;
    }
    if (!line.trim()) {
      const next = lines[i + 1];
      if (next !== undefined && next.trim() && (indentOf(next) > base || (ITEM.test(next) && indentOf(next) === base))) {
        items[items.length - 1]!.push('');
        i++;
        continue;
      }
      break;
    }
    if (indent > base) {
      // Fortsetzung oder verschachtelte Liste: um die Einrückung des Eintrags kürzen
      items[items.length - 1]!.push(line.replace(/\t/g, '    ').slice(Math.min(indent, base + 2)));
      i++;
      continue;
    }
    if (!isBlockStart(line, lines[i + 1])) {
      items[items.length - 1]!.push(line.trim());
      i++;
      continue;
    }
    break;
  }
  const tag = ordered ? 'ol' : 'ul';
  const body = items
    .map((itemLines) => {
      const text = itemLines.join('\n');
      const simple = itemLines.length === 1 || !itemLines.slice(1).some((part) => !part.trim() || ITEM.test(part) || isBlockStart(part));
      if (simple) return `<li>${inline(text)}</li>`;
      // Erste Zeile ohne Absatz-Rahmen, der Rest (z. B. Unterliste) als Blöcke
      const [head, ...rest] = itemLines;
      return `<li>${inline(head!)}${markdownToHtml(rest.join('\n'))}</li>`;
    })
    .join('');
  return [`<${tag}${ordered && startNumber !== 1 ? ` start="${startNumber}"` : ''}>${body}</${tag}>`, i];
}

/** Inline-Markdown: Code, Bilder, Links, Hervorhebungen. HTML-Tags im Text bleiben unberührt. */
export function inline(text: string): string {
  const kept: string[] = [];
  const keep = (html: string) => `\u0000${kept.push(html) - 1}\u0000`;

  let result = text
    // Code zuerst, darin gilt nichts anderes
    .replace(/(`+)([\s\S]*?[^`])\1(?!`)/g, (_, _ticks, code: string) => keep(`<code>${escapeHtml(code.trim())}</code>`))
    // Escapes wie \* oder \_
    .replace(/\\([\\`*_{}[\]()#+\-.!|~<>])/g, (_, character: string) => keep(escapeHtml(character)));

  // Bilder vor Links (Badges sind oft [![Bild](…)](Link))
  result = result.replace(/!\[([^\]]*)\]\(\s*<?([^)\s>]+)>?(?:\s+["']([^"']*)["'])?\s*\)/g, (_, alt: string, url: string, title?: string) =>
    keep(`<img src="${escapeHtml(url)}" alt="${escapeHtml(alt)}"${title ? ` title="${escapeHtml(title)}"` : ''}>`)
  );
  result = result.replace(/\[([^\]]+)\]\(\s*<?([^)\s>]+)>?(?:\s+["'][^"']*["'])?\s*\)/g, (_, label: string, url: string) =>
    keep(`<a href="${escapeHtml(url)}">`) + label + keep('</a>')
  );
  // <https://…> als Link
  result = result.replace(/<(https?:\/\/[^\s>]+)>/g, (_, url: string) => keep(`<a href="${escapeHtml(url)}">${escapeHtml(url)}</a>`));
  // Vorhandene HTML-Tags schützen, damit Unterstriche in Adressen nicht kursiv werden
  result = result.replace(/<\/?[a-zA-Z][^>]*>/g, (tag) => keep(tag));
  // Nackte Adressen
  result = result.replace(/(^|[\s(])(https?:\/\/[^\s<)\u0000]+[^\s<).,;:!?\u0000])/g, (_, before: string, url: string) =>
    before + keep(`<a href="${escapeHtml(url)}">${escapeHtml(url)}</a>`)
  );

  result = result
    .replace(/\*\*(?=\S)([\s\S]*?\S)\*\*/g, '<strong>$1</strong>')
    .replace(/(^|[^\w])__(?=\S)([\s\S]*?\S)__(?!\w)/g, '$1<strong>$2</strong>')
    .replace(/(^|[^*\w])\*(?=[^\s*])([^*]*?[^\s*])\*(?!\*)/g, '$1<em>$2</em>')
    .replace(/(^|[^\w])_(?=[^\s_])([^_]*?[^\s_])_(?!\w)/g, '$1<em>$2</em>')
    .replace(/~~(?=\S)([\s\S]*?\S)~~/g, '<del>$1</del>')
    // Harter Umbruch: zwei Leerzeichen oder Backslash am Zeilenende
    .replace(/( {2,}|\\)\n/g, '<br>\n');

  // Gemerktes kann selbst Gemerktes enthalten (z. B. Code im Alt-Text): bis nichts mehr übrig ist
  for (let round = 0; round < 4 && result.includes('\u0000'); round++) {
    result = result.replace(/\u0000(\d+)\u0000/g, (_, index: string) => kept[Number(index)] ?? '');
  }
  return result;
}
