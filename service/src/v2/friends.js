// Freunde, Blockliste und Freundesprofil

import { MAX_FRIENDS, PLAYER_NAME, UUID } from "../constants.js";
import { json, need } from "../http.js";
import { pushSync } from "../push.js";
import { friendsSince, isBlockedEitherWay, notify, sharedPlaytime, unfriendStatements, userByName } from "../shared.js";
import { isString } from "../util.js";

/**
 * { uuid } oder { name }. Der Launcher löst Namen vorher bei Mojang auf und schickt die UUID: so landet eine Anfrage auch
 * nach Umbenennungen bei der richtigen Person.
 */
export async function v2Request(context) {
  const { db, body, me } = context;
  let user;
  if (isString(body.uuid, UUID))
    user = await db.prepare("SELECT uuid, name FROM users WHERE uuid = ?1").bind(body.uuid).first();
  else {
    const name = typeof body.name === "string" ? body.name.trim() : "";
    need(PLAYER_NAME.test(name), 400, "invalid_request");
    user = await userByName(db, name);
  }
  need(user, 404, "unknown_player");
  need(user.uuid !== me, 400, "self");
  need(!await isBlockedEitherWay(db, me, user.uuid), 403, "blocked");

  const row = await db.prepare(
    "SELECT (SELECT 1 FROM friends WHERE owner = ?1 AND friend = ?2) AS outgoing, " +
    "(SELECT 1 FROM friends WHERE owner = ?2 AND friend = ?1) AS incoming"
  ).bind(me, user.uuid).first();
  need(!(row.outgoing && row.incoming), 409, "already_friends");
  need(!row.outgoing, 409, "already_requested");
  const { n } = await db.prepare("SELECT COUNT(*) AS n FROM friends WHERE owner = ?1").bind(me).first();
  need(n < MAX_FRIENDS, 429, "too_many_friends");

  // Hat die Gegenseite schon angefragt, ist das eine Annahme
  await db.batch(friendStatements(db, me, user.uuid, !!row.incoming));
  pushSync(context, [user.uuid]);
  return json({ ok: true, uuid: user.uuid, name: user.name, relation: row.incoming ? "friends" : "pending" });
}

export async function v2Accept(context, uuid) {
  const { db, me } = context;
  const row = await db.prepare(
    "SELECT (SELECT 1 FROM friends WHERE owner = ?1 AND friend = ?2) AS outgoing, " +
    "(SELECT 1 FROM friends WHERE owner = ?2 AND friend = ?1) AS incoming"
  ).bind(me, uuid).first();
  need(row.incoming, 404, "not_found");
  need(!await isBlockedEitherWay(db, me, uuid), 403, "blocked");
  if (!row.outgoing) {
    await db.batch(friendStatements(db, me, uuid, true));
    pushSync(context, [uuid]);
  }
  return json({ ok: true });
}

function friendStatements(db, me, uuid, accepted) {
  const now = Date.now();
  return [
    db.prepare("INSERT OR IGNORE INTO friends (owner, friend, created) VALUES (?1, ?2, ?3)").bind(me, uuid, now),
    db.prepare(
      "DELETE FROM notifications WHERE kind = 'friend-request' " +
      "AND ((recipient = ?1 AND sender = ?2) OR (recipient = ?2 AND sender = ?1))"
    ).bind(uuid, me),
    notify(db, uuid, accepted ? "friend-accepted" : "friend-request", me, now)
  ];
}

export async function v2Decline(context, uuid) {
  return v2Unfriend(context, uuid);
}

export async function v2Unfriend(context, uuid) {
  await context.db.batch(unfriendStatements(context.db, context.me, uuid));
  pushSync(context, [uuid]);
  return json({ ok: true });
}

/** Seit wann befreundet und wie lange zusammen gespielt – nur gemeinsame Zeit, nie die Spielzeit des anderen allein. */
export async function v2FriendProfile({ db, me }, uuid) {
  const since = await friendsSince(db, me, uuid);
  need(since != null, 403, "not_mutual");
  return json({ since, ...await sharedPlaytime(db, me, uuid) });
}

/** Eigene Blockliste, neueste zuerst. Der Name kommt aus users (fehlt er, ist der Spieler unbekannt). */
export async function v2Blocks({ db, me }) {
  const { results } = await db.prepare(
    "SELECT b.blocked AS uuid, u.name, b.created FROM blocks b LEFT JOIN users u ON u.uuid = b.blocked " +
    "WHERE b.owner = ?1 ORDER BY b.created DESC LIMIT 500"
  ).bind(me).all();
  return json({ blocks: results.map(row => ({ uuid: row.uuid, name: row.name ?? "?", created: row.created })) });
}

/** Blockieren beendet die Freundschaft und räumt Anfragen, Pakete und Nachrichten zwischen beiden weg. */
export async function v2Block(context, uuid) {
  const { db, me } = context;
  need(uuid !== me, 400, "self");
  await db.batch([
    db.prepare("INSERT OR IGNORE INTO blocks (owner, blocked, created) VALUES (?1, ?2, ?3)").bind(me, uuid, Date.now()),
    ...unfriendStatements(db, me, uuid),
    db.prepare("DELETE FROM inbox WHERE (sender = ?1 AND recipient = ?2) OR (sender = ?2 AND recipient = ?1)").bind(me, uuid)
  ]);
  pushSync(context, [uuid]);
  return json({ ok: true });
}

export async function v2Unblock({ db, me }, uuid) {
  await db.prepare("DELETE FROM blocks WHERE owner = ?1 AND blocked = ?2").bind(me, uuid).run();
  return json({ ok: true });
}

export async function v2ReadNotifications({ db, me }) {
  await db.prepare("UPDATE notifications SET read = 1 WHERE recipient = ?1 AND read = 0").bind(me).run();
  return json({ ok: true });
}
