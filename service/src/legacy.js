// Die alte Schnittstelle (ohne Präfix, POST mit Token im Body) für Launcher bis 1.x. Abschalten: LEGACY_UNTIL in wrangler.toml.

import { authenticate, ownerUuids, requireNotBanned, requireRole, roleOf, verifyCertificate } from "./auth.js";
import { CAPE_ID, CAPE_IMAGE_PATH, DAY, DEFAULT_TTL, HOUR, MAX_CAPE_BYTES, MAX_CAPE_WIDTH, MAX_CLOCK_SKEW, MAX_FRIENDS, MAX_INBOX,
  MAX_INVITES_PER_HOUR, MAX_LEGACY_BYTES, MAX_PENDING_PER_PAIR, MAX_SENDS_PER_HOUR, MAX_SHARE_CHARS, MAX_UUIDS, MINUTE, NOTIFICATION_DAYS,
  ONLINE_MILLIS, PLAYER_NAME, SERVER_ADDRESS, SHARE_DAYS, SHARE_KINDS, TOKEN_DAYS, UUID } from "./constants.js";
import { expect, HttpError, json, readJson } from "./http.js";
import { limitByAddress } from "./limits.js";
import { pushSync } from "./push.js";
import { activePlayers, allCapes, areMutualFriends, capeImage, capeImageInfo, freeId, friendsSince, isBlockedEitherWay, notify, pngSize,
  sessionStatements, sharedPlaytime, slug, unfriendStatements, userByName, WEARABLE_BY } from "./shared.js";
import { base64ToBytes, cleanText, isString, parseJson, randomHex, sha256 } from "./util.js";

// Zugriff: "public" ohne Anmeldung, "user" mit Token aus /register, "admin"/"owner" zusätzlich mit dieser Rolle.

export const ROUTES = {
  "GET /": ["public", () => json({ ok: true, service: "mclauncher-badge" })],
  "GET /capes/capes.json": ["public", capeList],
  "POST /register": ["public", register],
  "POST /check": ["public", check],
  "POST /status": ["user", setStatus],
  "POST /friends": ["user", listFriends],
  "POST /friends/add": ["user", addFriend],
  "POST /friends/remove": ["user", removeFriend],
  "POST /friends/profile": ["user", friendProfile],
  "POST /invite": ["user", invite],
  "POST /notifications": ["user", listNotifications],
  "POST /notifications/read": ["user", readNotifications],
  "POST /cape": ["user", cape],
  "POST /capes/upload": ["user", uploadCape],
  "POST /capes/delete": ["user", deleteCape],
  "POST /admins": ["owner", listAdmins],
  "POST /admins/add": ["owner", addAdmin],
  "POST /admins/remove": ["owner", removeAdmin],
  "POST /share/send": ["user", sendShare],
  "POST /share/inbox": ["user", shareInbox],
  "POST /share/get": ["user", getShare],
  "POST /share/delete": ["user", deleteShare]
};

export async function handleLegacy(request, env, execution) {
  const url = new URL(request.url);
  const { pathname } = url;
  const imageId = request.method === "GET" ? pathname.match(CAPE_IMAGE_PATH)?.[1] : null;
  const route = imageId ? ["public", context => capeImage(context, imageId)] : ROUTES[`${request.method} ${pathname}`];
  if (!route)
    throw new HttpError(404, "Nicht gefunden");
  const until = Date.parse(env.LEGACY_UNTIL ?? "");
  expect(Number.isNaN(until) || Date.now() < until, "Diese Launcher-Version wird nicht mehr unterstützt. Bitte aktualisiere AxoClient.", 410);

  const [access, handler] = route;
  if (access === "public" && request.method === "POST")
    await limitByAddress(env, request, pathname === "/register" ? "REGISTER" : "PUBLIC");
  const body = request.method === "POST" ? await readJson(request, MAX_LEGACY_BYTES) : {};
  const context = { env, db: env.DB, request, url, execution, body, me: null };
  if (access !== "public") {
    context.me = await authenticate(context.db, context.body);
    if (access !== "user")
      await requireRole(context, access);
  }
  return handler(context);
}

export async function register({ db, body: b }) {
  expect(isString(b.uuid, UUID) && isString(b.name, PLAYER_NAME)
    && typeof b.publicKey === "string" && typeof b.keySignature === "string" && typeof b.signature === "string"
    && Number.isSafeInteger(b.expiresAt) && Number.isSafeInteger(b.timestamp));

  const now = Date.now();
  expect(Math.abs(now - b.timestamp) <= MAX_CLOCK_SKEW, "Zeitstempel ungültig – stimmt die Uhr des PCs?", 403);
  expect(b.expiresAt >= now, "Spieler-Zertifikat ist abgelaufen", 403);
  await verifyCertificate(b);
  await requireNotBanned(db, b.uuid);

  const token = randomHex(32);
  await db.batch([
    db.prepare(
      "INSERT INTO users (uuid, name, last_seen) VALUES (?1, ?2, ?3) " +
      "ON CONFLICT(uuid) DO UPDATE SET name = excluded.name, last_seen = excluded.last_seen"
    ).bind(b.uuid, b.name, now),
    db.prepare("INSERT INTO tokens (hash, uuid, created) VALUES (?1, ?2, ?3)").bind(await sha256(token), b.uuid, now),
    db.prepare("DELETE FROM tokens WHERE created < ?1").bind(now - TOKEN_DAYS * DAY)
  ]);
  return json({ ok: true, uuid: b.uuid, name: b.name, token });
}

/** Welche dieser Spieler nutzen AxoClient, und welchen Umhang tragen sie? (fragt die Mod ab) */
export async function check({ db, body }) {
  const uuids = Array.isArray(body.uuids)
    ? [...new Set(body.uuids.filter(u => isString(u, UUID)))].slice(0, MAX_UUIDS)
    : [];
  if (uuids.length === 0)
    return json({ users: [], capes: {} });

  const results = await activePlayers(db, uuids);
  const capes = Object.fromEntries(results.filter(r => r.cape).map(r => [r.uuid, r.cape]));
  return json({ users: results.map(r => r.uuid), capes });
}

export async function setStatus({ db, body, me }) {
  if (body.playing === false) {
    await db.prepare("DELETE FROM status WHERE uuid = ?1").bind(me).run();
    return json({ ok: true });
  }

  const server = isString(body.server, SERVER_ADDRESS) ? body.server : null;
  const version = typeof body.version === "string" ? body.version.slice(0, 64) : null;
  const instance = cleanText(body.instance, 60) || null;
  const now = Date.now();
  await db.batch([
    db.prepare(
      "INSERT INTO status (uuid, server, version, instance, updated, state, since) VALUES (?1, ?2, ?3, ?4, ?5, NULL, NULL) " +
      "ON CONFLICT(uuid) DO UPDATE SET server = excluded.server, version = excluded.version, " +
      "instance = excluded.instance, updated = excluded.updated, state = NULL, since = NULL, ttl = NULL"
    ).bind(me, server, version, instance, now),
    ...await sessionStatements(db, me, server, instance, now)
  ]);
  return json({ ok: true });
}

export async function listFriends({ db, me }) {
  const { results } = await db.prepare(
    "SELECT u.uuid, u.name, u.last_seen, s.server, s.version, s.instance, s.updated, s.state, s.ttl, " +
    "(SELECT f.created FROM friends f WHERE f.owner = ?1 AND f.friend = u.uuid) AS outgoing, " +
    "(SELECT f.created FROM friends f WHERE f.owner = u.uuid AND f.friend = ?1) AS incoming " +
    "FROM users u LEFT JOIN status s ON s.uuid = u.uuid " +
    "WHERE u.uuid IN (SELECT friend FROM friends WHERE owner = ?1 UNION SELECT owner FROM friends WHERE friend = ?1) " +
    "ORDER BY u.name COLLATE NOCASE"
  ).bind(me).all();

  const now = Date.now();
  const onlineSince = now - ONLINE_MILLIS;
  return json({
    friends: results.map(r => {
      const mutual = r.outgoing != null && r.incoming != null;
      // v2-Launcher melden sich auch im Menü; "spielt" heißt dort state = ingame, "versteckt" state = offline
      const hidden = r.state === "offline";
      const fresh = r.updated + (r.ttl ?? DEFAULT_TTL) > now;
      const playing = mutual && !hidden && fresh && (r.state == null || r.state === "ingame");
      return {
        uuid: r.uuid,
        name: r.name,
        state: mutual ? "friend" : r.outgoing != null ? "outgoing" : "incoming",
        playing,
        online: mutual && !hidden && (playing || fresh && r.state != null || r.last_seen > onlineSince),
        server: playing ? r.server : null,
        version: playing ? r.version : null,
        instance: playing ? r.instance : null,
        since: mutual ? Math.max(r.outgoing, r.incoming) : null,
        seen: mutual ? r.last_seen : null
      };
    })
  });
}

/** Ist die Gegenseite schon befreundet, wird daraus "angenommen", sonst eine neue Anfrage. */
export async function addFriend(context) {
  const { db, body, me } = context;
  const name = typeof body.name === "string" ? body.name.trim() : "";
  expect(PLAYER_NAME.test(name), "Ungültiger Spielername");
  const user = await userByName(db, name);
  expect(user, `${name} nutzt AxoClient nicht oder hat damit noch nie gespielt.`, 404);
  expect(user.uuid !== me, "Du kannst dich nicht selbst hinzufügen.");
  expect(!await isBlockedEitherWay(db, me, user.uuid), "Das ist gerade nicht möglich.", 403);
  const { n } = await db.prepare("SELECT COUNT(*) AS n FROM friends WHERE owner = ?1").bind(me).first();
  expect(n < MAX_FRIENDS, "Zu viele Freunde");

  const now = Date.now();
  const added = await db.prepare("INSERT OR IGNORE INTO friends (owner, friend, created) VALUES (?1, ?2, ?3)")
    .bind(me, user.uuid, now).run();
  if (added.meta?.changes > 0) {
    const accepted = !!await db.prepare("SELECT 1 FROM friends WHERE owner = ?1 AND friend = ?2")
      .bind(user.uuid, me).first();
    await db.batch([
      db.prepare(
        "DELETE FROM notifications WHERE kind = 'friend-request' " +
        "AND ((recipient = ?1 AND sender = ?2) OR (recipient = ?2 AND sender = ?1))"
      ).bind(user.uuid, me),
      notify(db, user.uuid, accepted ? "friend-accepted" : "friend-request", me, now)
    ]);
    pushSync(context, [user.uuid]);
  }
  return json({ ok: true, name: user.name });
}

/** Entfernt die Freundschaft in beide Richtungen (auch: Anfrage ablehnen oder zurückziehen). */
export async function removeFriend({ db, body, me }) {
  expect(isString(body.uuid, UUID));
  await db.batch(unfriendStatements(db, me, body.uuid));
  return json({ ok: true });
}

/** Gemeinsame Spielzeit = Überschneidung der Sitzungen auf demselben Server. */
export async function friendProfile({ db, body, me }) {
  expect(isString(body.uuid, UUID));
  const since = await friendsSince(db, me, body.uuid);
  expect(since != null, "Ihr seid (noch) keine gegenseitigen Freunde.", 403);

  const [shared, recent] = await Promise.all([
    sharedPlaytime(db, me, body.uuid),
    db.prepare("SELECT server, instance, started, ended FROM sessions WHERE uuid = ?1 ORDER BY ended DESC LIMIT 6").bind(body.uuid).all()
  ]);
  return json({
    since,
    together: shared.together,
    servers: shared.servers.map(entry => entry.address),
    recent: recent.results.map(r => ({ time: r.started, text: describeSession(r) }))
  });
}

export function describeSession({ server, instance, started, ended }) {
  const minutes = Math.max(1, Math.round((ended - started) / MINUTE));
  const length = minutes >= 60 ? `${Math.floor(minutes / 60)} Std ${minutes % 60} Min` : `${minutes} Min`;
  return [server ? `Auf ${server}` : "Einzelspieler oder Menü", instance, length].filter(Boolean).join(" · ");
}

export const LEGACY_KINDS = "('friend-request', 'friend-accepted', 'friend-online', 'invite')";

export async function invite(context) {
  const { db, body, me } = context;
  expect(isString(body.to, UUID) && isString(body.server, SERVER_ADDRESS));
  expect(await areMutualFriends(db, me, body.to), "Einladen geht nur unter gegenseitigen Freunden.", 403);

  const now = Date.now();
  const { n } = await db.prepare(
    "SELECT COUNT(*) AS n FROM notifications WHERE sender = ?1 AND kind = 'invite' AND created > ?2"
  ).bind(me, now - HOUR).first();
  expect(n < MAX_INVITES_PER_HOUR, "Du hast in der letzten Stunde zu viele Einladungen verschickt.", 429);

  const version = typeof body.version === "string" ? body.version.slice(0, 64) : null;
  await db.batch([
    db.prepare("DELETE FROM notifications WHERE recipient = ?1 AND sender = ?2 AND kind = 'invite'").bind(body.to, me),
    notify(db, body.to, "invite", me, now, body.server, version)
  ]);
  pushSync(context, [body.to]);
  return json({ ok: true });
}

export async function listNotifications({ db, me }) {
  await db.prepare("DELETE FROM notifications WHERE recipient = ?1 AND created < ?2")
    .bind(me, Date.now() - NOTIFICATION_DAYS * DAY).run();
  const { results } = await db.prepare(
    "SELECT n.id, n.kind, n.sender, u.name, n.text, n.server, n.version, n.created, n.read " +
    "FROM notifications n LEFT JOIN users u ON u.uuid = n.sender " +
    `WHERE n.recipient = ?1 AND n.kind IN ${LEGACY_KINDS} ORDER BY n.created DESC LIMIT 50`
  ).bind(me).all();

  return json({
    notifications: results.map(r => ({
      id: r.id, kind: r.kind, fromUuid: r.sender, fromName: r.name, text: r.text,
      server: r.server, version: r.version, created: r.created, read: !!r.read
    }))
  });
}

export async function readNotifications({ db, me }) {
  await db.prepare("UPDATE notifications SET read = 1 WHERE recipient = ?1 AND read = 0").bind(me).run();
  return json({ ok: true });
}

export async function listAdmins({ db }) {
  const { results } = await db.prepare("SELECT uuid, name FROM admins ORDER BY name COLLATE NOCASE").all();
  return json({ admins: results.map(r => ({ uuid: r.uuid, name: r.name })) });
}

export async function addAdmin({ env, db, body, me }) {
  expect(isString(body.uuid, UUID) && isString(body.name, PLAYER_NAME));
  expect(!ownerUuids(env).includes(body.uuid), "Der Besitzer ist sowieso Admin.");
  await db.prepare(
    "INSERT INTO admins (uuid, name, added_by, created) VALUES (?1, ?2, ?3, ?4) " +
    "ON CONFLICT(uuid) DO UPDATE SET name = excluded.name"
  ).bind(body.uuid, body.name, me, Date.now()).run();
  return json({ ok: true });
}

export async function removeAdmin({ db, body }) {
  expect(isString(body.uuid, UUID));
  await db.prepare("DELETE FROM admins WHERE uuid = ?1").bind(body.uuid).run();
  return json({ ok: true });
}

/** Ohne "cape" im Body: eigenen Umhang und Rolle liefern. Mit "cape" (ID oder null): anlegen bzw. ablegen. */
export async function cape(ctx) {
  const { db, body, me } = ctx;
  if (!("cape" in body)) {
    const row = await db.prepare(
      `SELECT i.id FROM capes c JOIN cape_images i ON i.id = c.cape AND ${WEARABLE_BY("c.uuid")} WHERE c.uuid = ?1`
    ).bind(me).first();
    return json({ cape: row?.id ?? null, role: await roleOf(ctx, me) });
  }
  if (body.cape === null) {
    await db.prepare("DELETE FROM capes WHERE uuid = ?1").bind(me).run();
    return json({ ok: true, cape: null });
  }
  expect(isString(body.cape, CAPE_ID), "Ungültiger Umhang");
  const image = await capeImageInfo(db, body.cape);
  expect(image, "Diesen Umhang gibt es nicht mehr.", 404);
  expect(!image.owner || image.owner === me, "Diesen Umhang darf nur sein Besitzer tragen.", 403);
  await db.prepare("INSERT INTO capes (uuid, cape) VALUES (?1, ?2) ON CONFLICT(uuid) DO UPDATE SET cape = excluded.cape")
    .bind(me, body.cape).run();
  return json({ ok: true, cape: body.cape });
}

export async function capeList({ db }) {
  return json(await allCapes(db), 200, { "Cache-Control": "public, max-age=60" });
}

/** Nur noch offizielle Umhänge (Admins). Eigene entstehen über eine Einreichung, die ein Admin prüft (v2). */
export async function uploadCape(ctx) {
  const { db, body, me } = ctx;
  expect(body.global !== false, "Eigene Umhänge reichst du im neuen AxoClient ein.", 410);
  expect(await roleOf(ctx, me), "Umhänge für alle dürfen nur Admins hochladen.", 403);

  const name = cleanText(body.name, 32);
  expect(name, "Gib dem Umhang einen Namen.");
  expect(typeof body.png === "string" && body.png.length > 0, "Es fehlt das Bild.");

  let png;
  try {
    png = base64ToBytes(body.png);
  } catch {
    throw new HttpError(400, "Das Bild ist beschädigt.");
  }
  expect(png.length <= MAX_CAPE_BYTES, "Das Bild ist zu groß (höchstens 1,5 MB).", 413);
  const size = pngSize(png);
  expect(size, "Das ist kein PNG-Bild.");
  expect(size.width >= 64 && size.width <= MAX_CAPE_WIDTH && size.width % 64 === 0 && size.height * 2 === size.width,
    `Ein Umhang muss 64×32 Pixel groß sein oder ein Vielfaches davon (bis ${MAX_CAPE_WIDTH}×${MAX_CAPE_WIDTH / 2}).`);

  const capes = await allCapes(db);

  const id = freeId(slug(name), new Set(capes.map(c => c.id)));
  await db.prepare("INSERT INTO cape_images (id, name, png, uploader, created, owner) VALUES (?1, ?2, ?3, ?4, ?5, ?6)")
    .bind(id, name, png.buffer, me, Date.now(), null).run();
  return json({ ok: true, id, name });
}

/** Eigene Umhänge löscht ihr Besitzer, alle anderen nur Admins. Wer ihn trägt, hat danach keinen mehr. */
export async function deleteCape(ctx) {
  const { db, body, me } = ctx;
  expect(isString(body.id, CAPE_ID), "Ungültiger Umhang");
  const image = await capeImageInfo(db, body.id);
  expect(image, "Diesen Umhang gibt es nicht mehr.", 404);
  if (image.owner !== me)
    expect(await roleOf(ctx, me), "Diesen Umhang dürfen nur Admins löschen.", 403);
  await db.batch([
    db.prepare("DELETE FROM cape_images WHERE id = ?1").bind(body.id),
    db.prepare("DELETE FROM capes WHERE cape = ?1").bind(body.id)
  ]);
  return json({ ok: true });
}

/** Nur Pakete von Personen, mit denen man noch gegenseitig befreundet ist. ?1 ist der Empfänger. */
export const FROM_MUTUAL_FRIEND =
  "EXISTS (SELECT 1 FROM friends f WHERE f.owner = s.sender AND f.friend = ?1) " +
  "AND EXISTS (SELECT 1 FROM friends f WHERE f.owner = ?1 AND f.friend = s.sender)";

export async function sendShare({ db, body, me }) {
  expect(isString(body.to, UUID), "Ungültiger Empfänger");
  expect(body.to !== me, "Du kannst dir nichts selbst schicken.");
  expect(SHARE_KINDS.includes(body.kind), "Unbekannte Art von Paket");
  expect(typeof body.payload === "string" && body.payload.length > 0, "Leeres Paket");
  expect(body.payload.length <= MAX_SHARE_CHARS, "Das Paket ist zu groß zum Verschicken.", 413);
  expect(parseJson(body.payload)?.format === "axoclient-" + body.kind, "Das ist kein gültiges AxoClient-Paket.");
  expect(await areMutualFriends(db, me, body.to),
    "Ihr müsst euch gegenseitig als Freunde hinzugefügt haben, um etwas zu teilen.", 403);

  const now = Date.now();
  await db.prepare("DELETE FROM shares WHERE created < ?1").bind(now - SHARE_DAYS * DAY).run();
  const counts = await db.prepare(
    "SELECT (SELECT COUNT(*) FROM shares WHERE recipient = ?1) AS inbox, " +
    "(SELECT COUNT(*) FROM shares WHERE recipient = ?1 AND sender = ?2) AS pair, " +
    "(SELECT COUNT(*) FROM shares WHERE sender = ?2 AND created > ?3) AS hour"
  ).bind(body.to, me, now - HOUR).first();
  expect(counts.inbox < MAX_INBOX, "Das Postfach deines Freundes ist voll.", 429);
  expect(counts.pair < MAX_PENDING_PER_PAIR,
    "Dein Freund hat noch zu viele ungelesene Pakete von dir. Warte, bis er sie abgeholt hat.", 429);
  expect(counts.hour < MAX_SENDS_PER_HOUR,
    "Du hast in der letzten Stunde zu viel verschickt. Versuche es später noch einmal.", 429);

  const title = cleanText(body.title, 100) || body.kind;
  await db.prepare("INSERT INTO shares (sender, recipient, kind, title, payload, created) VALUES (?1, ?2, ?3, ?4, ?5, ?6)")
    .bind(me, body.to, body.kind, title, body.payload, now).run();
  return json({ ok: true });
}

/** Postfach ohne Inhalt; den holt der Launcher erst, wenn man ein Paket öffnet. */
export async function shareInbox({ db, me }) {
  await db.prepare("DELETE FROM shares WHERE recipient = ?1 AND created < ?2")
    .bind(me, Date.now() - SHARE_DAYS * DAY).run();
  const { results } = await db.prepare(
    "SELECT s.id, s.kind, s.title, s.created, length(s.payload) AS size, u.uuid AS from_uuid, u.name AS from_name " +
    "FROM shares s JOIN users u ON u.uuid = s.sender " +
    `WHERE s.recipient = ?1 AND ${FROM_MUTUAL_FRIEND} ORDER BY s.created DESC LIMIT 100`
  ).bind(me).all();

  return json({
    shares: results.map(r => ({
      id: r.id, kind: r.kind, title: r.title, size: r.size, created: r.created,
      fromUuid: r.from_uuid, fromName: r.from_name
    }))
  });
}

export async function getShare({ db, body, me }) {
  expect(isShareId(body.id));
  const row = await db.prepare(
    `SELECT s.kind, s.payload FROM shares s WHERE s.id = ?2 AND s.recipient = ?1 AND ${FROM_MUTUAL_FRIEND}`
  ).bind(me, body.id).first();
  expect(row, "Dieses Paket gibt es nicht mehr.", 404);
  return json({ kind: row.kind, payload: row.payload });
}

export async function deleteShare({ db, body, me }) {
  expect(isShareId(body.id));
  await db.prepare("DELETE FROM shares WHERE id = ?1 AND recipient = ?2").bind(body.id, me).run();
  return json({ ok: true });
}

export function isShareId(value) {
  return Number.isSafeInteger(value) && value > 0;
}
