// Abgleich und Status. Ein Aufruf liefert alles: wer bin ich, Freunde mit Status, Benachrichtigungen, Postfach, Gruppe,
// ungelesene Nachrichten und geteilte Instanzen. Als POST meldet er den eigenen Status gleich mit.

import { DAY, DEFAULT_TTL, MAX_TTL, MIN_TTL, NOTIFICATION_DAYS, ONLINE_MILLIS, SERVER_ADDRESS, V2_PRESENCE } from "../constants.js";
import { json, need } from "../http.js";
import { push, reachableFriends } from "../push.js";
import { sessionStatements } from "../shared.js";
import { isString, parseJson } from "../util.js";
import { meOf } from "./account.js";
import { unreadChats } from "./chat.js";
import { packsOf } from "./packs.js";
import { partyOf } from "./party.js";

export async function v2Sync(context) {
  const { db, me, body } = context;
  const now = Date.now();
  if (body.status && typeof body.status === "object")
    await saveStatus(context, body.status);
  const [friends, notifications, inbox] = await db.batch([
    db.prepare(
      "SELECT u.uuid, u.name, u.last_seen, s.server, s.updated, s.state, s.since, s.ttl, " +
      "(SELECT f.created FROM friends f WHERE f.owner = ?1 AND f.friend = u.uuid) AS outgoing, " +
      "(SELECT f.created FROM friends f WHERE f.owner = u.uuid AND f.friend = ?1) AS incoming " +
      "FROM users u LEFT JOIN status s ON s.uuid = u.uuid " +
      "WHERE u.uuid IN (SELECT friend FROM friends WHERE owner = ?1 UNION SELECT owner FROM friends WHERE friend = ?1) " +
      "AND NOT EXISTS (SELECT 1 FROM blocks b WHERE b.owner = ?1 AND b.blocked = u.uuid) " +
      "ORDER BY u.name COLLATE NOCASE"
    ).bind(me),
    db.prepare(
      "SELECT n.id, n.kind, n.sender, u.name, n.server, n.version, n.data, n.created, n.read " +
      "FROM notifications n LEFT JOIN users u ON u.uuid = n.sender " +
      "WHERE n.recipient = ?1 AND n.created > ?2 AND n.kind != 'friend-online' ORDER BY n.created DESC, n.id DESC LIMIT 50"
    ).bind(me, now - NOTIFICATION_DAYS * DAY),
    db.prepare(
      "SELECT i.id, i.kind, i.title, i.created, i.expires, u.uuid, u.name FROM inbox i JOIN users u ON u.uuid = i.sender " +
      "WHERE i.recipient = ?1 AND i.expires > ?2 " +
      "AND EXISTS (SELECT 1 FROM friends f WHERE f.owner = i.sender AND f.friend = ?1) " +
      "AND EXISTS (SELECT 1 FROM friends f WHERE f.owner = ?1 AND f.friend = i.sender) " +
      "ORDER BY i.created DESC LIMIT 100"
    ).bind(me, now)
  ]);
  const party = await partyOf(db, me);

  return json({
    me: await meOf(context),
    friends: friends.results.map(row => v2Friend(row, now)),
    notifications: notifications.results.map(v2Notification),
    inbox: inbox.results.map(row => ({
      id: row.id, sender: { uuid: row.uuid, name: row.name }, kind: row.kind, title: row.title, created: row.created, expires: row.expires
    })),
    party,
    unread: await unreadChats(db, me, party?.id ?? null),
    packs: await packsOf(db, me)
  });
}

/** Status sehen nur gegenseitige Freunde. Alte Launcher melden sich nur im Spiel (ohne "state"). */
export function v2Friend(row, now) {
  const mutual = row.outgoing != null && row.incoming != null;
  const relation = mutual ? "friends" : row.outgoing != null ? "pending" : "incoming";
  let state = "offline";
  if (mutual) {
    const fresh = row.updated + (row.ttl ?? DEFAULT_TTL) > now;
    if (fresh && row.state)
      state = row.state;
    else if (fresh && row.updated != null)
      state = "ingame";
    else if (row.last_seen > now - ONLINE_MILLIS && row.state !== "offline")
      state = "launcher";
  }
  return {
    uuid: row.uuid,
    name: row.name,
    relation,
    state,
    since: state === "offline" ? null : row.since ?? null,
    join: state === "ingame" ? row.server ?? null : null
  };
}

/** Benachrichtigung in v2-Form; alte Arten werden umbenannt, Daten kommen aus den Spalten. */
export function v2Notification(row) {
  const from = row.sender ? { uuid: row.sender, name: row.name ?? "?" } : {};
  const extra = parseJson(row.data) ?? {};
  const base = { id: String(row.id), created: row.created, read: !!row.read };
  switch (row.kind) {
    case "friend-request":
      return { ...base, kind: "friendRequest", data: { ...from } };
    case "friend-accepted":
      return { ...base, kind: "friendAccepted", data: { ...from } };
    case "invite":
      return { ...base, kind: "invite", data: { ...from, ...extra, address: row.server, minecraft: row.version } };
    default:
      return { ...base, kind: row.kind, data: { ...from, ...extra } };
  }
}

export async function v2Status(context) {
  await saveStatus(context, context.body);
  return json({ ok: true });
}

/** ttl (Sekunden): so lange gilt der Status ohne neue Meldung. Über 150 s gibt nur ein Launcher mit Push-Kanal an. */
async function saveStatus(context, status) {
  const { db, me } = context;
  need(V2_PRESENCE.includes(status.state));
  const join = status.state === "ingame" && isString(status.join, SERVER_ADDRESS) ? status.join : null;
  const since = Number.isSafeInteger(status.since) && status.state !== "offline" ? status.since : null;
  const ttl = Number.isSafeInteger(status.ttl) ? Math.min(MAX_TTL, Math.max(MIN_TTL, status.ttl * 1000)) : DEFAULT_TTL;
  const now = Date.now();
  const before = await db.prepare("SELECT server, state, since, updated, ttl FROM status WHERE uuid = ?1").bind(me).first();
  const beforeFresh = before != null && before.updated + (before.ttl ?? DEFAULT_TTL) > now;

  const statements = [db.prepare(
    "INSERT INTO status (uuid, server, version, instance, updated, state, since, ttl) VALUES (?1, ?2, NULL, NULL, ?3, ?4, ?5, ?6) " +
    "ON CONFLICT(uuid) DO UPDATE SET server = excluded.server, version = NULL, instance = NULL, " +
    "updated = excluded.updated, state = excluded.state, since = excluded.since, ttl = excluded.ttl"
  ).bind(me, join, now, status.state, since, ttl)];
  // Spielsitzungen, damit Freundesprofile die gemeinsame Spielzeit kennen. Beim Wechsel endet die alte Sitzung genau jetzt.
  if (beforeFresh && before.state === "ingame" && (status.state !== "ingame" || before.server !== join))
    statements.push(db.prepare(
      "UPDATE sessions SET ended = ?1 WHERE id = (SELECT id FROM sessions WHERE uuid = ?2 AND server IS ?3 AND ended > ?4 ORDER BY ended DESC LIMIT 1)"
    ).bind(now, me, before.server, now - Math.max(ttl, before.ttl ?? DEFAULT_TTL)));
  if (status.state === "ingame")
    statements.push(...await sessionStatements(db, me, join, null, now, ttl));
  await db.batch(statements);

  const visible = beforeFresh ? before.state : "offline";
  const beforeJoin = beforeFresh ? before.server : null;
  if (visible !== status.state || beforeJoin !== join)
    push(context, await reachableFriends(db, me), { type: "presence", friend: { uuid: me, state: status.state, since, join } });
}
