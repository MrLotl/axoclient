// Zwei-Faktor-Bestätigung für Admins und den Besitzer (TOTP nach RFC 6238, wie Google Authenticator, Aegis, 1Password).
//
// Ablauf: einmal einrichten (Geheimnis in die Authenticator-App übernehmen, ersten Code eingeben), danach vor
// Admin-Aktionen einen Code eingeben. Das gilt TOTP_ELEVATED lang für dieses Gerät. Ein gestohlenes Token allein reicht
// so nicht mehr für Admin-Rechte.
//
// Das Geheimnis liegt mit TOTP_KEY verschlüsselt in der Datenbank (Worker-Secret: "npx wrangler secret put TOTP_KEY").

import { DAY, TOTP_ELEVATED, TOTP_LOCK, TOTP_MAX_FAILURES, TOTP_PERIOD, TOTP_WINDOW } from "../constants.js";
import { json, need } from "../http.js";
import { adminLog } from "../shared.js";
import { base64ToBytes } from "../util.js";

const BASE32 = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

export function base32(bytes) {
  let bits = 0;
  let value = 0;
  let output = "";
  for (const byte of bytes) {
    value = (value << 8) | byte;
    bits += 8;
    while (bits >= 5) {
      output += BASE32[(value >>> (bits - 5)) & 31];
      bits -= 5;
    }
  }
  if (bits > 0)
    output += BASE32[(value << (5 - bits)) & 31];
  return output;
}

function bytesToBase64(bytes) {
  return btoa(String.fromCharCode(...bytes));
}

async function storageKey(env) {
  need(typeof env.TOTP_KEY === "string" && env.TOTP_KEY.length >= 16, 503, "totp_unavailable",
    "Auf dem Dienst fehlt das Secret TOTP_KEY.");
  const raw = await crypto.subtle.digest("SHA-256", new TextEncoder().encode(env.TOTP_KEY));
  return crypto.subtle.importKey("raw", raw, "AES-GCM", false, ["encrypt", "decrypt"]);
}

async function seal(env, secret) {
  const nonce = crypto.getRandomValues(new Uint8Array(12));
  const sealed = new Uint8Array(await crypto.subtle.encrypt({ name: "AES-GCM", iv: nonce }, await storageKey(env), secret));
  const bytes = new Uint8Array(12 + sealed.length);
  bytes.set(nonce);
  bytes.set(sealed, 12);
  return bytesToBase64(bytes);
}

async function open(env, stored) {
  const bytes = base64ToBytes(stored);
  return new Uint8Array(await crypto.subtle.decrypt({ name: "AES-GCM", iv: bytes.slice(0, 12) }, await storageKey(env), bytes.slice(12)));
}

/** Code für einen Zeitschritt (HMAC-SHA1, 6 Stellen). */
export async function totpCode(secret, step) {
  const counter = new Uint8Array(8);
  new DataView(counter.buffer).setBigUint64(0, BigInt(step));
  const key = await crypto.subtle.importKey("raw", secret, { name: "HMAC", hash: "SHA-1" }, false, ["sign"]);
  const hash = new Uint8Array(await crypto.subtle.sign("HMAC", key, counter));
  const offset = hash[19] & 15;
  const number = ((hash[offset] & 127) << 24) | (hash[offset + 1] << 16) | (hash[offset + 2] << 8) | hash[offset + 3];
  return String(number % 1_000_000).padStart(6, "0");
}

/** Passender Zeitschritt (höchstens TOTP_WINDOW daneben) oder null. Jeder Code gilt nur einmal (lastStep). */
async function matchingStep(secret, code, lastStep, now) {
  const current = Math.floor(now / 1000 / TOTP_PERIOD);
  for (let step = current - TOTP_WINDOW; step <= current + TOTP_WINDOW; step++)
    if (step > lastStep && await totpCode(secret, step) === code)
      return step;
  return null;
}

async function rowOf(db, uuid) {
  return db.prepare("SELECT secret, confirmed, last_step, failures, locked_until FROM admin_totp WHERE uuid = ?1").bind(uuid).first();
}

/** GET /v2/admin/totp */
export async function v2TotpStatus({ db, me, elevated }) {
  const row = await rowOf(db, me);
  const now = Date.now();
  return json({
    configured: Boolean(row?.confirmed),
    elevatedUntil: elevated > now ? elevated : null,
    lockedUntil: row?.locked_until > now ? row.locked_until : null
  });
}

/** POST /v2/admin/totp: neues Geheimnis (solange noch keins bestätigt ist). */
export async function v2TotpSetup({ env, db, me }) {
  const row = await rowOf(db, me);
  need(!row?.confirmed, 409, "totp_exists", "Die Zwei-Faktor-Bestätigung ist schon eingerichtet.");
  const secret = crypto.getRandomValues(new Uint8Array(20));
  await db.prepare(
    "INSERT INTO admin_totp (uuid, secret, confirmed, last_step, failures, locked_until, created) VALUES (?1, ?2, NULL, 0, 0, NULL, ?3) " +
    "ON CONFLICT(uuid) DO UPDATE SET secret = excluded.secret, last_step = 0, failures = 0, locked_until = NULL, created = excluded.created"
  ).bind(me, await seal(env, secret), Date.now()).run();
  const { name } = await db.prepare("SELECT name FROM users WHERE uuid = ?1").bind(me).first();
  const text = base32(secret);
  return json({
    secret: text,
    uri: `otpauth://totp/AxoClient:${encodeURIComponent(name)}?secret=${text}&issuer=AxoClient&algorithm=SHA1&digits=6&period=${TOTP_PERIOD}`
  });
}

/** POST /v2/admin/totp/verify { code }: bestätigt die Einrichtung bzw. schaltet Admin-Aktionen für dieses Gerät frei. */
export async function v2TotpVerify({ env, db, me, device, body }) {
  const code = typeof body.code === "string" ? body.code.replace(/\s/g, "") : "";
  need(/^\d{6}$/.test(code), 400, "totp_invalid", "Der Code hat sechs Ziffern.");
  const row = await rowOf(db, me);
  need(row, 403, "totp_setup_required", "Richte zuerst die Zwei-Faktor-Bestätigung ein.");
  const now = Date.now();
  need(!(row.locked_until > now), 429, "totp_locked", "Zu viele falsche Codes. Versuche es später erneut.");

  const step = await matchingStep(await open(env, row.secret), code, row.last_step, now);
  if (step == null) {
    const failures = row.failures + 1;
    await db.prepare("UPDATE admin_totp SET failures = ?2, locked_until = ?3 WHERE uuid = ?1")
      .bind(me, failures >= TOTP_MAX_FAILURES ? 0 : failures, failures >= TOTP_MAX_FAILURES ? now + TOTP_LOCK : null).run();
    need(false, 403, "totp_invalid", "Der Code stimmt nicht.");
  }

  const until = now + TOTP_ELEVATED;
  const statements = [
    db.prepare("UPDATE admin_totp SET last_step = ?2, failures = 0, locked_until = NULL, confirmed = COALESCE(confirmed, ?3) WHERE uuid = ?1")
      .bind(me, step, now),
    db.prepare("UPDATE tokens SET elevated = ?3 WHERE uuid = ?1 AND substr(hash, 1, 32) = ?2").bind(me, device, until)
  ];
  if (!row.confirmed)
    statements.push(adminLog(db, me, "totp.setup", me));
  await db.batch(statements);
  return json({ elevatedUntil: until });
}

/** DELETE /v2/admin/totp/session: Admin-Freigabe dieses Geräts sofort beenden. */
export async function v2TotpEnd({ db, me, device }) {
  await db.prepare("UPDATE tokens SET elevated = NULL WHERE uuid = ?1 AND substr(hash, 1, 32) = ?2").bind(me, device).run();
  return json({ ok: true });
}

/** DELETE /v2/admin/totp/{uuid}: nur der Besitzer; der Admin muss danach neu einrichten (z. B. Handy verloren). */
export async function v2TotpReset({ db, me }, uuid) {
  await db.batch([
    db.prepare("DELETE FROM admin_totp WHERE uuid = ?1").bind(uuid),
    db.prepare("UPDATE tokens SET elevated = NULL WHERE uuid = ?1").bind(uuid),
    adminLog(db, me, "totp.reset", uuid)
  ]);
  return json({ ok: true });
}

/** Für das tägliche Aufräumen: nie bestätigte Einrichtungen verfallen nach einem Tag. */
export function totpCleanUp(db, now) {
  return db.prepare("DELETE FROM admin_totp WHERE confirmed IS NULL AND created < ?1").bind(now - DAY);
}
