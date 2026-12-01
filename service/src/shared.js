// Von der alten Schnittstelle und v2 gemeinsam genutzt

import { ACTIVE_DAYS, DAY, SESSION_DAYS, SESSION_GAP } from "./constants.js";

/** Aktive AxoClient-Spieler unter diesen UUIDs, mit dem Umhang, den sie tragen dürfen. */
export async function activePlayers(db, uuids) {
  const now = Date.now();
  const placeholders = uuids.map((_, i) => "?" + (i + 2)).join(",");
  const { results } = await db.prepare(
    "SELECT u.uuid, i.id AS cape FROM users u LEFT JOIN capes c ON c.uuid = u.uuid " +
    `LEFT JOIN cape_images i ON i.id = c.cape AND ${WEARABLE_BY("c.uuid")} ` +
    `WHERE u.last_seen > ?1 AND u.uuid IN (${placeholders}) ` +
    `AND NOT EXISTS (SELECT 1 FROM bans b WHERE b.uuid = u.uuid AND (b.until IS NULL OR b.until > ${now}))`
  ).bind(now - ACTIVE_DAYS * DAY, ...uuids).all();
  return results;
}

/** Laufende Sitzung verlängern oder eine neue beginnen (gemeinsam für alten und v2-Status). */
export async function sessionStatements(db, me, server, instance, now, gap = SESSION_GAP) {
  const open = await db.prepare(
    "SELECT id FROM sessions WHERE uuid = ?1 AND ended > ?2 AND server IS ?3 AND instance IS ?4 " +
    "ORDER BY ended DESC LIMIT 1"
  ).bind(me, now - Math.max(gap, SESSION_GAP), server, instance).first();
  return open
    ? [db.prepare("UPDATE sessions SET ended = ?1 WHERE id = ?2").bind(now, open.id)]
    : [
      db.prepare("INSERT INTO sessions (uuid, server, instance, started, ended) VALUES (?1, ?2, ?3, ?4, ?4)")
        .bind(me, server, instance, now),
      db.prepare("DELETE FROM sessions WHERE uuid = ?1 AND ended < ?2").bind(me, now - SESSION_DAYS * DAY)
    ];
}

export function unfriendStatements(db, a, b) {
  return [
    db.prepare("DELETE FROM friends WHERE (owner = ?1 AND friend = ?2) OR (owner = ?2 AND friend = ?1)").bind(a, b),
    db.prepare("DELETE FROM notifications WHERE (recipient = ?1 AND sender = ?2) OR (recipient = ?2 AND sender = ?1)")
      .bind(a, b),
    // Ohne Freundschaft auch kein gemeinsames Abo und keine offene Gruppeneinladung
    db.prepare("DELETE FROM pack_members WHERE (uuid = ?1 AND pack IN (SELECT id FROM packs WHERE owner = ?2)) " +
      "OR (uuid = ?2 AND pack IN (SELECT id FROM packs WHERE owner = ?1))").bind(a, b),
    db.prepare("DELETE FROM party_invites WHERE (uuid = ?1 AND sender = ?2) OR (uuid = ?2 AND sender = ?1)").bind(a, b)
  ];
}

/** Seit wann a und b gegenseitig befreundet sind, oder null. */
export async function friendsSince(db, a, b) {
  const row = await db.prepare(
    "SELECT (SELECT created FROM friends WHERE owner = ?1 AND friend = ?2) AS a, " +
    "(SELECT created FROM friends WHERE owner = ?2 AND friend = ?1) AS b"
  ).bind(a, b).first();
  return row?.a != null && row?.b != null ? Math.max(row.a, row.b) : null;
}

export async function areMutualFriends(db, a, b) {
  return await friendsSince(db, a, b) != null;
}

export async function isBlockedEitherWay(db, a, b) {
  return !!await db.prepare(
    "SELECT 1 FROM blocks WHERE (owner = ?1 AND blocked = ?2) OR (owner = ?2 AND blocked = ?1)"
  ).bind(a, b).first();
}

export function notify(db, recipient, kind, sender, created, server = null, version = null, data = null) {
  return db.prepare(
    "INSERT INTO notifications (recipient, kind, sender, server, version, created, data) " +
    "VALUES (?1, ?2, ?3, ?4, ?5, ?6, ?7)"
  ).bind(recipient, kind, sender, server, version, created, data == null ? null : JSON.stringify(data));
}

/** SQL-Bedingung: Umhang i darf von diesem Spieler getragen werden. */
export const WEARABLE_BY = uuid => `(i.owner IS NULL OR i.owner = ${uuid})`;

export function capeImageInfo(db, id) {
  return db.prepare("SELECT id, owner FROM cape_images WHERE id = ?1").bind(id).first();
}

export async function allCapes(db) {
  const { results } = await db.prepare("SELECT id, name, owner FROM cape_images ORDER BY owner IS NOT NULL, created").all();
  return results.map(r => r.owner ? { id: r.id, name: r.name, owner: r.owner } : { id: r.id, name: r.name });
}

/** Mit ?v=… (ändert sich mit dem Bild) unbegrenzt zwischenspeicherbar; sonst kurz, mit ETag für eine billige Rückfrage. */
export async function capeImage({ db, request, url }, id) {
  const info = await db.prepare("SELECT created FROM cape_images WHERE id = ?1").bind(id).first();
  if (!info)
    return new Response("Diesen Umhang gibt es nicht.", { status: 404 });
  const headers = {
    "Content-Type": "image/png",
    "Cache-Control": url.searchParams.get("v") === String(info.created) ? "public, max-age=31536000, immutable" : "public, max-age=300",
    "ETag": `"${info.created}"`
  };
  if (request.headers.get("If-None-Match") === headers.ETag)
    return new Response(null, { status: 304, headers });
  const row = await db.prepare("SELECT png FROM cape_images WHERE id = ?1").bind(id).first();
  return new Response(new Uint8Array(row.png), { headers });
}

/** Breite und Höhe aus dem PNG-Kopf, oder null, wenn es kein PNG ist. */
export function pngSize(bytes) {
  const signature = [0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a];
  if (bytes.length < 24 || signature.some((b, i) => bytes[i] !== b))
    return null;
  const view = new DataView(bytes.buffer, bytes.byteOffset, bytes.byteLength);
  return { width: view.getUint32(16), height: view.getUint32(20) };
}

export function slug(name) {
  return name.toLowerCase()
    .replace(/ä/g, "ae").replace(/ö/g, "oe").replace(/ü/g, "ue").replace(/ß/g, "ss")
    .replace(/[^a-z0-9]+/g, "-").replace(/^-+/, "").slice(0, 28).replace(/-+$/, "") || "umhang";
}

export function freeId(base, taken) {
  for (let n = 1; ; n++) {
    const id = n === 1 ? base : `${base}-${n}`;
    if (!taken.has(id))
      return id;
  }
}

export function adminLog(db, actor, action, target, detail = null) {
  return db.prepare("INSERT INTO admin_log (actor, action, target, detail, created) VALUES (?1, ?2, ?3, ?4, ?5)")
    .bind(actor, action, target, detail, Date.now());
}

/** Summe und Server der gemeinsam verbrachten Spielzeit (Überschneidung der Sitzungen auf demselben Server). */
export async function sharedPlaytime(db, me, other) {
  const overlap = "MAX(0, MIN(a.ended, b.ended) - MAX(a.started, b.started))";
  const shared =
    "FROM sessions a JOIN sessions b ON a.server = b.server AND a.started < b.ended AND b.started < a.ended " +
    "WHERE a.uuid = ?1 AND b.uuid = ?2 AND a.server IS NOT NULL";
  const [together, servers] = await db.batch([
    db.prepare(`SELECT SUM(${overlap}) AS ms, MAX(MIN(a.ended, b.ended)) AS last ${shared}`).bind(me, other),
    db.prepare(`SELECT a.server, SUM(${overlap}) AS ms ${shared} GROUP BY a.server ORDER BY ms DESC LIMIT 6`).bind(me, other)
  ]);
  return {
    together: Math.round((together.results[0]?.ms ?? 0) / 1000),
    last: together.results[0]?.last ?? null,
    servers: servers.results.map(row => ({ address: row.server, seconds: Math.round(row.ms / 1000) }))
  };
}

/** Teilen sich mehrere UUIDs einen Namen (umbenannte Konten), gewinnt der zuletzt aktive Spieler. */
export function userByName(db, name) {
  return db.prepare("SELECT uuid, name FROM users WHERE name = ?1 COLLATE NOCASE ORDER BY last_seen DESC LIMIT 1").bind(name).first();
}
