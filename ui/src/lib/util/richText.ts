// Fremdes HTML (Mod-Beschreibungen von Modrinth/CurseForge) sicher machen: Es wird in einem inerten Dokument
// geparst und Knoten für Knoten in ein neues übertragen. Nur erlaubte Tags und Attribute kommen mit, Skripte,
// Formulare, Styles und Event-Handler nie. Bilder nur über https, Links öffnet der Launcher im Browser.

import { markdownToHtml } from './markdown';

const ALLOWED_TAGS = new Set([
  'p', 'br', 'hr', 'h1', 'h2', 'h3', 'h4', 'h5', 'h6', 'strong', 'b', 'em', 'i', 'u', 's', 'del', 'strike', 'mark',
  'code', 'pre', 'kbd', 'samp', 'blockquote', 'ul', 'ol', 'li', 'dl', 'dt', 'dd', 'a', 'img', 'table', 'thead', 'tbody',
  'tfoot', 'tr', 'th', 'td', 'caption', 'div', 'span', 'section', 'article', 'figure', 'figcaption', 'details', 'summary',
  'sup', 'sub', 'small', 'abbr', 'center', 'font', 'picture'
]);

// Diese fallen samt Inhalt weg; alle anderen unbekannten Tags werden nur ausgepackt (Text bleibt)
const DROPPED_TAGS = new Set([
  'script', 'style', 'noscript', 'template', 'object', 'embed', 'applet', 'form', 'input', 'button', 'textarea',
  'select', 'option', 'svg', 'math', 'link', 'meta', 'base', 'title', 'head', 'frame', 'frameset', 'audio', 'video', 'source', 'track', 'canvas'
]);

const ALIGNS = new Set(['left', 'center', 'right', 'justify']);

/** Nur http(s); alles andere (javascript:, data: …) fällt weg. */
export function safeLink(url: string | null | undefined): string | null {
  if (!url) return null;
  try {
    const parsed = new URL(url.trim());
    return parsed.protocol === 'https:' || parsed.protocol === 'http:' ? parsed.href : null;
  } catch {
    return null;
  }
}

function safeImage(url: string | null | undefined): string | null {
  const link = safeLink(url);
  return link && link.startsWith('https:') ? link : null;
}

/** YouTube-Einbettung als Link mit Vorschaubild statt iframe. */
function videoLink(src: string | null, doc: Document): HTMLElement | null {
  const link = safeLink(src?.startsWith('//') ? 'https:' + src : src);
  if (!link) return null;
  const id = /(?:youtube(?:-nocookie)?\.com\/embed\/|youtu\.be\/)([\w-]{6,20})/.exec(link)?.[1];
  const a = doc.createElement('a');
  a.setAttribute('href', id ? `https://www.youtube.com/watch?v=${id}` : link);
  a.setAttribute('data-video', '');
  if (id) {
    const img = doc.createElement('img');
    img.setAttribute('src', `https://i.ytimg.com/vi/${id}/hqdefault.jpg`);
    img.setAttribute('alt', 'Video');
    img.setAttribute('loading', 'lazy');
    img.setAttribute('referrerpolicy', 'no-referrer');
    a.appendChild(img);
  } else {
    a.textContent = link;
  }
  return a;
}

function copyAttributes(from: Element, to: Element, tag: string) {
  const align = from.getAttribute('align')?.toLowerCase();
  if (align && ALIGNS.has(align)) to.setAttribute('data-align', align);
  if (tag === 'center') to.setAttribute('data-align', 'center');

  const title = from.getAttribute('title');
  if (title) to.setAttribute('title', title.slice(0, 200));

  if (tag === 'a') {
    const href = safeLink(from.getAttribute('href'));
    if (href) to.setAttribute('href', href);
    to.setAttribute('rel', 'noopener noreferrer');
  } else if (tag === 'img') {
    const src = safeImage(from.getAttribute('src') ?? from.getAttribute('data-src'));
    if (src) to.setAttribute('src', src);
    to.setAttribute('alt', (from.getAttribute('alt') ?? '').slice(0, 200));
    for (const size of ['width', 'height']) {
      const value = from.getAttribute(size);
      if (value && /^\d{1,4}%?$/.test(value.trim())) to.setAttribute(size, value.trim());
    }
    to.setAttribute('loading', 'lazy');
    to.setAttribute('decoding', 'async');
    to.setAttribute('referrerpolicy', 'no-referrer');
  } else if (tag === 'td' || tag === 'th') {
    for (const span of ['colspan', 'rowspan']) {
      const value = from.getAttribute(span);
      if (value && /^\d{1,2}$/.test(value)) to.setAttribute(span, value);
    }
  } else if (tag === 'ol') {
    const start = from.getAttribute('start');
    if (start && /^\d{1,6}$/.test(start)) to.setAttribute('start', start);
  } else if (tag === 'details' && from.hasAttribute('open')) {
    to.setAttribute('open', '');
  }
}

function copyChildren(from: Node, to: Node, doc: Document, depth: number) {
  if (depth > 40) return;
  for (const node of Array.from(from.childNodes)) {
    if (node.nodeType === Node.TEXT_NODE) {
      to.appendChild(doc.createTextNode(node.textContent ?? ''));
      continue;
    }
    if (node.nodeType !== Node.ELEMENT_NODE) continue;
    const element = node as Element;
    const tag = element.tagName.toLowerCase();
    if (tag === 'iframe') {
      const video = videoLink(element.getAttribute('src'), doc);
      if (video) to.appendChild(video);
      continue;
    }
    if (DROPPED_TAGS.has(tag)) continue;
    if (!ALLOWED_TAGS.has(tag)) {
      copyChildren(element, to, doc, depth + 1);
      continue;
    }
    // Bilder ohne sichere Quelle ganz weglassen
    if (tag === 'img' && !safeImage(element.getAttribute('src') ?? element.getAttribute('data-src'))) continue;
    const clean = doc.createElement(tag === 'center' || tag === 'font' ? (tag === 'center' ? 'div' : 'span') : tag);
    copyAttributes(element, clean, tag);
    copyChildren(element, clean, doc, depth + 1);
    to.appendChild(clean);
  }
}

export function sanitizeHtml(html: string): string {
  // DOMParser liefert ein inertes Dokument: nichts wird geladen oder ausgeführt
  const parsed = new DOMParser().parseFromString(`<!doctype html><body>${html}</body>`, 'text/html');
  const target = document.implementation.createHTMLDocument('');
  const root = target.createElement('div');
  copyChildren(parsed.body, root, target, 0);
  return root.innerHTML;
}

/** Beschreibung eines Projekts als sicheres HTML. */
export function projectBody(body: string, isHtml: boolean): string {
  return sanitizeHtml(isHtml ? body : markdownToHtml(body));
}
