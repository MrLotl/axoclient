// Ende-zu-Ende verschlüsselte Inhalte (Chat, Postfach, geteilte Instanzen). Verschlüsselt und entschlüsselt wird nur im
// Launcher; der Dienst prüft hier allein die Form und die Größe.
//
// { v: 1, e: Einmal-Schlüssel, n: Nonce, c: Inhalt (AES-256-GCM), k: [{ id: Geräteschlüssel, n, w: Inhaltsschlüssel }] }

import { BASE64, KEY_ID, MAX_ENVELOPE_KEYS, MAX_KEY_CHARS } from "../constants.js";
import { need } from "../http.js";
import { isString } from "../util.js";

const isBase64 = (value, max) => isString(value, BASE64) && value.length <= max;

/** Der Umschlag als JSON-Text (nur die bekannten Felder) oder ein Fehler. */
export function sealedText(value, maxChars, tooLarge = "too_large", maxKeys = MAX_ENVELOPE_KEYS) {
  need(value && typeof value === "object" && !Array.isArray(value), 400, "encryption_required");
  const { v, e, n, c, k } = value;
  need(typeof c === "string" && c.length <= maxChars, 413, tooLarge);
  need(v === 1 && isBase64(e, MAX_KEY_CHARS) && isBase64(n, 24) && isBase64(c, maxChars)
    && Array.isArray(k) && k.length > 0 && k.length <= maxKeys
    && k.every(entry => entry && isString(entry.id, KEY_ID) && isBase64(entry.n, 24) && isBase64(entry.w, 96)));
  const text = JSON.stringify({ v, e, n, c, k: k.map(entry => ({ id: entry.id, n: entry.n, w: entry.w })) });
  need(text.length <= maxChars + maxKeys * 140, 413, tooLarge);
  return text;
}
