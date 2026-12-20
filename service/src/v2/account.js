// Anmeldung, eigenes Konto und angemeldete Geräte

import { bearerToken, requireNotBanned, roleOf, verifyCertificate } from "../auth.js";
import { DAY, MAX_CLOCK_SKEW, PLAYER_NAME, TOKEN_DAYS, UUID } from "../constants.js";
import { json, need } from "../http.js";
import { disconnect, pushSync } from "../push.js";
import { cleanText, isString, randomHex, sha256 } from "../util.js";
import { leaveStatements } from "./party.js";
import { abandon, removeAbandoned } from "./names.js";

export async function v2Register({ db, body }) {
  need(isString(body.uuid, UUID) && isString(body.name, PLAYER_NAME)
    && typeof body.publicKey === "string" && typeof body.publicKeySignature === "string" && typeof body.signature === "string"
    && Number.isSafeInteger(body.expiresAt) && Number.isSafeInteger(body.timestamp));

  const now = Date.now();
  need(Math.abs(now - body.timestamp) <= MAX_CLOCK_SKEW, 403, "clock_skew", "Zeitstempel ungültig – stimmt die Uhr des PCs?");
  need(body.expiresAt >= now, 403, "certificate_expired");
  await verifyCertificate(body, "axoclient", body.publicKeySignature);
  await requireNotBanned(db, body.uuid);

  const token = randomHex(32);
  const device = cleanText(body.device, 40) || null;
  await db.batch([
    db.prepare(
      "INSERT INTO users (uuid, name, last_seen) VALUES (?1, ?2, ?3) " +
      "ON CONFLICT(uuid) DO UPDATE SET name = excluded.name, last_seen = excluded.last_seen"
    ).bind(body.uuid, body.name, now),
    db.prepare("INSERT INTO tokens (hash, uuid, created, device, used) VALUES (?1, ?2, ?3, ?4, ?3)")
      .bind(await sha256(token), body.uuid, now, device),
    db.prepare("DELETE FROM tokens WHERE uuid = ?1 AND created < ?2").bind(body.uuid, now - TOKEN_DAYS * DAY)
  ]);
  return json({ token, uuid: body.uuid, name: body.name });
}

export async function v2SignOut({ db, request }) {
  await db.prepare("DELETE FROM tokens WHERE hash = ?1").bind(await sha256(bearerToken(request))).run();
  return json({ ok: true });
}

export async function meOf(context) {
  const user = await context.db.prepare("SELECT uuid, name FROM users WHERE uuid = ?1").bind(context.me).first();
  return { uuid: user.uuid, name: user.name, role: await roleOf(context, context.me) ?? "user" };
}

export async function v2Me(context) {
  return json(await meOf(context));
}

/** Nur ein Teil des Hashs verlässt den Dienst; daraus lässt sich kein Token ableiten. */
export async function v2Devices({ db, me, device }) {
  const { results } = await db.prepare(
    "SELECT substr(hash, 1, 32) AS id, device, created, used FROM tokens WHERE uuid = ?1 AND created > ?2 ORDER BY used DESC, created DESC LIMIT 100"
  ).bind(me, Date.now() - TOKEN_DAYS * DAY).all();
  return json({
    devices: results.map(row => ({ id: row.id, name: row.device, created: row.created, used: row.used ?? row.created, current: row.id === device }))
  });
}

export async function v2RemoveDevice(context, id) {
  const { db, me } = context;
  const removed = await db.prepare("DELETE FROM tokens WHERE uuid = ?1 AND substr(hash, 1, 32) = ?2").bind(me, id).run();
  need(removed.meta?.changes > 0, 404, "not_found");
  // Offene Verbindungen neu aufbauen lassen; das abgemeldete Gerät kommt nicht mehr herein
  disconnect(context, me);
  return json({ ok: true });
}

export async function v2RemoveOtherDevices(context) {
  const { db, me, device } = context;
  await db.prepare("DELETE FROM tokens WHERE uuid = ?1 AND substr(hash, 1, 32) != ?2").bind(me, device).run();
  disconnect(context, me);
  return json({ ok: true });
}

/**
 * Alles zu diesem Konto löschen (DSGVO). Was andere zu ihrem Schutz gesetzt haben, bleibt: ihre Blockierungen, Meldungen
 * und eine Sperre durch Admins. Sonst ließe sich beides mit Löschen und Neuanmelden umgehen.
 */
export async function v2DeleteMe(context) {
  const { db, me } = context;
  const { results: friends } = await db.prepare("SELECT friend AS uuid FROM friends WHERE owner = ?1 LIMIT 40").bind(me).all();
  await db.batch([
    ...await leaveStatements(db, me),
    abandon(db, "uuid = ?1", me),
    ...[
      "DELETE FROM tokens WHERE uuid = ?1",
      "DELETE FROM status WHERE uuid = ?1",
      "DELETE FROM friends WHERE owner = ?1 OR friend = ?1",
      "DELETE FROM sessions WHERE uuid = ?1",
      "DELETE FROM notifications WHERE recipient = ?1 OR sender = ?1",
      "DELETE FROM capes WHERE uuid = ?1",
      "DELETE FROM capes WHERE cape IN (SELECT id FROM cape_images WHERE owner = ?1)",
      "DELETE FROM cape_images WHERE owner = ?1",
      "DELETE FROM cape_submissions WHERE uuid = ?1",
      "DELETE FROM shares WHERE sender = ?1 OR recipient = ?1",
      "DELETE FROM inbox WHERE sender = ?1 OR recipient = ?1",
      "DELETE FROM blocks WHERE owner = ?1",
      "DELETE FROM messages WHERE sender = ?1 OR channel LIKE 'dm:' || ?1 || ':%' OR channel LIKE 'dm:%:' || ?1",
      "DELETE FROM chat_reads WHERE uuid = ?1",
      "DELETE FROM party_invites WHERE uuid = ?1 OR sender = ?1",
      "DELETE FROM pack_members WHERE uuid = ?1 OR pack IN (SELECT id FROM packs WHERE owner = ?1)",
      "DELETE FROM packs WHERE owner = ?1",
      "DELETE FROM reports WHERE reporter = ?1",
      "DELETE FROM admins WHERE uuid = ?1",
      "DELETE FROM admin_totp WHERE uuid = ?1",
      "DELETE FROM device_keys WHERE uuid = ?1",
      "DELETE FROM users WHERE uuid = ?1"
    ].map(sql => db.prepare(sql).bind(me))
  ]);
  context.execution.waitUntil(removeAbandoned(context.env, db));
  disconnect(context, me);
  pushSync(context, friends.map(row => row.uuid));
  return json({ ok: true });
}
