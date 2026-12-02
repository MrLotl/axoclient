// Anmeldung, Rollen und Sperren. Der Nachweis beim Registrieren ist das Spieler-Zertifikat, das Minecraft auch für
// signierte Chatnachrichten nutzt: Mojang hat den Schlüssel für diese UUID unterschrieben, und der Launcher hat mit dem
// privaten Schlüssel eine Nachricht mit Zeitstempel signiert. Dafür braucht es keine Verbindung zu Mojang, und das
// Minecraft-Token kommt nie hier an. Bewiesen ist damit die UUID, nicht der Name.

import { DAY, MOJANG_KEYS, ONLINE_NOTICE_AFTER, ONLINE_NOTICE_REPEAT, SEEN_WRITE_MILLIS, SEEN_WRITE_MILLIS_V2, TOKEN, TOKEN_DAYS,
  UUID } from "./constants.js";
import { ApiError, expect, HttpError, need } from "./http.js";
import { base64ToBytes, hexToBytes, isString, sha256 } from "./util.js";

/** Jede Anfrage mit Token zählt als "gesehen" – daraus ergibt sich der Online-Status für Freunde. */
export async function authenticate(db, body) {
  expect(isString(body.token, TOKEN), "Nicht angemeldet", 401);
  const row = await db.prepare(
    "SELECT t.uuid, u.last_seen, b.uuid AS banned, b.until FROM tokens t LEFT JOIN users u ON u.uuid = t.uuid " +
    "LEFT JOIN bans b ON b.uuid = t.uuid WHERE t.hash = ?1 AND t.created > ?2"
  ).bind(await sha256(body.token), Date.now() - TOKEN_DAYS * DAY).first();
  expect(row, "Nicht angemeldet", 401);
  expect(!isBanned(row), "Du bist vom AxoClient-Dienst gesperrt.", 403);
  await markSeen(db, row.uuid, row.last_seen ?? 0);
  return row.uuid;
}

/** Wer länger weg war, meldet sich bei seinen gegenseitigen Freunden als online. */
export async function markSeen(db, me, lastSeen, interval = SEEN_WRITE_MILLIS) {
  const now = Date.now();
  if (now - lastSeen < interval)
    return;
  const statements = [db.prepare("UPDATE users SET last_seen = ?1 WHERE uuid = ?2").bind(now, me)];
  if (now - lastSeen >= ONLINE_NOTICE_AFTER)
    statements.push(db.prepare(
      "INSERT INTO notifications (recipient, kind, sender, created) " +
      "SELECT f.owner, 'friend-online', ?1, ?2 FROM friends f " +
      "WHERE f.friend = ?1 AND EXISTS (SELECT 1 FROM friends g WHERE g.owner = ?1 AND g.friend = f.owner) " +
      "AND NOT EXISTS (SELECT 1 FROM notifications n WHERE n.recipient = f.owner AND n.sender = ?1 " +
      "AND n.kind = 'friend-online' AND n.created > ?3)"
    ).bind(me, now, now - ONLINE_NOTICE_REPEAT));
  await db.batch(statements);
}

export function ownerUuids(env) {
  return String(env.OWNER_UUID ?? "").toLowerCase().replace(/-/g, "").split(/[\s,;]+/).filter(u => UUID.test(u));
}

/** "owner", "admin" oder null */
export async function roleOf({ env, db }, uuid) {
  if (ownerUuids(env).includes(uuid))
    return "owner";
  return await db.prepare("SELECT 1 FROM admins WHERE uuid = ?1").bind(uuid).first() ? "admin" : null;
}

export async function requireRole(ctx, needed) {
  const role = await roleOf(ctx, ctx.me);
  if (needed === "owner")
    expect(role === "owner", "Das darf nur der Besitzer des Dienstes.", 403);
  else
    expect(role !== null, "Das dürfen nur Admins.", 403);
}

/** prefix: "mclauncher-badge" (alter Launcher) oder "axoclient" (v2) – steht in der signierten Nachricht. */
export async function verifyCertificate(b, prefix = "mclauncher-badge", keySignature = b.keySignature) {
  try {
    await checkCertificate(b, prefix, keySignature);
  } catch (error) {
    if (error instanceof HttpError || error instanceof ApiError)
      throw error;
    // Kaputtes Base64 oder ein unlesbarer Schlüssel
    throw new HttpError(403, "Spieler-Zertifikat ist beschädigt");
  }
}

async function checkCertificate(b, prefix, keySignature) {
  const publicKey = base64ToBytes(b.publicKey);
  expect(await isIssuedByMojang(b.uuid, publicKey, b.expiresAt, keySignature), "Spieler-Zertifikat wurde nicht von Mojang ausgestellt", 403);

  const message = new TextEncoder().encode(`${prefix}:register:${b.uuid}:${b.timestamp}`);
  expect(await verifyRsa(publicKey, "SHA-256", b.signature, message), "Signatur ungültig", 403);
}

let mojangKeys = MOJANG_KEYS;

/** Nur für die Tests: eigene "Mojang"-Schlüssel, damit sich Zertifikate erzeugen lassen. */
export function useMojangKeysForTests(keys) {
  mojangKeys = keys ?? MOJANG_KEYS;
}

/** Hat Mojang diesen Schlüssel für diese UUID (bis expiresAt) unterschrieben? Wie in Minecraft: UUID, Ablauf, Schlüssel. */
export async function isIssuedByMojang(uuid, publicKey, expiresAt, keySignature) {
  const certified = new Uint8Array(24 + publicKey.length);
  certified.set(hexToBytes(uuid), 0);
  new DataView(certified.buffer).setBigUint64(16, BigInt(expiresAt));
  certified.set(publicKey, 24);
  for (const key of mojangKeys)
    if (await verifyRsa(base64ToBytes(key), "SHA-1", keySignature, certified))
      return true;
  return false;
}

export async function verifyRsa(spki, hash, signatureBase64, data) {
  const algorithm = { name: "RSASSA-PKCS1-v1_5", hash };
  const key = await crypto.subtle.importKey("spki", spki, algorithm, false, ["verify"]);
  return crypto.subtle.verify(algorithm, key, base64ToBytes(signatureBase64), data);
}

/** Zeile mit banned/until aus einem LEFT JOIN auf bans */
function isBanned(row) {
  return row.banned != null && (row.until == null || row.until > Date.now());
}

export async function requireNotBanned(db, uuid) {
  const row = await db.prepare("SELECT uuid AS banned, until FROM bans WHERE uuid = ?1").bind(uuid).first();
  need(!row || !isBanned(row), 403, "banned", "Du bist vom AxoClient-Dienst gesperrt.");
}

export function bearerToken(request) {
  const header = request.headers.get("Authorization") ?? "";
  return header.startsWith("Bearer ") ? header.slice(7).trim() : "";
}

/** Liefert { uuid, device }; device ist die ID dieses Geräts in der Geräteliste. */
export async function authenticateV2(db, request) {
  const token = bearerToken(request);
  need(TOKEN.test(token), 401, "unauthorized");
  const hash = await sha256(token);
  const now = Date.now();
  const row = await db.prepare(
    "SELECT t.uuid, t.used, t.elevated, u.last_seen, b.uuid AS banned, b.until FROM tokens t JOIN users u ON u.uuid = t.uuid " +
    "LEFT JOIN bans b ON b.uuid = t.uuid WHERE t.hash = ?1 AND t.created > ?2"
  ).bind(hash, now - TOKEN_DAYS * DAY).first();
  need(row, 401, "unauthorized");
  need(!isBanned(row), 403, "banned", "Du bist vom AxoClient-Dienst gesperrt.");
  await markSeen(db, row.uuid, row.last_seen ?? 0, SEEN_WRITE_MILLIS_V2);
  if (now - (row.used ?? 0) > DAY)
    await db.prepare("UPDATE tokens SET used = ?1 WHERE hash = ?2").bind(now, hash).run();
  return { uuid: row.uuid, device: hash.slice(0, 32), elevated: row.elevated ?? 0 };
}

/**
 * Rollen "admin" und "owner" brauchen zusätzlich den Zwei-Faktor-Code (gilt eine Weile je Gerät).
 * "admin-setup" nur die Rolle: dort richtet man den Code ein bzw. gibt ihn ein.
 */
export async function requireRoleV2(context, needed) {
  const role = await roleOf(context, context.me);
  need(needed === "owner" ? role === "owner" : role !== null, 403, "forbidden");
  if (needed === "admin-setup")
    return;
  if (context.elevated > Date.now())
    return;
  const totp = await context.db.prepare("SELECT confirmed FROM admin_totp WHERE uuid = ?1").bind(context.me).first();
  need(totp?.confirmed, 403, "totp_setup_required", "Richte zuerst die Zwei-Faktor-Bestätigung ein.");
  need(false, 403, "totp_required", "Bitte gib deinen Zwei-Faktor-Code ein.");
}
