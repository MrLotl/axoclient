// Geteilte Instanzen: der Besitzer (Host) hinterlegt ein Rezept (nur IDs von Modrinth/CurseForge), Freunde abonnieren es.
// Alle teilen sich denselben Stand; er ändert sich nur, wenn der Host eine neue Fassung veröffentlicht.
// Das Rezept ist Ende-zu-Ende verschlüsselt ("envelope") für die Geräte des Hosts und der Mitglieder. Lädt der Host
// jemanden ein, schickt er die aktuelle Fassung neu verschlüsselt mit (ohne neue Fassungsnummer).

import { MAX_PACK_MEMBERS, MAX_PACKS_PER_OWNER, MAX_SEALED_CHARS, MAX_SEALED_KEYS, V2_MAX_RECIPIENTS } from "../constants.js";
import { json, need } from "../http.js";
import { pushSync } from "../push.js";
import { notify } from "../shared.js";
import { cleanText, parseJson, randomHex } from "../util.js";
import { friendsAmong, recipientsOf } from "./inbox.js";
import { sealedText } from "./sealed.js";

/** Eigene und abonnierte Instanzen ohne Rezept; beim Host mit dem Stand der Abonnenten. */
export async function packsOf(db, me) {
  const { results } = await db.prepare(
    "SELECT p.id, p.owner, u.name AS owner_name, p.name, p.revision, p.note, p.updated, m.state, m.revision AS installed " +
    "FROM packs p JOIN users u ON u.uuid = p.owner LEFT JOIN pack_members m ON m.pack = p.id AND m.uuid = ?1 " +
    "WHERE p.owner = ?1 OR m.uuid = ?1 ORDER BY p.name COLLATE NOCASE LIMIT 100"
  ).bind(me).all();
  if (results.length === 0)
    return [];
  const members = results.some(row => row.owner === me) ? (await db.prepare(
    "SELECT m.pack, m.uuid, u.name, m.state, m.revision FROM pack_members m JOIN packs p ON p.id = m.pack JOIN users u ON u.uuid = m.uuid " +
    "WHERE p.owner = ?1 ORDER BY u.name COLLATE NOCASE"
  ).bind(me).all()).results : [];
  return results.map(row => ({
    id: row.id,
    owner: { uuid: row.owner, name: row.owner_name },
    name: row.name,
    revision: row.revision,
    note: row.note,
    updated: row.updated,
    role: row.owner === me ? "owner" : row.state,
    installed: row.installed ?? 0,
    members: members.filter(member => member.pack === row.id)
      .map(member => ({ uuid: member.uuid, name: member.name, state: member.state, revision: member.revision }))
  }));
}

export async function v2Packs({ db, me }) {
  return json({ packs: await packsOf(db, me) });
}

function payloadOf(body) {
  return sealedText(body.envelope, MAX_SEALED_CHARS, "too_large", MAX_SEALED_KEYS);
}

async function ownPack({ db, me }, id) {
  const pack = await db.prepare("SELECT id, name, revision FROM packs WHERE id = ?1 AND owner = ?2").bind(id, me).first();
  need(pack, 404, "not_found");
  return pack;
}

async function memberIds(db, id) {
  const { results } = await db.prepare("SELECT uuid FROM pack_members WHERE pack = ?1").bind(id).all();
  return results.map(row => row.uuid);
}

function forget(db, id, uuid) {
  return db.prepare("DELETE FROM notifications WHERE recipient = ?1 AND kind IN ('packInvite', 'packUpdate') AND json_extract(data, '$.pack') = ?2")
    .bind(uuid, id);
}

export async function v2CreatePack({ db, me, body }) {
  const payload = payloadOf(body);
  const name = cleanText(body.name, 60);
  need(name);
  const { n } = await db.prepare("SELECT COUNT(*) AS n FROM packs WHERE owner = ?1").bind(me).first();
  need(n < MAX_PACKS_PER_OWNER, 429, "too_many_packs");
  const id = randomHex(16);
  const now = Date.now();
  await db.prepare("INSERT INTO packs (id, owner, name, revision, note, payload, sealed, created, updated) VALUES (?1, ?2, ?3, 1, NULL, ?4, 1, ?5, ?5)")
    .bind(id, me, name, payload, now).run();
  return json({ id, revision: 1 });
}

/** Neue Fassung veröffentlichen. Abonnenten bekommen Bescheid und übernehmen sie in ihrem Launcher. */
export async function v2UpdatePack(context, id) {
  const { db, me, body } = context;
  const pack = await ownPack(context, id);
  const payload = payloadOf(body);
  const name = cleanText(body.name, 60) || pack.name;
  const note = cleanText(body.note, 300) || null;
  const now = Date.now();
  const row = await db.prepare(
    "UPDATE packs SET name = ?1, note = ?2, payload = ?3, sealed = 1, updated = ?4, revision = revision + 1 WHERE id = ?5 RETURNING revision"
  ).bind(name, note, payload, now, id).first();
  const { results } = await db.prepare("SELECT uuid FROM pack_members WHERE pack = ?1 AND state = 'subscribed'").bind(id).all();
  const statements = results.flatMap(({ uuid }) => [
    forget(db, id, uuid),
    notify(db, uuid, "packUpdate", me, now, null, null, { pack: id, title: name, revision: row.revision })
  ]);
  if (statements.length > 0)
    await db.batch(statements);
  pushSync(context, await memberIds(db, id));
  return json({ id, revision: row.revision });
}

/** Abonnenten behalten ihre Instanz, bekommen aber keine Änderungen mehr. */
export async function v2DeletePack(context, id) {
  const { db } = context;
  await ownPack(context, id);
  const members = await memberIds(db, id);
  await db.batch([
    db.prepare("DELETE FROM packs WHERE id = ?1").bind(id),
    db.prepare("DELETE FROM pack_members WHERE pack = ?1").bind(id),
    ...members.map(uuid => forget(db, id, uuid))
  ]);
  pushSync(context, members);
  return json({ ok: true });
}

export async function v2InvitePack(context, id) {
  const { db, me, body } = context;
  const pack = await ownPack(context, id);
  const recipients = recipientsOf(body.recipients, me, V2_MAX_RECIPIENTS);
  const known = await friendsAmong(db, me, recipients);
  need(known.length === recipients.length, 403, "not_mutual");
  need(!known.some(row => row.blocked), 403, "blocked");
  const existing = new Set(await memberIds(db, id));
  const added = recipients.filter(uuid => !existing.has(uuid));
  need(existing.size + added.length <= MAX_PACK_MEMBERS, 429, "too_many_members");
  const now = Date.now();
  // Die aktuelle Fassung, neu verschlüsselt auch für die Eingeladenen
  if (body.envelope !== undefined)
    await db.prepare("UPDATE packs SET payload = ?1, sealed = 1 WHERE id = ?2").bind(payloadOf(body), id).run();
  if (added.length > 0)
    await db.batch(added.flatMap(uuid => [
      db.prepare("INSERT OR IGNORE INTO pack_members (pack, uuid, state, joined) VALUES (?1, ?2, 'invited', ?3)").bind(id, uuid, now),
      notify(db, uuid, "packInvite", me, now, null, null, { pack: id, title: pack.name })
    ]));
  pushSync(context, added);
  return json({ ok: true });
}

/** Der Host entfernt jemanden, oder man beendet das eigene Abo. */
export async function v2RemovePackMember(context, id, uuid) {
  const { db, me } = context;
  const pack = await db.prepare("SELECT owner FROM packs WHERE id = ?1").bind(id).first();
  need(pack, 404, "not_found");
  need(uuid === me || pack.owner === me, 403, "forbidden");
  await db.batch([
    db.prepare("DELETE FROM pack_members WHERE pack = ?1 AND uuid = ?2").bind(id, uuid),
    forget(db, id, uuid)
  ]);
  pushSync(context, [uuid, pack.owner]);
  return json({ ok: true });
}

/** Rezept der aktuellen Fassung; nur für den Host und wen er eingeladen hat. */
export async function v2GetPack({ db, me }, id) {
  const row = await db.prepare(
    "SELECT p.id, p.owner, u.name AS owner_name, p.name, p.revision, p.note, p.payload, p.sealed, p.updated FROM packs p " +
    "JOIN users u ON u.uuid = p.owner " +
    "WHERE p.id = ?1 AND (p.owner = ?2 OR EXISTS (SELECT 1 FROM pack_members m WHERE m.pack = p.id AND m.uuid = ?2))"
  ).bind(id, me).first();
  need(row, 404, "not_found");
  return json({
    id: row.id, owner: { uuid: row.owner, name: row.owner_name }, name: row.name, revision: row.revision, note: row.note,
    payload: row.sealed ? null : row.payload, envelope: row.sealed ? parseJson(row.payload) : null, updated: row.updated
  });
}

export async function v2SubscribePack(context, id) {
  const { db, me } = context;
  const changed = await db.prepare("UPDATE pack_members SET state = 'subscribed' WHERE pack = ?1 AND uuid = ?2").bind(id, me).run();
  need(changed.meta?.changes > 0, 404, "not_found");
  await forget(db, id, me).run();
  const { owner } = await db.prepare("SELECT owner FROM packs WHERE id = ?1").bind(id).first();
  pushSync(context, [owner]);
  return json({ ok: true });
}

/** Meldet, welche Fassung installiert ist; der Host sieht daran, wer noch nicht aktuell ist. */
export async function v2PackInstalled(context, id) {
  const { db, me, body } = context;
  need(Number.isSafeInteger(body.revision) && body.revision > 0);
  await db.batch([
    db.prepare("UPDATE pack_members SET revision = ?1 WHERE pack = ?2 AND uuid = ?3").bind(body.revision, id, me),
    forget(db, id, me)
  ]);
  return json({ ok: true });
}
