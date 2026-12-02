// Nachrichten zwischen Freunden ("dm:<uuid>:<uuid>", UUIDs sortiert) und in der Gruppe ("party:<id>").
// Aufbewahrt werden sie MESSAGE_DAYS Tage.
//
// Ende-zu-Ende verschlüsselt: der Launcher schickt einen "envelope" (siehe envelopeOf), der Dienst speichert und verteilt
// ihn nur. Ältere Nachrichten aus der Zeit davor stehen noch als "text" da, bis sie nach 30 Tagen gelöscht werden.

import { BASE64, DAY, KEY_ID, MAX_ENVELOPE_CHARS, MAX_ENVELOPE_KEYS, MAX_KEY_CHARS, MAX_MESSAGES_PER_MINUTE, MESSAGE_DAYS, MESSAGE_PAGE,
  MINUTE } from "../constants.js";
import { json, need } from "../http.js";
import { push } from "../push.js";
import { areMutualFriends, isBlockedEitherWay } from "../shared.js";
import { isString, parseJson } from "../util.js";
import { partyIdOf, partyMembers } from "./party.js";

export function dmChannel(a, b) {
  return a < b ? `dm:${a}:${b}` : `dm:${b}:${a}`;
}

const isBase64 = (value, max) => isString(value, BASE64) && value.length <= max;

/**
 * Prüft nur die Form, nicht den Inhalt (den kennt der Dienst nicht):
 * { v: 1, e: Einmal-Schlüssel, n: Nonce, c: Inhalt (AES-256-GCM), k: [{ id: Geräteschlüssel, n, w: Inhaltsschlüssel }] }
 */
function envelopeOf(value) {
  need(value && typeof value === "object" && !Array.isArray(value), 400, "encryption_required");
  const { v, e, n, c, k } = value;
  need(v === 1 && isBase64(e, MAX_KEY_CHARS) && isBase64(n, 24) && isBase64(c, MAX_ENVELOPE_CHARS)
    && Array.isArray(k) && k.length > 0 && k.length <= MAX_ENVELOPE_KEYS
    && k.every(entry => entry && isString(entry.id, KEY_ID) && isBase64(entry.n, 24) && isBase64(entry.w, 96)));
  const text = JSON.stringify({ v, e, n, c, k: k.map(entry => ({ id: entry.id, n: entry.n, w: entry.w })) });
  need(text.length <= MAX_ENVELOPE_CHARS, 413, "message_too_long");
  return text;
}

function view(row) {
  return {
    id: row.id, sender: row.sender, name: row.name ?? "?", created: row.created,
    envelope: row.body ? parseJson(row.body) : null,
    // Nur Nachrichten von vor der Verschlüsselung haben noch Klartext
    text: row.body ? null : row.text
  };
}

async function page(db, channel, before) {
  const { results } = await db.prepare(
    "SELECT m.id, m.sender, u.name, m.text, m.body, m.created FROM messages m LEFT JOIN users u ON u.uuid = m.sender " +
    "WHERE m.channel = ?1 AND m.id < ?2 AND m.created > ?3 ORDER BY m.id DESC LIMIT ?4"
  ).bind(channel, before, Date.now() - MESSAGE_DAYS * DAY, MESSAGE_PAGE).all();
  return { messages: results.reverse().map(view), more: results.length === MESSAGE_PAGE };
}

function beforeOf(url) {
  const before = Number(url.searchParams.get("before"));
  return Number.isSafeInteger(before) && before > 0 ? before : Number.MAX_SAFE_INTEGER;
}

async function save(db, me, channel, body) {
  const now = Date.now();
  const { n } = await db.prepare("SELECT COUNT(*) AS n FROM messages WHERE sender = ?1 AND created > ?2").bind(me, now - MINUTE).first();
  need(n < MAX_MESSAGES_PER_MINUTE, 429, "rate_limited");
  const row = await db.prepare(
    "INSERT INTO messages (channel, sender, text, body, created) VALUES (?1, ?2, '', ?3, ?4) RETURNING id, sender, text, body, created"
  ).bind(channel, me, body, now).first();
  await markRead(db, me, channel, row.id);
  const { name } = await db.prepare("SELECT name FROM users WHERE uuid = ?1").bind(me).first();
  return view({ ...row, name });
}

async function markRead(db, me, channel, id) {
  await db.prepare(
    "INSERT INTO chat_reads (uuid, channel, last_id) VALUES (?1, ?2, ?3) " +
    "ON CONFLICT(uuid, channel) DO UPDATE SET last_id = MAX(last_id, excluded.last_id)"
  ).bind(me, channel, id).run();
}

async function readUpTo(db, me, channel) {
  const last = await db.prepare("SELECT MAX(id) AS id FROM messages WHERE channel = ?1").bind(channel).first();
  if (last?.id != null)
    await markRead(db, me, channel, last.id);
  return json({ ok: true });
}

/** Ungelesene Nachrichten: je Freund eine Zahl, dazu die Gruppe. */
export async function unreadChats(db, me, party) {
  const { results } = await db.prepare(
    "SELECT f.friend AS uuid, COUNT(m.id) AS n FROM friends f " +
    "JOIN friends g ON g.owner = f.friend AND g.friend = f.owner " +
    "JOIN messages m ON m.channel = CASE WHEN f.owner < f.friend THEN 'dm:' || f.owner || ':' || f.friend ELSE 'dm:' || f.friend || ':' || f.owner END " +
    "AND m.sender = f.friend AND m.created > ?2 " +
    "AND m.id > COALESCE((SELECT last_id FROM chat_reads r WHERE r.uuid = ?1 AND r.channel = m.channel), 0) " +
    "WHERE f.owner = ?1 GROUP BY f.friend"
  ).bind(me, Date.now() - MESSAGE_DAYS * DAY).all();
  const group = party == null ? null : await db.prepare(
    "SELECT COUNT(*) AS n FROM messages m WHERE m.channel = ?2 AND m.sender != ?1 " +
    "AND m.created >= (SELECT joined FROM party_members WHERE uuid = ?1) " +
    "AND m.id > COALESCE((SELECT last_id FROM chat_reads r WHERE r.uuid = ?1 AND r.channel = m.channel), 0)"
  ).bind(me, "party:" + party).first();
  return { friends: Object.fromEntries(results.map(row => [row.uuid, row.n])), party: group?.n ?? 0 };
}

// ---------- Freunde ----------

async function requireFriend({ db, me }, uuid) {
  need(await areMutualFriends(db, me, uuid), 403, "not_mutual");
  need(!await isBlockedEitherWay(db, me, uuid), 403, "blocked");
}

export async function v2Chat(context, uuid) {
  await requireFriend(context, uuid);
  return json(await page(context.db, dmChannel(context.me, uuid), beforeOf(context.url)));
}

export async function v2ChatSend(context, uuid) {
  const { db, me, body } = context;
  const envelope = envelopeOf(body.envelope);
  await requireFriend(context, uuid);
  const message = await save(db, me, dmChannel(me, uuid), envelope);
  // Auch die eigenen anderen Geräte sehen die Nachricht sofort
  push(context, [uuid], { type: "chat", friend: me, message });
  push(context, [me], { type: "chat", friend: uuid, message });
  return json(message);
}

export async function v2ChatRead({ db, me }, uuid) {
  return readUpTo(db, me, dmChannel(me, uuid));
}

// ---------- Gruppe ----------

async function partyChannel({ db, me }) {
  const party = await partyIdOf(db, me);
  need(party, 404, "no_party");
  return { party, channel: "party:" + party };
}

export async function v2PartyChat(context) {
  const { channel } = await partyChannel(context);
  const { joined } = await context.db.prepare("SELECT joined FROM party_members WHERE uuid = ?1").bind(context.me).first();
  const result = await page(context.db, channel, beforeOf(context.url));
  // Was vor dem eigenen Beitritt geschrieben wurde, bleibt unter den damaligen Mitgliedern
  return json({ ...result, messages: result.messages.filter(message => message.created >= joined) });
}

export async function v2PartyChatSend(context) {
  const { db, me, body } = context;
  const envelope = envelopeOf(body.envelope);
  const { party, channel } = await partyChannel(context);
  const message = await save(db, me, channel, envelope);
  await db.prepare("UPDATE parties SET updated = ?1 WHERE id = ?2").bind(message.created, party).run();
  push(context, (await partyMembers(db, party)).map(member => member.uuid), { type: "chat", party, message });
  return json(message);
}

export async function v2PartyChatRead(context) {
  const { channel } = await partyChannel(context);
  return readUpTo(context.db, context.me, channel);
}
