import assert from "node:assert/strict";
import { test } from "node:test";
import { cleanUp } from "../src/cron.js";
import { DAY, HOUR } from "../src/constants.js";
import { ensureSchema } from "../src/schema.js";
import { capeForm, createService, Database, OWNER } from "./helpers.js";

async function friends() {
  const service = await createService();
  const anna = await service.player("Anna");
  const ben = await service.player("Ben");
  await service.befriend(anna, ben);
  service.env.PUSH.sent.length = 0;
  return { service, anna, ben, db: service.env.DB };
}

// ---------- Grundlagen ----------

test("Migration läuft auch auf einer bestehenden Datenbank und nur einmal", async () => {
  const db = new Database();
  await db.prepare("CREATE TABLE status (uuid TEXT PRIMARY KEY, server TEXT, version TEXT, updated INTEGER NOT NULL, instance TEXT)").run();
  await db.prepare("INSERT INTO status (uuid, updated) VALUES ('x', 1)").run();
  await ensureSchema(db);
  assert.equal((await db.prepare("SELECT ttl FROM status WHERE uuid = 'x'").first()).ttl, null);
  await ensureSchema(new Database());
  db.queries = 0;
  await ensureSchema(db);
  assert.equal(db.queries, 1);
});

test("Ohne Token 401, unbekannter Pfad 404, falsche Methode 405, keine internen Fehlertexte", async () => {
  const { call, env, player } = await createService();
  assert.equal((await call("GET", "/v2/sync")).status, 401);
  assert.equal((await call("GET", "/v2/gibtsnicht")).status, 404);
  assert.equal((await call("DELETE", "/v2/sync")).status, 405);
  const anna = await player("Anna");
  await env.DB.prepare("DROP TABLE notifications").run();
  const error = console.error;
  console.error = () => { };
  const result = await anna.send("GET", "/sync");
  console.error = error;
  assert.equal(result.status, 500);
  assert.equal(result.data.error.message, "Interner Fehler");
});

test("Zu große Anfragen werden abgelehnt, bevor sie verarbeitet werden", async () => {
  const { call } = await createService();
  const response = await call("POST", "/v2/players", { body: { uuids: ["a".repeat(30_000)] } });
  assert.equal(response.status, 413);
});

test("Rate-Limit antwortet mit 429", async () => {
  const { call } = await createService({ LIMIT_PUBLIC: { limit: async () => ({ success: false }) } });
  assert.equal((await call("POST", "/v2/players", { body: { uuids: [] } })).status, 429);
});

test("Beschädigtes Zertifikat ist 403 statt 500", async () => {
  const { call } = await createService();
  const now = Date.now();
  const response = await call("POST", "/v2/auth/register", {
    body: { uuid: "a".repeat(32), name: "Anna", publicKey: "!!", publicKeySignature: "!!", signature: "!!", expiresAt: now + DAY, timestamp: now }
  });
  assert.equal(response.status, 403);
});

test("Alte Schnittstelle: abschaltbar, kein ungeprüfter Umhang", async () => {
  const service = await createService();
  const anna = await service.player("Anna");
  const upload = await service.call("POST", "/capes/upload", { body: { token: anna.token, global: false, name: "x", png: "x" } });
  assert.equal(upload.status, 410);
  const off = await createService({ LEGACY_UNTIL: "2020-01-01" });
  assert.equal((await off.call("POST", "/check", { body: { uuids: [] } })).status, 410);
  assert.equal((await off.call("GET", "/v2/health")).status, 200);
});

// ---------- Freunde, Status ----------

test("Anfrage, Annahme, Status und Push bei Änderung", async () => {
  const { service, anna, ben } = await friends();
  await anna.send("POST", "/sync", { status: { state: "launcher", since: 1, ttl: 780 } });
  service.env.PUSH.sent.length = 0;
  await ben.send("PUT", "/status", { state: "ingame", since: 2, join: "mc.test.de", ttl: 780 });
  assert.deepEqual(service.env.PUSH.sent.map(entry => [entry.uuid, entry.message.type, entry.message.friend.join]), [[anna.uuid, "presence", "mc.test.de"]]);
  service.env.PUSH.sent.length = 0;
  await ben.send("PUT", "/status", { state: "ingame", since: 2, join: "mc.test.de", ttl: 780 });
  assert.equal(service.env.PUSH.sent.length, 0, "unverändert = kein Push");
  const friend = (await anna.sync()).friends[0];
  assert.deepEqual([friend.state, friend.join, friend.relation], ["ingame", "mc.test.de", "friends"]);
});

test("Status verfällt nach seiner eigenen Dauer", async () => {
  const { anna, ben, db } = await friends();
  await ben.send("PUT", "/status", { state: "launcher", ttl: 780 });
  await db.prepare("UPDATE status SET updated = updated - 600000").run();
  await db.prepare("UPDATE users SET last_seen = 0 WHERE uuid = ?1").bind(ben.uuid).run();
  assert.equal((await anna.sync()).friends[0].state, "launcher");
  await db.prepare("UPDATE status SET updated = updated - 600000").run();
  assert.equal((await anna.sync()).friends[0].state, "offline");
});

test("Bei gleichem Namen zählt die UUID, sonst der zuletzt aktive Spieler", async () => {
  const service = await createService();
  const anna = await service.player("Anna");
  const old = await service.player("Doppelt");
  const current = await service.player("doppelt");
  await service.env.DB.prepare("UPDATE users SET last_seen = 5 WHERE uuid = ?1").bind(old.uuid).run();
  assert.equal((await anna.send("POST", "/friends/requests", { name: "Doppelt" })).data.uuid, current.uuid);
  assert.equal((await anna.send("POST", "/friends/requests", { uuid: old.uuid })).data.uuid, old.uuid);
});

test("Konto löschen hebt fremde Blockierungen und Sperren nicht auf", async () => {
  const { anna, ben, db } = await friends();
  await anna.send("POST", "/blocks/" + ben.uuid);
  await ben.send("DELETE", "/me");
  assert.equal((await db.prepare("SELECT COUNT(*) AS n FROM blocks").first()).n, 1);
  assert.equal((await db.prepare("SELECT COUNT(*) AS n FROM users WHERE uuid = ?1").bind(ben.uuid).first()).n, 0);
});

test("Freundesprofil zeigt nur gemeinsame Spielzeit", async () => {
  const { anna, ben, db } = await friends();
  const insert = (uuid, server, started, ended) => db.prepare("INSERT INTO sessions (uuid, server, started, ended) VALUES (?1, ?2, ?3, ?4)")
    .bind(uuid, server, started, ended).run();
  await insert(anna.uuid, "a.de", 0, 100_000);
  await insert(ben.uuid, "a.de", 40_000, 200_000);
  await insert(ben.uuid, "b.de", 0, 900_000);
  const { data } = await anna.send("GET", `/friends/${ben.uuid}/profile`);
  assert.equal(data.together, 60);
  assert.deepEqual(data.servers, [{ address: "a.de", seconds: 60 }]);
});

test("Wechsel des Servers beendet die alte Sitzung", async () => {
  const { ben, db } = await friends();
  await ben.send("PUT", "/status", { state: "ingame", join: "a.de", ttl: 780 });
  await db.prepare("UPDATE sessions SET started = started - 300000, ended = ended - 300000").run();
  await db.prepare("UPDATE status SET updated = updated - 300000").run();
  await ben.send("PUT", "/status", { state: "ingame", join: "b.de", ttl: 780 });
  const { results } = await db.prepare("SELECT server, ended - started AS ms FROM sessions ORDER BY id").all();
  assert.ok(results[0].ms >= 300_000);
  assert.equal(results[1].server, "b.de");
});

// ---------- Postfach ----------

test("Paket an 20 Freunde bleibt weit unter 50 Abfragen", async () => {
  const service = await createService();
  const anna = await service.player("Anna");
  const others = [];
  for (let i = 0; i < 20; i++) {
    const other = await service.player("Freund" + i);
    await service.befriend(anna, other);
    others.push(other);
  }
  let calls = 0;
  const db = service.env.DB;
  const { prepare, batch } = Object.getPrototypeOf(db);
  db.batch = statements => { calls++; return batch.call(db, statements); };
  db.prepare = sql => {
    const statement = prepare.call(db, sql);
    const bind = statement.bind.bind(statement);
    statement.bind = (...values) => {
      const bound = bind(...values);
      for (const method of ["first", "all", "run"]) {
        const original = bound[method].bind(bound);
        bound[method] = () => { calls++; return original(); };
      }
      return bound;
    };
    return statement;
  };
  const { status } = await anna.send("POST", "/inbox", { kind: "server", title: "x", payload: "{}", recipients: others.map(other => other.uuid) });
  assert.equal(status, 200);
  assert.ok(calls < 12, "Abfragen: " + calls);
  assert.equal((await others[19].sync()).inbox.length, 1);
});

test("Neue Einladung ersetzt die alte, fremde Empfänger sind verboten", async () => {
  const { service, anna, ben } = await friends();
  const send = address => anna.send("POST", "/inbox", {
    kind: "invite", title: address, payload: JSON.stringify({ address, minecraft: "1.21" }), recipients: [ben.uuid]
  });
  await send("a.de");
  await send("b.de");
  const { inbox, notifications } = await ben.sync();
  assert.deepEqual(inbox.map(item => item.title), ["b.de"]);
  assert.equal(notifications.filter(item => item.kind === "invite").length, 1);
  const stranger = await service.player("Fremd");
  assert.equal((await anna.send("POST", "/inbox", { kind: "server", payload: "{}", recipients: [stranger.uuid] })).code, "not_mutual");
});

// ---------- Umhänge ----------

test("Eigener Umhang: einreichen, freigeben, Limit schon beim Einreichen, löschen", async () => {
  const service = await createService();
  const anna = await service.player("Anna");
  const admin = await service.player("Chef", OWNER);
  const submit = localId => service.call("POST", "/v2/capes/submissions", { token: anna.token, body: capeForm("Cape", localId) });
  for (let i = 0; i < 5; i++) {
    const { id } = await (await submit("c" + i)).json();
    assert.equal((await admin.send("POST", "/admin/submissions/" + id, { approve: true })).status, 200);
  }
  assert.equal((await submit("c9")).status, 429);
  assert.equal((await submit("c1")).status, 200, "vorhandenes darf ersetzt werden");
  assert.equal((await anna.send("PUT", "/capes/active", { kind: "custom", id: "c0" })).status, 200);
  await anna.send("DELETE", "/capes/custom/c0");
  assert.equal((await submit("c9")).status, 200);
  const players = await (await service.call("POST", "/v2/players", { body: { uuids: [anna.uuid] } })).json();
  assert.equal(players.players[anna.uuid].cape, null);
});

test("Umhangbild: ETag und dauerhafter Cache mit Version", async () => {
  const service = await createService();
  await service.player("Chef", OWNER);
  await service.env.DB.prepare("INSERT INTO cape_images (id, name, png, uploader, created) VALUES ('x', 'X', ?1, 'u', 7)").bind(new Uint8Array([1, 2])).run();
  const first = await service.call("GET", "/v2/capes/x.png?v=7");
  assert.match(first.headers.get("Cache-Control"), /immutable/);
  const second = await service.call("GET", "/v2/capes/x.png", { headers: { "If-None-Match": '"7"' } });
  assert.equal(second.status, 304);
});

// ---------- Geräte ----------

test("Geräte auflisten und abmelden", async () => {
  const { anna, service } = await friends();
  await service.env.DB.prepare("INSERT INTO tokens (hash, uuid, created, device) VALUES (?1, ?2, ?3, 'Laptop')")
    .bind("e".repeat(64), anna.uuid, Date.now()).run();
  const { devices } = (await anna.send("GET", "/devices")).data;
  assert.equal(devices.length, 2);
  assert.equal(devices.filter(device => device.current).length, 1);
  assert.equal((await anna.send("DELETE", "/devices/" + "e".repeat(32))).status, 200);
  assert.equal((await anna.send("GET", "/devices")).data.devices.length, 1);
});

// ---------- Chat ----------

test("Chat: senden, ungelesen, gelesen, Push, nur unter Freunden", async () => {
  const { service, anna, ben } = await friends();
  const { data: message } = await anna.send("POST", "/chat/" + ben.uuid, { text: "  Hallo\u0007 \n\n\n\n Welt " });
  assert.equal(message.text, "Hallo \n\n Welt");
  assert.deepEqual(service.env.PUSH.sent.map(entry => [entry.uuid, entry.message.friend]), [[ben.uuid, anna.uuid], [anna.uuid, ben.uuid]]);
  assert.equal((await ben.sync()).unread.friends[anna.uuid], 1);
  assert.deepEqual((await anna.sync()).unread.friends, {});
  assert.equal((await ben.send("GET", "/chat/" + anna.uuid)).data.messages[0].name, "Anna");
  await ben.send("POST", `/chat/${anna.uuid}/read`);
  assert.deepEqual((await ben.sync()).unread.friends, {});
  const stranger = await service.player("Fremd");
  assert.equal((await stranger.send("POST", "/chat/" + ben.uuid, { text: "x" })).code, "not_mutual");
  assert.equal((await anna.send("POST", "/chat/" + ben.uuid, { text: "x".repeat(501) })).code, "message_too_long");
});

test("Chat: Seitenweise ältere Nachrichten", async () => {
  const { anna, ben, db } = await friends();
  const channel = `dm:${anna.uuid}:${ben.uuid}`;
  for (let i = 1; i <= 60; i++)
    await db.prepare("INSERT INTO messages (channel, sender, text, created) VALUES (?1, ?2, ?3, ?4)").bind(channel, anna.uuid, "n" + i, Date.now()).run();
  const first = (await ben.send("GET", "/chat/" + anna.uuid)).data;
  assert.deepEqual([first.messages.length, first.more, first.messages.at(-1).text], [50, true, "n60"]);
  const older = (await ben.send("GET", `/chat/${anna.uuid}?before=${first.messages[0].id}`)).data;
  assert.deepEqual([older.messages.length, older.more], [10, false]);
});

// ---------- Gruppen ----------

test("Gruppe: einladen, beitreten, umziehen, Nachfolge, auflösen", async () => {
  const { service, anna, ben, db } = await friends();
  const party = (await anna.send("POST", "/party")).data;
  assert.equal((await anna.send("POST", "/party")).code, "already_in_party");
  await anna.send("POST", "/party/invites", { uuid: ben.uuid });
  assert.equal((await ben.sync()).notifications.find(item => item.kind === "partyInvite").data.party, party.id);
  assert.equal((await ben.send("POST", `/party/${party.id}/join`)).data.members.length, 2);
  assert.equal((await ben.sync()).notifications.some(item => item.kind === "partyInvite"), false);

  assert.equal((await ben.send("POST", "/party/move", { address: "a.de" })).code, "not_leader");
  await anna.send("POST", "/party/move", { address: "a.de", minecraft: "1.21" });
  assert.equal((await ben.sync()).notifications.find(item => item.kind === "partyMove").data.address, "a.de");

  await ben.send("POST", "/party/chat", { text: "hi" });
  assert.equal((await anna.sync()).unread.party, 1);
  await anna.send("POST", "/party/chat/read");
  assert.equal((await anna.sync()).unread.party, 0);

  await anna.send("DELETE", "/party");
  assert.equal((await ben.sync()).party.leader, ben.uuid);
  const stranger = await service.player("Fremd");
  assert.equal((await stranger.send("POST", `/party/${party.id}/join`)).code, "invite_gone");
  await ben.send("DELETE", "/party");
  assert.equal((await db.prepare("SELECT COUNT(*) AS n FROM parties").first()).n, 0);
  assert.equal((await db.prepare("SELECT COUNT(*) AS n FROM messages").first()).n, 0);
});

test("Gruppe: rauswerfen, und Chat von vor dem Beitritt bleibt verborgen", async () => {
  const { anna, ben, db } = await friends();
  const party = (await anna.send("POST", "/party")).data;
  await db.prepare("INSERT INTO messages (channel, sender, text, created) VALUES (?1, ?2, 'alt', 5)").bind("party:" + party.id, anna.uuid).run();
  await db.prepare("UPDATE messages SET created = ?1").bind(Date.now() - 60_000).run();
  await anna.send("POST", "/party/invites", { uuid: ben.uuid });
  await ben.send("POST", `/party/${party.id}/join`);
  assert.equal((await ben.send("GET", "/party/chat")).data.messages.length, 0);
  await anna.send("DELETE", "/party/members/" + ben.uuid);
  assert.equal((await ben.sync()).party, null);
  assert.equal((await ben.send("GET", "/party/chat")).code, "no_party");
});

// ---------- Geteilte Instanzen ----------

test("Geteilte Instanz: nur der Host ändert, Abonnenten werden benachrichtigt", async () => {
  const { service, anna, ben } = await friends();
  const { id } = (await anna.send("POST", "/packs", { name: "Survival", payload: '{"v":1}' })).data;
  assert.equal((await ben.send("GET", "/packs/" + id)).status, 404, "ohne Einladung unsichtbar");
  await anna.send("POST", `/packs/${id}/members`, { recipients: [ben.uuid] });
  assert.equal((await ben.sync()).packs[0].role, "invited");
  await ben.send("POST", `/packs/${id}/subscribe`);
  await ben.send("PUT", `/packs/${id}/installed`, { revision: 1 });
  assert.equal((await ben.send("PUT", "/packs/" + id, { payload: "{}" })).status, 404, "Abonnent darf nicht ändern");

  service.env.PUSH.sent.length = 0;
  assert.equal((await anna.send("PUT", "/packs/" + id, { payload: '{"v":2}', note: "Neue Mods" })).data.revision, 2);
  assert.ok(service.env.PUSH.sent.some(entry => entry.uuid === ben.uuid && entry.message.type === "sync"));
  const sync = await ben.sync();
  assert.deepEqual([sync.packs[0].revision, sync.packs[0].installed, sync.packs[0].note], [2, 1, "Neue Mods"]);
  assert.equal(sync.notifications.find(item => item.kind === "packUpdate").data.revision, 2);
  assert.equal((await ben.send("GET", "/packs/" + id)).data.payload, '{"v":2}');
  await ben.send("PUT", `/packs/${id}/installed`, { revision: 2 });
  assert.equal((await ben.sync()).notifications.some(item => item.kind === "packUpdate"), false);
  assert.equal((await anna.sync()).packs[0].members[0].revision, 2);
});

test("Ende der Freundschaft beendet das Abo", async () => {
  const { anna, ben } = await friends();
  const { id } = (await anna.send("POST", "/packs", { name: "P", payload: "{}" })).data;
  await anna.send("POST", `/packs/${id}/members`, { recipients: [ben.uuid] });
  await ben.send("DELETE", "/friends/" + anna.uuid);
  assert.equal((await ben.send("GET", "/packs/" + id)).status, 404);
});

// ---------- Melden, Sperren ----------

test("Meldung mit Chatverlauf, Sperre, Protokoll", async () => {
  const { service, anna, ben } = await friends();
  const owner = await service.player("Chef", OWNER);
  await ben.send("POST", "/chat/" + anna.uuid, { text: "böse" });
  await anna.send("POST", "/reports", { uuid: ben.uuid, kind: "chat", text: "Beleidigung" });
  assert.equal((await anna.send("GET", "/admin/reports")).code, "forbidden");
  const report = (await owner.send("GET", "/admin/reports")).data[0];
  assert.deepEqual([report.target.name, report.messages[0].text, report.messages[0].fromTarget], ["Ben", "böse", true]);

  await owner.send("PUT", "/admin/bans/" + ben.uuid, { reason: "Beleidigung", days: 7 });
  assert.equal((await ben.send("GET", "/sync")).status, 401, "Token ist weg");
  assert.equal((await owner.send("GET", "/admin/reports")).data.length, 0);
  const players = await (await service.call("POST", "/v2/players", { body: { uuids: [ben.uuid] } })).json();
  assert.deepEqual(players.players, {});
  assert.equal((await owner.send("GET", "/admin/bans")).data.length, 1);
  await owner.send("DELETE", "/admin/bans/" + ben.uuid);
  assert.deepEqual((await owner.send("GET", "/admin/log")).data.map(entry => entry.action), ["unban", "ban"]);
  assert.equal((await owner.send("PUT", "/admin/bans/" + OWNER, {})).status, 400);
});

// ---------- Aufräumen ----------

test("Aufräumen entfernt Abgelaufenes und lässt den Rest stehen", async () => {
  const { anna, ben, db } = await friends();
  await anna.send("POST", "/chat/" + ben.uuid, { text: "neu" });
  await anna.send("POST", "/party");
  await cleanUp(db);
  assert.equal((await db.prepare("SELECT COUNT(*) AS n FROM messages").first()).n, 1);
  assert.equal((await db.prepare("SELECT COUNT(*) AS n FROM parties").first()).n, 1);
  await cleanUp(db, Date.now() + 25 * HOUR);
  assert.equal((await db.prepare("SELECT COUNT(*) AS n FROM parties").first()).n, 0);
  await cleanUp(db, Date.now() + 91 * DAY);
  for (const table of ["messages", "notifications", "sessions", "tokens"])
    assert.equal((await db.prepare("SELECT COUNT(*) AS n FROM " + table).first()).n, 0, table);
});
