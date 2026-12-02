// Postfach: Instanzen (als Rezept), Mods, Server und Einladungen. Der Dienst prüft nur Größe und Format, den Inhalt der Empfänger.
// Instanzen, Mods und Server kommen Ende-zu-Ende verschlüsselt ("envelope"), lesbar nur für die Geräte der Empfänger und
// des Absenders. Einladungen bleiben lesbar: ihre Adresse steht auch in der Benachrichtigung (alte Launcher brauchen sie).

import { DAY, HOUR, MAX_INBOX, MAX_PENDING_PER_PAIR, MAX_SEALED_CHARS, MAX_SEALED_KEYS, MAX_SHARE_CHARS, SERVER_ADDRESS, UUID,
  V2_INBOX_DAYS, V2_INBOX_KINDS, V2_MAX_RECIPIENTS, V2_MAX_SENDS_PER_HOUR } from "../constants.js";
import { json, need } from "../http.js";
import { pushSync } from "../push.js";
import { notify } from "../shared.js";
import { cleanText, isString, parseJson, randomHex } from "../util.js";
import { sealedText } from "./sealed.js";

/** Gültige Empfänger aus einer Liste: gegenseitig befreundet, nicht blockiert, samt Füllstand des Postfachs – in einer Abfrage. */
export async function friendsAmong(db, me, uuids) {
  const placeholders = uuids.map((_, i) => "?" + (i + 3)).join(",");
  const { results } = await db.prepare(
    "SELECT f.friend AS uuid, " +
    "EXISTS (SELECT 1 FROM blocks b WHERE (b.owner = f.friend AND b.blocked = ?1) OR (b.owner = ?1 AND b.blocked = f.friend)) AS blocked, " +
    "(SELECT COUNT(*) FROM inbox i WHERE i.recipient = f.friend AND i.expires > ?2) AS inbox, " +
    "(SELECT COUNT(*) FROM inbox i WHERE i.recipient = f.friend AND i.sender = ?1 AND i.kind != 'invite' AND i.expires > ?2) AS pair " +
    "FROM friends f JOIN friends g ON g.owner = f.friend AND g.friend = f.owner " +
    `WHERE f.owner = ?1 AND f.friend IN (${placeholders})`
  ).bind(me, Date.now(), ...uuids).all();
  return results;
}

export function recipientsOf(value, me, max) {
  const recipients = Array.isArray(value) ? [...new Set(value.filter(uuid => isString(uuid, UUID) && uuid !== me))] : [];
  need(recipients.length > 0 && recipients.length <= max);
  return recipients;
}

export async function v2InboxSend(context) {
  const { db, body, me } = context;
  need(V2_INBOX_KINDS.includes(body.kind));
  const invite = body.kind === "invite";
  let stored;
  let payload = {};
  if (invite) {
    need(typeof body.payload === "string" && body.payload.length > 0);
    need(body.payload.length <= MAX_SHARE_CHARS, 413, "too_large");
    payload = parseJson(body.payload);
    need(payload, 400, "invalid_request");
    stored = body.payload;
  } else {
    stored = sealedText(body.envelope, MAX_SEALED_CHARS, "too_large", MAX_SEALED_KEYS);
  }
  const recipients = recipientsOf(body.recipients, me, V2_MAX_RECIPIENTS);
  const known = await friendsAmong(db, me, recipients);
  need(known.length === recipients.length, 403, "not_mutual");
  need(!known.some(row => row.blocked), 403, "blocked");
  need(!known.some(row => row.inbox >= MAX_INBOX), 429, "inbox_full");
  need(body.kind === "invite" || !known.some(row => row.pair >= MAX_PENDING_PER_PAIR), 429, "too_many_pending");

  const now = Date.now();
  const { hour } = await db.prepare("SELECT COUNT(*) AS hour FROM inbox WHERE sender = ?1 AND created > ?2")
    .bind(me, now - HOUR).first();
  need(hour + recipients.length <= V2_MAX_SENDS_PER_HOUR, 429, "rate_limited");

  const title = cleanText(body.title, 100) || body.kind;
  const address = invite && isString(payload.address, SERVER_ADDRESS) ? payload.address : null;
  const minecraft = invite && typeof payload.minecraft === "string" ? payload.minecraft.slice(0, 64) : null;
  const statements = [];
  for (const to of recipients) {
    // Eine neue Einladung ersetzt die vorige an dieselbe Person
    if (invite)
      statements.push(...withdrawStatements(db, me, to));
    const id = randomHex(16);
    statements.push(db.prepare(
      "INSERT INTO inbox (id, sender, recipient, kind, title, payload, sealed, created, expires) VALUES (?1, ?2, ?3, ?4, ?5, ?6, ?7, ?8, ?9)"
    ).bind(id, me, to, body.kind, title, stored, invite ? null : 1, now, now + V2_INBOX_DAYS * DAY));
    // Einladungen als "invite" (sehen auch alte Launcher), alles andere als "inbox"
    statements.push(invite
      ? notify(db, to, "invite", me, now, address, minecraft)
      : notify(db, to, "inbox", me, now, null, null, { title, kind: body.kind }));
  }
  await db.batch(statements);
  pushSync(context, recipients);
  return json({ ok: true });
}

export async function v2InboxGet({ db, me }, id) {
  const row = await db.prepare(
    "SELECT i.id, i.kind, i.title, i.payload, i.sealed, i.created, i.expires, u.uuid, u.name FROM inbox i " +
    "JOIN users u ON u.uuid = i.sender WHERE i.id = ?1 AND i.recipient = ?2 AND i.expires > ?3"
  ).bind(id, me, Date.now()).first();
  need(row, 404, "not_found");
  return json({
    id: row.id, kind: row.kind, title: row.title, created: row.created, expires: row.expires,
    // Verschlüsselt als "envelope", ältere und Einladungen als "payload"
    payload: row.sealed ? null : row.payload, envelope: row.sealed ? parseJson(row.payload) : null,
    sender: { uuid: row.uuid, name: row.name }
  });
}

export async function v2InboxDelete({ db, me }, id) {
  await db.prepare("DELETE FROM inbox WHERE id = ?1 AND recipient = ?2").bind(id, me).run();
  return json({ ok: true });
}

function withdrawStatements(db, me, uuid) {
  return [
    db.prepare("DELETE FROM inbox WHERE sender = ?1 AND recipient = ?2 AND kind = 'invite'").bind(me, uuid),
    db.prepare("DELETE FROM notifications WHERE sender = ?1 AND recipient = ?2 AND kind = 'invite'").bind(me, uuid)
  ];
}

/** Eigene Einladung an einen Freund zurückziehen (Postfach-Eintrag und Benachrichtigung). */
export async function v2InviteWithdraw(context, uuid) {
  await context.db.batch(withdrawStatements(context.db, context.me, uuid));
  pushSync(context, [uuid]);
  return json({ ok: true });
}
