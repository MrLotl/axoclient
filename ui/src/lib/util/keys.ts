// Tastennamen, wie Minecraft sie in options.txt schreibt, und ihre Anzeige

const special: Record<string, string> = {
  space: 'Leertaste',
  'left.shift': 'Umschalt links',
  'right.shift': 'Umschalt rechts',
  'left.control': 'Strg links',
  'right.control': 'Strg rechts',
  'left.alt': 'Alt links',
  'right.alt': 'Alt Gr',
  'left.win': 'Windows links',
  'right.win': 'Windows rechts',
  tab: 'Tab',
  enter: 'Enter',
  backspace: 'Rücktaste',
  escape: 'Esc',
  'caps.lock': 'Feststelltaste',
  up: '↑',
  down: '↓',
  left: '←',
  right: '→',
  insert: 'Einfg',
  delete: 'Entf',
  home: 'Pos1',
  end: 'Ende',
  'page.up': 'Bild ↑',
  'page.down': 'Bild ↓',
  'grave.accent': '^',
  minus: 'ß',
  equal: '´',
  'left.bracket': 'Ü',
  'right.bracket': '+',
  semicolon: 'Ö',
  apostrophe: 'Ä',
  backslash: '#',
  comma: ',',
  period: '.',
  slash: '-',
  'world.1': '<'
};

const modifiers: Record<string, string> = { CONTROL: 'Strg', SHIFT: 'Umschalt', ALT: 'Alt' };

/** "key.keyboard.r" → "R", "key.mouse.left" → "Linke Maustaste", "key.keyboard.r:CONTROL" → "Strg + R" */
export function keyLabel(key: string): string {
  const [name, modifier] = key.split(':');
  let label: string;
  if (name === 'key.keyboard.unknown') label = 'keine';
  else if (name.startsWith('key.mouse.')) {
    const button = name.slice(10);
    label = button === 'left' ? 'Linke Maustaste' : button === 'right' ? 'Rechte Maustaste' : button === 'middle' ? 'Mittlere Maustaste' : `Maustaste ${button}`;
  } else {
    const rest = name.replace('key.keyboard.', '');
    if (rest.startsWith('keypad.')) label = 'Num ' + (special[rest.slice(7)] ?? rest.slice(7));
    else label = special[rest] ?? rest.toUpperCase();
  }
  return modifier && modifiers[modifier] ? `${modifiers[modifier]} + ${label}` : label;
}

const fromCode: Record<string, string> = {
  Space: 'space', ShiftLeft: 'left.shift', ShiftRight: 'right.shift', ControlLeft: 'left.control', ControlRight: 'right.control',
  AltLeft: 'left.alt', AltRight: 'right.alt', MetaLeft: 'left.win', MetaRight: 'right.win', Tab: 'tab', Enter: 'enter',
  Backspace: 'backspace', CapsLock: 'caps.lock', ArrowUp: 'up', ArrowDown: 'down', ArrowLeft: 'left', ArrowRight: 'right',
  Insert: 'insert', Delete: 'delete', Home: 'home', End: 'end', PageUp: 'page.up', PageDown: 'page.down', Backquote: 'grave.accent',
  Minus: 'minus', Equal: 'equal', BracketLeft: 'left.bracket', BracketRight: 'right.bracket', Semicolon: 'semicolon',
  Quote: 'apostrophe', Backslash: 'backslash', Comma: 'comma', Period: 'period', Slash: 'slash', IntlBackslash: 'world.1',
  NumpadAdd: 'keypad.add', NumpadSubtract: 'keypad.subtract', NumpadMultiply: 'keypad.multiply', NumpadDivide: 'keypad.divide',
  NumpadDecimal: 'keypad.decimal', NumpadEnter: 'keypad.enter'
};

/** Taste aus einem Tastendruck (KeyboardEvent.code, unabhängig vom Layout) wie Minecraft sie schreibt, oder null. */
export function keyFromEvent(event: KeyboardEvent): string | null {
  const code = event.code;
  if (/^Key[A-Z]$/.test(code)) return 'key.keyboard.' + code.slice(3).toLowerCase();
  if (/^Digit[0-9]$/.test(code)) return 'key.keyboard.' + code.slice(5);
  if (/^F([1-9]|1[0-9]|2[0-5])$/.test(code)) return 'key.keyboard.' + code.toLowerCase();
  if (/^Numpad[0-9]$/.test(code)) return 'key.keyboard.keypad.' + code.slice(6);
  return fromCode[code] ? 'key.keyboard.' + fromCode[code] : null;
}

/** Maustaste beim Klick (0 links, 1 Mitte, 2 rechts, 3/4 Seitentasten) wie Minecraft sie schreibt. */
export function keyFromMouse(button: number): string {
  return button === 0 ? 'key.mouse.left' : button === 1 ? 'key.mouse.middle' : button === 2 ? 'key.mouse.right' : `key.mouse.${button + 1}`;
}
