// Meldungen, Sperren, Admins und das Protokoll der Admin-Aktionen

import { ownerUuids, roleOf } from "../auth.js";
import { DAY, EVIDENCE_SKEW, MAX_MESSAGE_CHARS, MAX_REPORTS_PER_DAY, UUID } from "../constants.js";
import { json, need } from "../http.js";
import { disconnect } from "../push.js";
import { adminLog, areMutualFriends } from "../shared.js";
import { cleanText, isString, randomHex } from "../util.js";
import { dmChannel } from "./chat.js";
import { verifyMessage } from "./keys.js";
import { abandon, removeAbandoned } from "./names.js";

const REPORT_KINDS = ["name", "chat", "cape", "harassment", "other"];
const MAX_BAN_DAYS = 3650;

const EVIDENCE_COUNT = 20;

/**
 * Belege für eine Chat-Meldung: die letzten Nachrichten zwischen beiden. Verschlüsselte kann der Dienst nicht lesen; der
 * Melder schickt sie entschlüsselt mit, samt Unterschrift des Absenders ({ id, text, ts, kid, sig }). Aufgenommen wird nur,
 * was zu einer Nachricht im Verlauf passt und vom Absender unterschrieben ist. Fälschen kann der Melder so nichts,
 * höchstens weglassen.
 */
async function chatEvidence(db, me, target, provided) {
  const channel = dmChannel(me, target);
  const { results } = await db.prepare(
    "SELECT id, sender, text, body, created FROM messages WHERE channel = ?1 ORDER BY id DESC LIMIT ?2"
  ).bind(channel, EVIDENCE_COUNT).all();
  const byId = new Map((Array.isArray(provided) ? provided : []).slice(0, EVIDENCE_COUNT * 2)
    .filter(entry => entry && Number.isSafeInteger(entry.id)).map(entry => [entry.id, entry]));
  const evidence = [];
  for (const row of results.reverse()) {
    let text = row.text;
    if (row.body) {
      const entry = byId.get(row.id);
      const valid = entry && typeof entry.text === "string" && entry.text.length <= MAX_MESSAGE_CHARS && Number.isSafeInteger(entry.ts)
        && Math.abs(entry.ts - row.created) <= EVIDENCE_SKEW
        && await verifyMessage(db, row.sender, entry.kid, channel, entry.ts, entry.text, entry.sig);
      if (!valid)
        continue;
      text = entry.text;
    }
    evidence.push({ fromTarget: row.sender === target, text, created: row.created });
  }
  return evidence;
}

/** Einen Spieler melden. Bei Nachrichten kommen die letzten aus dem gemeinsamen Verlauf dazu (geprüft, nicht fälschbar). */
export async function v2Report(context) {
  const { db, me, body } = context;
  need(isString(body.uuid, UUID) && REPORT_KINDS.includes(body.kind));
  need(body.uuid !== me, 400, "self");
  need(await db.prepare("SELECT 1 FROM users WHERE uuid = ?1").bind(body.uuid).first(), 404, "unknown_player");
  const now = Date.now();
  const { n } = await db.prepare("SELECT COUNT(*) AS n FROM reports WHERE reporter = ?1 AND created > ?2").bind(me, now - DAY).first();
  need(n < MAX_REPORTS_PER_DAY, 429, "rate_limited");
  const text = cleanText(body.text, 500) || null;
  let evidence = null;
  if (body.kind === "chat" && await areMutualFriends(db, me, body.uuid))
    evidence = JSON.stringify(await chatEvidence(db, me, body.uuid, body.messages));
  // Höchstens eine offene Meldung je Paar; eine neue ersetzt die alte
  await db.batch([
    db.prepare("DELETE FROM reports WHERE reporter = ?1 AND target = ?2").bind(me, body.uuid),
    db.prepare("INSERT INTO reports (id, reporter, target, kind, text, context, created) VALUES (?1, ?2, ?3, ?4, ?5, ?6, ?7)")
      .bind(randomHex(16), me, body.uuid, body.kind, text, evidence, now)
  ]);
  return json({ ok: true });
}

export async function v2Reports({ db }) {
  const { results } = await db.prepare(
    "SELECT r.id, r.reporter, a.name AS reporter_name, r.target, b.name AS target_name, r.kind, r.text, r.context, r.created " +
    "FROM reports r LEFT JOIN users a ON a.uuid = r.reporter LEFT JOIN users b ON b.uuid = r.target ORDER BY r.created LIMIT 200"
  ).all();
  return json(results.map(row => ({
    id: row.id,
    reporter: { uuid: row.reporter, name: row.reporter_name ?? "?" },
    target: { uuid: row.target, name: row.target_name ?? "?" },
    kind: row.kind, text: row.text, messages: row.context ? JSON.parse(row.context) : [], created: row.created
  })));
}

export async function v2CloseReport({ db, me }, id) {
  const report = await db.prepare("SELECT target FROM reports WHERE id = ?1").bind(id).first();
  need(report, 404, "not_found");
  await db.batch([
    db.prepare("DELETE FROM reports WHERE id = ?1").bind(id),
    adminLog(db, me, "report.close", report.target)
  ]);
  return json({ ok: true });
}

export async function v2Bans({ db }) {
  const { results } = await db.prepare("SELECT uuid, name, reason, until, created FROM bans ORDER BY created DESC LIMIT 500").all();
  return json(results);
}

/** Sperren: { reason, days } – ohne days unbefristet. Admins sperrt nur der Besitzer, den Besitzer niemand. */
export async function v2Ban(context, uuid) {
  const { db, me, body } = context;
  need(uuid !== me, 400, "self");
  const role = await roleOf(context, uuid);
  need(role !== "owner", 403, "forbidden");
  need(role !== "admin" || await roleOf(context, me) === "owner", 403, "forbidden");
  const user = await db.prepare("SELECT name FROM users WHERE uuid = ?1").bind(uuid).first();
  need(user, 404, "unknown_player");
  const reason = cleanText(body.reason, 200) || null;
  const days = Number.isSafeInteger(body.days) && body.days > 0 ? Math.min(MAX_BAN_DAYS, body.days) : null;
  const now = Date.now();
  await db.batch([
    db.prepare(
      "INSERT INTO bans (uuid, name, reason, until, actor, created) VALUES (?1, ?2, ?3, ?4, ?5, ?6) " +
      "ON CONFLICT(uuid) DO UPDATE SET reason = excluded.reason, until = excluded.until, actor = excluded.actor, created = excluded.created"
    ).bind(uuid, user.name, reason, days == null ? null : now + days * DAY, me, now),
    db.prepare("DELETE FROM tokens WHERE uuid = ?1").bind(uuid),
    db.prepare("DELETE FROM status WHERE uuid = ?1").bind(uuid),
    db.prepare("DELETE FROM cape_submissions WHERE uuid = ?1").bind(uuid),
    db.prepare("DELETE FROM reports WHERE target = ?1").bind(uuid),
    abandon(db, "uuid = ?1", uuid),
    adminLog(db, me, "ban", uuid, [days == null ? "unbefristet" : days + " Tage", reason].filter(Boolean).join(": "))
  ]);
  context.execution.waitUntil(removeAbandoned(context.env, db));
  disconnect(context, uuid);
  return json({ ok: true });
}

export async function v2Unban({ db, me }, uuid) {
  await db.batch([
    db.prepare("DELETE FROM bans WHERE uuid = ?1").bind(uuid),
    adminLog(db, me, "unban", uuid)
  ]);
  return json({ ok: true });
}

export async function v2AdminLog({ db }) {
  const { results } = await db.prepare(
    "SELECT l.id, l.actor, a.name AS actor_name, l.action, l.target, b.name AS target_name, l.detail, l.created FROM admin_log l " +
    "LEFT JOIN users a ON a.uuid = l.actor LEFT JOIN users b ON b.uuid = l.target ORDER BY l.id DESC LIMIT 200"
  ).all();
  return json(results.map(row => ({
    id: row.id, actor: row.actor_name ?? row.actor, action: row.action, target: row.target_name ?? row.target, detail: row.detail, created: row.created
  })));
}

export async function v2Admins({ db }) {
  const { results } = await db.prepare("SELECT uuid, name FROM admins ORDER BY name COLLATE NOCASE").all();
  return json(results.map(row => ({ uuid: row.uuid, name: row.name })));
}

export async function v2AddAdmin({ env, db, me }, uuid) {
  need(!ownerUuids(env).includes(uuid), 400, "invalid_request", "Der Besitzer ist sowieso Admin.");
  const user = await db.prepare("SELECT name FROM users WHERE uuid = ?1").bind(uuid).first();
  need(user, 404, "unknown_player");
  await db.batch([
    db.prepare(
      "INSERT INTO admins (uuid, name, added_by, created) VALUES (?1, ?2, ?3, ?4) " +
      "ON CONFLICT(uuid) DO UPDATE SET name = excluded.name"
    ).bind(uuid, user.name, me, Date.now()),
    adminLog(db, me, "admin.add", uuid)
  ]);
  return json({ ok: true });
}

export async function v2RemoveAdmin({ db, me }, uuid) {
  await db.batch([
    db.prepare("DELETE FROM admins WHERE uuid = ?1").bind(uuid),
    adminLog(db, me, "admin.remove", uuid)
  ]);
  return json({ ok: true });
}
