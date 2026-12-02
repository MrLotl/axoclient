// Schlüsselverzeichnis für die Ende-zu-Ende-Verschlüsselung des Chats.
//
// Jedes Gerät hat zwei P-256-Schlüssel: "agreement" (ECDH, damit andere ihm Nachrichten verschlüsseln) und "signing"
// (ECDSA, damit Empfänger und bei Meldungen der Dienst prüfen können, wer eine Nachricht geschrieben hat). Beide sind mit
// dem Spieler-Zertifikat von Mojang unterschrieben. So kann auch der Dienst keinen fremden Schlüssel unterschieben: dafür
// bräuchte er den privaten Schlüssel des Spielers, und den bekommt nur, wer sich bei Microsoft als dieser Spieler anmeldet.
//
// Der Dienst sieht nur öffentliche Schlüssel und verschlüsselte Nachrichten, nie deren Inhalt.

import { isIssuedByMojang, verifyRsa } from "../auth.js";
import { BASE64, DAY, KEY_ID, MAX_KEY_CHARS, MAX_KEY_DEVICES, MESSAGE_DAYS, TOKEN_DAYS } from "../constants.js";
import { json, need } from "../http.js";
import { areMutualFriends, isBlockedEitherWay } from "../shared.js";
import { base64ToBytes, isString, toHex } from "../util.js";
import { partyIdOf, partyMembers } from "./party.js";

const encoder = new TextEncoder();

/** Diese Nachricht unterschreibt der Spieler mit seinem Mojang-Schlüssel (RSA, SHA-256). */
export function bindingMessage(uuid, agreement, signing) {
  return `axoclient:keys:v1:${uuid}:${agreement}:${signing}`;
}

/** Kennung eines Geräteschlüssels: die ersten 16 Byte von SHA-256 über den öffentlichen ECDH-Schlüssel (SPKI). */
export async function keyId(agreementBytes) {
  return toHex(new Uint8Array(await crypto.subtle.digest("SHA-256", agreementBytes))).slice(0, 32);
}

function isKey(value) {
  return isString(value, BASE64) && value.length <= MAX_KEY_CHARS;
}

async function isP256(bytes, algorithm, usages) {
  try {
    await crypto.subtle.importKey("spki", bytes, { name: algorithm, namedCurve: "P-256" }, false, usages);
    return true;
  } catch {
    return false;
  }
}

/**
 * PUT /v2/keys: { agreement, signing, certificate: { key, signature, expiresAt }, signature }
 * Gilt für dieses Gerät; derselbe Schlüssel mit neuem Token (nach dem Neuanmelden) ersetzt nur die Gerätezuordnung.
 */
export async function v2PutKeys({ db, me, device, body }) {
  const certificate = body.certificate;
  need(isKey(body.agreement) && isKey(body.signing) && isKey(body.signature) && certificate && typeof certificate === "object"
    && isKey(certificate.key) && isKey(certificate.signature) && Number.isSafeInteger(certificate.expiresAt));
  const now = Date.now();
  need(certificate.expiresAt >= now, 403, "certificate_expired");
  const agreement = base64ToBytes(body.agreement);
  need(await isP256(agreement, "ECDH", []) && await isP256(base64ToBytes(body.signing), "ECDSA", ["verify"]), 400, "invalid_key");
  const playerKey = base64ToBytes(certificate.key);
  need(await isIssuedByMojang(me, playerKey, certificate.expiresAt, certificate.signature), 403, "invalid_certificate");
  need(await verifySafely(playerKey, body.signature, encoder.encode(bindingMessage(me, body.agreement, body.signing))), 403, "invalid_signature");

  const kid = await keyId(agreement);
  await db.prepare(
    "INSERT INTO device_keys (uuid, kid, device, agreement, signing, cert_key, cert_signature, cert_expires, signature, created, updated) " +
    "VALUES (?1, ?2, ?3, ?4, ?5, ?6, ?7, ?8, ?9, ?10, ?10) " +
    "ON CONFLICT(uuid, kid) DO UPDATE SET device = excluded.device, cert_key = excluded.cert_key, " +
    "cert_signature = excluded.cert_signature, cert_expires = excluded.cert_expires, signature = excluded.signature, updated = excluded.updated"
  ).bind(me, kid, device, body.agreement, body.signing, certificate.key, certificate.signature, certificate.expiresAt, body.signature, now).run();
  return json({ kid });
}

async function verifySafely(spki, signature, data) {
  try {
    return await verifyRsa(spki, "SHA-256", signature, data);
  } catch {
    return false;
  }
}

/**
 * Schlüssel der Spieler. "active": das Gerät ist noch angemeldet, nur dorthin wird verschlüsselt. Ältere (bis 30 Tage)
 * braucht man nur noch, um Unterschriften älterer Nachrichten zu prüfen.
 */
export async function keysOf(db, uuids) {
  if (uuids.length === 0)
    return {};
  const now = Date.now();
  const marks = uuids.map((_, index) => `?${index + 3}`).join(", ");
  const { results } = await db.prepare(
    "SELECT k.uuid, k.kid, k.agreement, k.signing, k.cert_key, k.cert_signature, k.cert_expires, k.signature, k.updated, " +
    "EXISTS (SELECT 1 FROM tokens t WHERE t.uuid = k.uuid AND substr(t.hash, 1, 32) = k.device AND t.created > ?1) AS active " +
    `FROM device_keys k WHERE k.updated > ?2 AND k.uuid IN (${marks}) ORDER BY k.updated DESC`
  ).bind(now - TOKEN_DAYS * DAY, now - MESSAGE_DAYS * DAY, ...uuids).all();
  const byUser = Object.fromEntries(uuids.map(uuid => [uuid, []]));
  for (const row of results) {
    const list = byUser[row.uuid];
    // Höchstens so viele aktive Geräte je Spieler, damit eine Nachricht nicht beliebig wächst
    const active = Boolean(row.active) && list.filter(entry => entry.active).length < MAX_KEY_DEVICES;
    list.push({
      kid: row.kid, agreement: row.agreement, signing: row.signing, active,
      certificate: { key: row.cert_key, signature: row.cert_signature, expiresAt: row.cert_expires },
      signature: row.signature
    });
  }
  return byUser;
}

/** GET /v2/keys/{uuid}: eigene Schlüssel oder die eines gegenseitigen Freundes bzw. eines Gruppenmitglieds. */
export async function v2GetKeys({ db, me }, uuid) {
  if (uuid !== me) {
    const friends = await areMutualFriends(db, me, uuid) && !await isBlockedEitherWay(db, me, uuid);
    const party = await partyIdOf(db, me);
    need(friends || (party && party === await partyIdOf(db, uuid)), 403, "not_mutual");
  }
  return json({ uuid, keys: (await keysOf(db, [uuid]))[uuid] });
}

/** GET /v2/party/keys: Schlüssel aller Mitglieder der eigenen Gruppe. */
export async function v2PartyKeys({ db, me }) {
  const party = await partyIdOf(db, me);
  need(party, 404, "no_party");
  const members = (await partyMembers(db, party)).map(member => member.uuid);
  return json({ party, members: await keysOf(db, members) });
}

/** Unterschrift einer Nachricht (ECDSA P-256, SHA-256, r||s). Steht so auch im Launcher. */
export function signedText(channel, sender, timestamp, text) {
  return `axoclient-chat-v1\n${channel}\n${sender}\n${timestamp}\n${text}`;
}

/** Prüft eine Unterschrift mit einem hinterlegten Schlüssel des Absenders (für Meldungen). */
export async function verifyMessage(db, sender, kid, channel, timestamp, text, signature) {
  if (!isString(kid, KEY_ID) || !isString(signature, BASE64) || signature.length > MAX_KEY_CHARS)
    return false;
  const row = await db.prepare("SELECT signing FROM device_keys WHERE uuid = ?1 AND kid = ?2").bind(sender, kid).first();
  if (!row)
    return false;
  try {
    const key = await crypto.subtle.importKey("spki", base64ToBytes(row.signing), { name: "ECDSA", namedCurve: "P-256" }, false, ["verify"]);
    return await crypto.subtle.verify({ name: "ECDSA", hash: "SHA-256" }, key, base64ToBytes(signature),
      encoder.encode(signedText(channel, sender, timestamp, text)));
  } catch {
    return false;
  }
}
