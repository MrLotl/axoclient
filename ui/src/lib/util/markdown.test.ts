import { describe, expect, it } from 'vitest';
import { markdownToHtml, inline } from './markdown';

describe('markdownToHtml', () => {
  it('Überschriften, Absätze und Hervorhebungen', () => {
    expect(markdownToHtml('# Titel\n\nEin **fetter** und *kursiver* Text.')).toBe('<h1>Titel</h1>\n<p>Ein <strong>fetter</strong> und <em>kursiver</em> Text.</p>');
  });

  it('Listen, auch verschachtelt', () => {
    const html = markdownToHtml('- eins\n- zwei\n  - zwei a\n- drei');
    expect(html).toBe('<ul><li>eins</li><li>zwei<ul><li>zwei a</li></ul></li><li>drei</li></ul>');
    expect(markdownToHtml('1. a\n2. b')).toBe('<ol><li>a</li><li>b</li></ol>');
  });

  it('Badges: Bild im Link', () => {
    expect(inline('[![Discord](https://img.example/d.svg)](https://discord.gg/x)')).toBe(
      '<a href="https://discord.gg/x"><img src="https://img.example/d.svg" alt="Discord"></a>'
    );
  });

  it('Unterstriche in Adressen werden nicht kursiv', () => {
    expect(inline('siehe https://example.com/a_b_c und _das_')).toBe(
      'siehe <a href="https://example.com/a_b_c">https://example.com/a_b_c</a> und <em>das</em>'
    );
  });

  it('Code bleibt wörtlich', () => {
    expect(markdownToHtml('```\n<b>**x**</b>\n```')).toBe('<pre><code>&lt;b&gt;**x**&lt;/b&gt;</code></pre>');
    expect(inline('`a_b*c`')).toBe('<code>a_b*c</code>');
  });

  it('Tabellen', () => {
    expect(markdownToHtml('| A | B |\n|---|:-:|\n| 1 | 2 |')).toBe(
      '<table><thead><tr><th>A</th><th align="center">B</th></tr></thead><tbody><tr><td>1</td><td align="center">2</td></tr></tbody></table>'
    );
  });

  it('HTML-Blöcke bleiben, Markdown darin wird umgewandelt', () => {
    expect(markdownToHtml('<p align="center">\n![Logo](https://x.example/l.png)\n</p>')).toBe(
      '<p align="center">\n<img src="https://x.example/l.png" alt="Logo">\n</p>'
    );
  });

  it('Zitate', () => {
    expect(markdownToHtml('> Hinweis\n> zweite Zeile')).toBe('<blockquote><p>Hinweis\nzweite Zeile</p></blockquote>');
  });
});
