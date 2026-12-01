// Gruppen: bis zu MAX_PARTY Freunde, ein Anführer. Der Anführer kann alle auf einen Server holen; jeder entscheidet im
// Launcher selbst, ob er folgt. Eine Gruppe ohne Aktivität löst sich nach einem Tag auf.

import { MAX_PARTY, SERVER_ADDRESS, UUID } from "../constants.js";
import { json, need } from "../http.js";
import { pushSync } from "../push.js";
import { areMutualFriends, isBlockedEitherWay, notify } from "../shared.js";
import { cleanText, isString, randomHex } from "../util.js";

export async function partyIdOf(db, me) {
  return (await db.prepare("SELECT party FROM party_members WHERE uuid = ?1").bind(me).first())?.party ?? null;
}

export async function partyMembers(db, party) {
  const { results } = await db.prepare(
    "SELECT m.uuid, u.name, m.joined FROM party_members m JOIN users u ON u.uuid = m.uuid WHERE m.party = ?1 ORDER BY m.joined"
  ).bind(party).all();
  return results;
}

/** Eigene Gruppe samt Mitgliedern, oder null. */
export async function partyOf(db, me) {
  const id = await partyIdOf(db, me);
  if (!id)
    return null;
  const party = await db.prepare("SELECT id, leader, address, minecraft FROM parties WHERE id = ?1").bind(id).first();
  if (!party)
    return null;
  const [members, invited] = await Promise.all([
    partyMembers(db, id),
    db.prepare("SELECT i.uuid, u.name FROM party_invites i JOIN users u ON u.uuid = i.uuid WHERE i.party = ?1").bind(id).all()
  ]);
  return {
    id, leader: party.leader, address: party.address, minecraft: party.minecraft,
    members: members.map(member => ({ uuid: member.uuid, name: member.name })),
    invited: invited.results
  };
}

/** Anweisungen, um die Gruppe zu verlassen: der Dienstälteste übernimmt, die letzte Person löst sie auf. */
export async function leaveStatements(db, me) {
  const id = await partyIdOf(db, me);
  if (!id)
    return [];
  const rest = (await partyMembers(db, id)).filter(member => member.uuid !== me);
  const statements = [db.prepare("DELETE FROM party_members WHERE uuid = ?1").bind(me)];
  if (rest.length === 0)
    statements.push(
      db.prepare("DELETE FROM parties WHERE id = ?1").bind(id),
      db.prepare("DELETE FROM party_invites WHERE party = ?1").bind(id),
      db.prepare("DELETE FROM messages WHERE channel = ?1").bind("party:" + id),
      db.prepare("DELETE FROM notifications WHERE kind = 'partyInvite' AND json_extract(data, '$.party') = ?1").bind(id));
  else
    statements.push(db.prepare("UPDATE parties SET leader = ?1, updated = ?2 WHERE id = ?3 AND leader = ?4").bind(rest[0].uuid, Date.now(), id, me));
  return statements;
}

async function requireParty({ db, me }, asLeader) {
  const id = await partyIdOf(db, me);
  const party = id && await db.prepare("SELECT id, leader FROM parties WHERE id = ?1").bind(id).first();
  need(party, 404, "no_party");
  need(!asLeader || party.leader === me, 403, "not_leader");
  return party;
}

async function tellMembers(context, party, more = []) {
  pushSync(context, [...(await partyMembers(context.db, party)).map(member => member.uuid), ...more]);
}

export async function v2CreateParty(context) {
  const { db, me } = context;
  need(!await partyIdOf(db, me), 409, "already_in_party");
  const id = randomHex(16);
  const now = Date.now();
  await db.batch([
    db.prepare("INSERT INTO parties (id, leader, created, updated) VALUES (?1, ?2, ?3, ?3)").bind(id, me, now),
    db.prepare("INSERT INTO party_members (uuid, party, joined) VALUES (?1, ?2, ?3)").bind(me, id, now)
  ]);
  return json(await partyOf(db, me));
}

/** Einladen darf jedes Mitglied seine eigenen Freunde. */
export async function v2InviteParty(context) {
  const { db, me, body } = context;
  need(isString(body.uuid, UUID));
  const party = await requireParty(context, false);
  need(await areMutualFriends(db, me, body.uuid), 403, "not_mutual");
  need(!await isBlockedEitherWay(db, me, body.uuid), 403, "blocked");
  need(await partyIdOf(db, body.uuid) !== party.id, 409, "already_in_party");
  const { n } = await db.prepare(
    "SELECT (SELECT COUNT(*) FROM party_members WHERE party = ?1) + (SELECT COUNT(*) FROM party_invites WHERE party = ?1 AND uuid != ?2) AS n"
  ).bind(party.id, body.uuid).first();
  need(n < MAX_PARTY, 429, "party_full");
  const now = Date.now();
  await db.batch([
    db.prepare("INSERT OR REPLACE INTO party_invites (party, uuid, sender, created) VALUES (?1, ?2, ?3, ?4)").bind(party.id, body.uuid, me, now),
    forgetInvite(db, party.id, body.uuid),
    notify(db, body.uuid, "partyInvite", me, now, null, null, { party: party.id })
  ]);
  await tellMembers(context, party.id, [body.uuid]);
  return json(await partyOf(db, me));
}

function forgetInvite(db, party, uuid) {
  return db.prepare("DELETE FROM notifications WHERE recipient = ?1 AND kind = 'partyInvite' AND json_extract(data, '$.party') = ?2").bind(uuid, party);
}

/** Wer schon in einer anderen Gruppe ist, verlässt sie dabei. */
export async function v2JoinParty(context, id) {
  const { db, me } = context;
  const invite = await db.prepare("SELECT sender FROM party_invites WHERE party = ?1 AND uuid = ?2").bind(id, me).first();
  need(invite && await db.prepare("SELECT 1 FROM parties WHERE id = ?1").bind(id).first(), 404, "invite_gone");
  const { n } = await db.prepare("SELECT COUNT(*) AS n FROM party_members WHERE party = ?1").bind(id).first();
  need(n < MAX_PARTY, 429, "party_full");
  const now = Date.now();
  const previous = await partyIdOf(db, me);
  await db.batch([
    ...(previous && previous !== id ? await leaveStatements(db, me) : []),
    db.prepare("INSERT OR REPLACE INTO party_members (uuid, party, joined) VALUES (?1, ?2, ?3)").bind(me, id, now),
    db.prepare("DELETE FROM party_invites WHERE party = ?1 AND uuid = ?2").bind(id, me),
    forgetInvite(db, id, me),
    db.prepare("UPDATE parties SET updated = ?1 WHERE id = ?2").bind(now, id)
  ]);
  if (previous && previous !== id)
    await tellMembers(context, previous);
  await tellMembers(context, id);
  return json(await partyOf(db, me));
}

export async function v2DeclineParty(context, id) {
  const { db, me } = context;
  await db.batch([
    db.prepare("DELETE FROM party_invites WHERE party = ?1 AND uuid = ?2").bind(id, me),
    forgetInvite(db, id, me)
  ]);
  await tellMembers(context, id);
  return json({ ok: true });
}

export async function v2LeaveParty(context) {
  const { db, me } = context;
  const party = await requireParty(context, false);
  await db.batch(await leaveStatements(db, me));
  await tellMembers(context, party.id);
  return json({ ok: true });
}

export async function v2KickParty(context, uuid) {
  const { db, me } = context;
  const party = await requireParty(context, true);
  need(uuid !== me, 400, "self");
  await db.batch([
    db.prepare("DELETE FROM party_members WHERE party = ?1 AND uuid = ?2").bind(party.id, uuid),
    db.prepare("DELETE FROM party_invites WHERE party = ?1 AND uuid = ?2").bind(party.id, uuid),
    forgetInvite(db, party.id, uuid)
  ]);
  await tellMembers(context, party.id, [uuid]);
  return json(await partyOf(db, me));
}

/** Der Anführer holt die Gruppe auf einen Server: jedes Mitglied bekommt eine Benachrichtigung mit "Beitreten". */
export async function v2MoveParty(context) {
  const { db, me, body } = context;
  need(isString(body.address, SERVER_ADDRESS));
  const party = await requireParty(context, true);
  const minecraft = cleanText(body.minecraft, 64) || null;
  const now = Date.now();
  const others = (await partyMembers(db, party.id)).filter(member => member.uuid !== me);
  await db.batch([
    db.prepare("UPDATE parties SET address = ?1, minecraft = ?2, updated = ?3 WHERE id = ?4").bind(body.address, minecraft, now, party.id),
    ...others.flatMap(member => [
      db.prepare("DELETE FROM notifications WHERE recipient = ?1 AND kind = 'partyMove'").bind(member.uuid),
      notify(db, member.uuid, "partyMove", me, now, null, null, { party: party.id, address: body.address, minecraft })
    ])
  ]);
  await tellMembers(context, party.id);
  return json({ ok: true });
}
