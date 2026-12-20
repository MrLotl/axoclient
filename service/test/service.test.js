import assert from "node:assert/strict";
import { test } from "node:test";
import { cleanUp } from "../src/cron.js";
import { DAY, HOUR } from "../src/constants.js";
import { ensureSchema } from "../src/schema.js";
import { cleanUpNames, isFreeToUse, isPublicIpv4 } from "../src/v2/names.js";
import { totpCode } from "../src/v2/totp.js";
import { certificate, envelope, toBase64, uploadKeys } from "./crypto.js";
import { capeForm, createService, Database, OWNER } from "./helpers.js";

async function friends() {
  const service = await createService();
  const anna = await service.player("Anna");
  const ben = await service.player("Ben");
  await service.befriend(anna, ben);
  service.env.PUSH.sent.length = 0;
  return { service, anna, ben, db: service.env.DB };
}

// ---------- Fernsteuerung ----------

test("Fernsteuerung: in einen Raum kommt als Server nur, wer seinen Schlüssel kennt, und als AxoClient nur mit Anmeldung", async () => {
  const opened = [];
  const REMOTE = {
    idFromName: name => name,
    get: room => ({
      fetch: async request => {
        opened.push({ room, role: request.headers.get("X-AxoClient-Role"), token: request.headers.get("Authorization") });
        return new Response(null, { status: 204 });
      }
    })
  };
  const { call, env, player } = await createService({ REMOTE });
  const key = new Uint8Array(32).fill(7);
  const token = Buffer.from(key).toString("base64url");
  const room = Buffer.from(await crypto.subtle.digest("SHA-256", key)).toString("hex");
  const open = (role, bearer, target = room) => call("GET", "/v2/remote/" + target + "?role=" + role, { token: bearer, headers: { Upgrade: "websocket" } });

  assert.equal((await call("GET", "/v2/remote/" + room + "?role=host", { token })).status, 426);
  assert.equal((await open("host")).status, 403);
  assert.equal((await open("host", token, "0".repeat(64))).status, 403);
  assert.equal((await open("client")).status, 401);
  assert.equal((await open("client", token)).status, 401);
  assert.equal((await open("egal", token)).status, 400);
  assert.equal(opened.length, 0);

  const anna = await player("Anna");
  assert.equal((await open("host", token)).status, 204);
  assert.equal((await open("client", anna.token)).status, 204);
  // Der Raum sieht nur die Rolle, nie ein Token
  assert.deepEqual(opened, [{ room, role: "host", token: null }, { room, role: "client", token: null }]);

  env.REMOTE_OPEN = "1";
  assert.equal((await open("client")).status, 204);
  assert.equal((await open("host")).status, 403);
});

test("Tunnel: nur der Besitzer tritt als Server auf, Freunde bekommen STUN und mit Schlüssel auch TURN", async () => {
  const opened = [];
  const REMOTE = {
    idFromName: name => name,
    get: room => ({
      fetch: async request => {
        opened.push({ room, role: request.headers.get("X-AxoClient-Role"), ice: JSON.parse(request.headers.get("X-AxoClient-Ice")) });
        return new Response(null, { status: 204 });
      }
    })
  };
  const { call, env, player } = await createService({ REMOTE });
  const key = new Uint8Array(32).fill(9);
  const token = Buffer.from(key).toString("base64url");
  const room = Buffer.from(await crypto.subtle.digest("SHA-256", key)).toString("hex").slice(0, 32);
  const open = (role, bearer, target = room) => call("GET", "/v2/tunnel/" + target + "?role=" + role, { token: bearer, headers: { Upgrade: "websocket", "X-AxoClient-Ice": '["falsch"]' } });
  const anna = await player("Anna");

  assert.equal((await open("host", anna.token)).status, 403);
  assert.equal((await open("host", token, "0".repeat(32))).status, 403);
  assert.equal((await open("client")).status, 401);
  assert.equal((await open("host", token, room.slice(0, 8))).status, 404);
  assert.equal(opened.length, 0);

  const stun = "stun:stun.cloudflare.com:3478";
  await open("host", token);
  await open("client", anna.token);
  assert.deepEqual(opened, [{ room: "tunnel:" + room, role: "host", ice: null }, { room: "tunnel:" + room, role: "client", ice: [stun] }]);

  const original = globalThis.fetch;
  let answer = () => Response.json({ iceServers: [{ urls: ["stun:x"] }, { urls: ["turn:x"], username: "a:b", credential: "c@d" }] }, { status: 201 });
  globalThis.fetch = async (url, init) => {
    assert.match(String(url), /^https:\/\/rtc\.live\.cloudflare\.com\/v1\/turn\/keys\/kennung\//);
    assert.equal(init.headers.Authorization, "Bearer geheim");
    return answer();
  };
  try {
    Object.assign(env, { TURN_KEY_ID: "kennung", TURN_KEY_TOKEN: "geheim" });
    await open("client", anna.token);
    assert.deepEqual(opened.at(-1).ice, [stun, "turn:a%3Ab:c%40d@turn.cloudflare.com:3478?transport=udp"]);
    // Ohne TURN bleibt der direkte Weg
    answer = () => new Response("kaputt", { status: 500 });
    await open("client", anna.token);
    assert.deepEqual(opened.at(-1).ice, [stun]);
  } finally {
    globalThis.fetch = original;
  }
});

// ---------- Domain ----------

test("Domain: install liefert das Skript, axoclient.app führt zum Download, der Rest ist der Dienst", async () => {
  const { env, worker } = await createService();
  const open = (url, method = "GET") => worker.fetch(new Request(url, { method }), env, { waitUntil() { } });

  const script = await open("https://install-server.axoclient.app/");
  assert.equal(script.status, 200);
  const text = await script.text();
  assert.match(text, /^#!\/bin\/sh\n/);
  assert.match(text, /file="axoserver-linux-\$arch"/);
  assert.match(text, /releases\/latest\/download\/\$file"/);
  assert.match(text, /\nmain\n$/);
  assert.equal(await (await open("https://install.axoclient.app/")).text(), text);
  assert.equal((await open("https://install-server.axoclient.app/v2/health")).status, 404);
  assert.equal((await open("https://install-server.axoclient.app/", "POST")).status, 404);

  for (const host of ["axoclient.app", "www.axoclient.app"]) {
    const page = await open("https://" + host + "/");
    assert.equal(page.status, 302);
    assert.equal(page.headers.get("Location"), "https://github.com/MrLotl/AxoClient/releases/latest");
  }

  for (const host of ["api.axoclient.app", "alt.workers.dev"])
    assert.deepEqual(await (await open("https://" + host + "/v2")).json(), { ok: true, service: "axoclient", api: 2 });
});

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

test("Anmeldung: Uhr darf höchstens eine Minute abweichen", async () => {
  const { call } = await createService();
  const uuid = "a".repeat(32);
  const { certificate: cert, privateKey } = await certificate(uuid);
  const register = async offset => {
    const timestamp = Date.now() + offset;
    const signature = toBase64(new Uint8Array(await crypto.subtle.sign("RSASSA-PKCS1-v1_5", privateKey,
      new TextEncoder().encode(`axoclient:register:${uuid}:${timestamp}`))));
    const response = await call("POST", "/v2/auth/register", { body: {
      uuid, name: "Anna", publicKey: cert.key, publicKeySignature: cert.signature, expiresAt: cert.expiresAt, timestamp, signature } });
    return { status: response.status, code: (await response.json()).error?.code };
  };
  assert.equal((await register(90_000)).code, "clock_skew", "90 s vor");
  assert.equal((await register(-90_000)).code, "clock_skew", "90 s nach");
  assert.equal((await register(-40_000)).status, 200);
  assert.equal((await register(40_000)).status, 200);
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
  const { status } = await anna.send("POST", "/inbox", { kind: "server", title: "x", envelope: envelope(), recipients: others.map(other => other.uuid) });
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
  assert.equal((await anna.send("POST", "/inbox", { kind: "server", envelope: envelope(), recipients: [stranger.uuid] })).code, "not_mutual");
});

test("Pakete und geteilte Instanzen nur verschlüsselt; Einladung erneuert die Fassung ohne neue Nummer", async () => {
  const { service, anna, ben, db } = await friends();
  assert.equal((await anna.send("POST", "/inbox", { kind: "instance", title: "x", payload: "{}", recipients: [ben.uuid] })).code,
    "encryption_required");
  const sealed = envelope();
  await anna.send("POST", "/inbox", { kind: "instance", title: "Survival", envelope: sealed, recipients: [ben.uuid] });
  const [item] = (await ben.sync()).inbox;
  const fetched = (await ben.send("GET", "/inbox/" + item.id)).data;
  assert.deepEqual([fetched.payload, fetched.envelope], [null, sealed]);

  assert.equal((await anna.send("POST", "/packs", { name: "P", payload: "{}" })).code, "encryption_required");
  const { id } = (await anna.send("POST", "/packs", { name: "P", envelope: envelope() })).data;
  const carla = await service.player("Carla");
  await service.befriend(anna, carla);
  const forAll = envelope();
  await anna.send("POST", `/packs/${id}/members`, { recipients: [ben.uuid, carla.uuid], envelope: forAll });
  const pack = (await carla.send("GET", "/packs/" + id)).data;
  assert.deepEqual([pack.revision, pack.envelope], [1, forAll]);
  assert.equal((await db.prepare("SELECT payload FROM packs").first()).payload.includes('"c"'), true);
});

// ---------- Umhänge ----------

test("Eigener Umhang: einreichen, freigeben, Limit schon beim Einreichen, löschen", async () => {
  const service = await createService();
  const anna = await service.player("Anna");
  const admin = await service.player("Chef", OWNER);
  await admin.elevate();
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
  const sealed = envelope();
  const { data: message } = await anna.send("POST", "/chat/" + ben.uuid, { envelope: sealed });
  assert.deepEqual([message.envelope, message.text], [sealed, null]);
  assert.deepEqual(service.env.PUSH.sent.map(entry => [entry.uuid, entry.message.friend]), [[ben.uuid, anna.uuid], [anna.uuid, ben.uuid]]);
  assert.deepEqual(service.env.PUSH.sent[0].message.message.envelope, sealed);
  assert.equal((await ben.sync()).unread.friends[anna.uuid], 1);
  assert.deepEqual((await anna.sync()).unread.friends, {});
  const loaded = (await ben.send("GET", "/chat/" + anna.uuid)).data.messages[0];
  assert.deepEqual([loaded.name, loaded.envelope], ["Anna", sealed]);
  await ben.send("POST", `/chat/${anna.uuid}/read`);
  assert.deepEqual((await ben.sync()).unread.friends, {});
  const stranger = await service.player("Fremd");
  assert.equal((await stranger.send("POST", "/chat/" + ben.uuid, { envelope: envelope() })).code, "not_mutual");
});

test("Chat: nur noch verschlüsselt, der Dienst speichert keinen Klartext", async () => {
  const { anna, ben, db } = await friends();
  assert.equal((await anna.send("POST", "/chat/" + ben.uuid, { text: "Hallo" })).code, "encryption_required");
  assert.equal((await anna.send("POST", "/chat/" + ben.uuid, { envelope: { ...envelope(), v: 2 } })).code, "invalid_request");
  assert.equal((await anna.send("POST", "/chat/" + ben.uuid, { envelope: { ...envelope(), k: [] } })).code, "invalid_request");
  const huge = envelope();
  huge.c = "A".repeat(40_000);
  assert.equal((await anna.send("POST", "/chat/" + ben.uuid, { envelope: huge })).code, "message_too_long");
  const sealed = envelope();
  sealed.extra = "wird verworfen";
  await anna.send("POST", "/chat/" + ben.uuid, { envelope: sealed });
  const row = await db.prepare("SELECT text, body FROM messages").first();
  assert.equal(row.text, "");
  assert.equal(JSON.parse(row.body).extra, undefined);
});

test("Chat: Seitenweise ältere Nachrichten", async () => {
  const { anna, ben, db } = await friends();
  const channel = `dm:${anna.uuid}:${ben.uuid}`;
  for (let i = 1; i <= 60; i++)
    await db.prepare("INSERT INTO messages (channel, sender, text, created) VALUES (?1, ?2, ?3, ?4)").bind(channel, anna.uuid, "n" + i, Date.now()).run();
  const first = (await ben.send("GET", "/chat/" + anna.uuid)).data;
  // Ältere Nachrichten von vor der Verschlüsselung kommen weiter als Klartext
  assert.deepEqual([first.messages.length, first.more, first.messages.at(-1).text, first.messages.at(-1).envelope], [50, true, "n60", null]);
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

  await ben.send("POST", "/party/chat", { envelope: envelope() });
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
  const { id } = (await anna.send("POST", "/packs", { name: "Survival", envelope: envelope() })).data;
  assert.equal((await ben.send("GET", "/packs/" + id)).status, 404, "ohne Einladung unsichtbar");
  await anna.send("POST", `/packs/${id}/members`, { recipients: [ben.uuid] });
  assert.equal((await ben.sync()).packs[0].role, "invited");
  await ben.send("POST", `/packs/${id}/subscribe`);
  await ben.send("PUT", `/packs/${id}/installed`, { revision: 1 });
  assert.equal((await ben.send("PUT", "/packs/" + id, { envelope: envelope() })).status, 404, "Abonnent darf nicht ändern");

  service.env.PUSH.sent.length = 0;
  const second = envelope();
  assert.equal((await anna.send("PUT", "/packs/" + id, { envelope: second, note: "Neue Mods" })).data.revision, 2);
  assert.ok(service.env.PUSH.sent.some(entry => entry.uuid === ben.uuid && entry.message.type === "sync"));
  const sync = await ben.sync();
  assert.deepEqual([sync.packs[0].revision, sync.packs[0].installed, sync.packs[0].note], [2, 1, "Neue Mods"]);
  assert.equal(sync.notifications.find(item => item.kind === "packUpdate").data.revision, 2);
  assert.deepEqual((await ben.send("GET", "/packs/" + id)).data.envelope, second);
  await ben.send("PUT", `/packs/${id}/installed`, { revision: 2 });
  assert.equal((await ben.sync()).notifications.some(item => item.kind === "packUpdate"), false);
  assert.equal((await anna.sync()).packs[0].members[0].revision, 2);
});

test("Ende der Freundschaft beendet das Abo", async () => {
  const { anna, ben } = await friends();
  const { id } = (await anna.send("POST", "/packs", { name: "P", envelope: envelope() })).data;
  await anna.send("POST", `/packs/${id}/members`, { recipients: [ben.uuid] });
  await ben.send("DELETE", "/friends/" + anna.uuid);
  assert.equal((await ben.send("GET", "/packs/" + id)).status, 404);
});

// ---------- Melden, Sperren ----------

test("Meldung mit Chatverlauf, Sperre, Protokoll", async () => {
  const { service, anna, ben, db } = await friends();
  const owner = await service.player("Chef", OWNER);
  await owner.elevate();
  const channel = `dm:${anna.uuid}:${ben.uuid}`;
  // Eine alte Nachricht von vor der Verschlüsselung, dann zwei verschlüsselte
  await db.prepare("INSERT INTO messages (channel, sender, text, created) VALUES (?1, ?2, 'alt', ?3)").bind(channel, ben.uuid, Date.now() - 1000).run();
  const keys = await uploadKeys(ben);
  const evil = (await ben.send("POST", "/chat/" + anna.uuid, { envelope: envelope(keys.kid) })).data;
  const nice = (await ben.send("POST", "/chat/" + anna.uuid, { envelope: envelope(keys.kid) })).data;
  const ts = evil.created;
  const messages = [
    { id: evil.id, text: "böse", ts, kid: keys.kid, sig: await keys.sign(channel, ts, "böse") },
    // Anna behauptet einen anderen Text, als Ben unterschrieben hat: fliegt raus
    { id: nice.id, text: "noch böser", ts, kid: keys.kid, sig: await keys.sign(channel, ts, "nett") }
  ];
  await anna.send("POST", "/reports", { uuid: ben.uuid, kind: "chat", text: "Beleidigung", messages });
  assert.equal((await anna.send("GET", "/admin/reports")).code, "forbidden");
  const report = (await owner.send("GET", "/admin/reports")).data[0];
  assert.equal(report.target.name, "Ben");
  assert.deepEqual(report.messages.map(message => [message.text, message.fromTarget]), [["alt", true], ["böse", true]]);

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

// ---------- Schlüssel ----------

test("Geräteschlüssel: nur mit Mojang-Zertifikat, sichtbar für Freunde und die Gruppe", async () => {
  const { service, anna, ben } = await friends();
  const keys = await uploadKeys(anna);
  assert.equal(keys.result.status, 200);
  assert.match(keys.kid, /^[0-9a-f]{32}$/);

  const listed = (await ben.send("GET", "/keys/" + anna.uuid)).data.keys;
  assert.deepEqual(listed.map(key => [key.kid, key.active, key.agreement]), [[keys.kid, true, keys.body.agreement]]);
  assert.deepEqual(listed[0].certificate, keys.body.certificate);
  assert.equal((await anna.send("GET", "/keys/" + anna.uuid)).data.keys.length, 1);

  const stranger = await service.player("Fremd");
  assert.equal((await stranger.send("GET", "/keys/" + anna.uuid)).code, "not_mutual");

  // Fremder Schlüssel unter Annas Namen: die Unterschrift passt nicht
  const forged = { ...keys.body, signing: (await uploadKeys(stranger)).body.signing };
  assert.equal((await anna.send("PUT", "/keys", forged)).code, "invalid_signature");
  // Zertifikat eines anderen Spielers
  assert.equal((await stranger.send("PUT", "/keys", keys.body)).code, "invalid_certificate");

  // Gerät abgemeldet: Schlüssel bleibt zum Prüfen, bekommt aber keine neuen Nachrichten
  await anna.send("DELETE", "/devices");
  await service.env.DB.prepare("DELETE FROM tokens WHERE uuid = ?1").bind(anna.uuid).run();
  assert.equal((await ben.send("GET", "/keys/" + anna.uuid)).data.keys[0].active, false);
});

test("Gruppenschlüssel: alle Mitglieder, auch ohne Freundschaft untereinander", async () => {
  const { service, anna, ben } = await friends();
  const carla = await service.player("Carla");
  await service.befriend(anna, carla);
  const party = (await anna.send("POST", "/party")).data;
  for (const member of [ben, carla]) {
    await anna.send("POST", "/party/invites", { uuid: member.uuid });
    await member.send("POST", `/party/${party.id}/join`);
  }
  const carlaKeys = await uploadKeys(carla);
  assert.equal((await ben.send("GET", "/keys/" + carla.uuid)).data.keys[0].kid, carlaKeys.kid);
  const { members } = (await ben.send("GET", "/party/keys")).data;
  assert.deepEqual(Object.keys(members).sort(), [anna.uuid, ben.uuid, carla.uuid].sort());
  assert.equal(members[carla.uuid].length, 1);
});

// ---------- Zwei-Faktor ----------

test("Zwei-Faktor: Admin-Aktionen erst nach Code, jeder Code nur einmal, Sperre nach Fehlversuchen", async () => {
  const { service } = await friends();
  const owner = await service.player("Chef", OWNER);
  assert.equal((await owner.send("GET", "/admin/reports")).code, "totp_setup_required");
  assert.equal((await owner.send("POST", "/admin/totp")).code, "totp_unavailable");

  const secured = await createService({ TOTP_KEY: "x".repeat(32) });
  const chef = await secured.player("Chef", OWNER);
  const setup = (await chef.send("POST", "/admin/totp")).data;
  assert.match(setup.uri, /^otpauth:\/\/totp\/AxoClient:Chef\?secret=[A-Z2-7]+&issuer=AxoClient/);
  const secret = base32Decode(setup.secret);
  const step = Math.floor(Date.now() / 30_000);
  const wrong = await wrongCode(secret, step);
  assert.equal((await chef.send("POST", "/admin/totp/verify", { code: wrong })).code, "totp_invalid");
  assert.equal((await chef.send("POST", "/admin/totp/verify", { code: await totpCode(secret, step) })).status, 200);
  assert.equal((await chef.send("GET", "/admin/reports")).status, 200);
  assert.equal((await chef.send("POST", "/admin/totp")).code, "totp_exists", "kein Überschreiben ohne Code");

  // Freigabe beenden: wieder Code nötig, und derselbe Code gilt nicht noch einmal
  await chef.send("DELETE", "/admin/totp/session");
  assert.equal((await chef.send("GET", "/admin/reports")).code, "totp_required");
  assert.equal((await chef.send("POST", "/admin/totp/verify", { code: await totpCode(secret, step) })).code, "totp_invalid");
  assert.equal((await chef.send("POST", "/admin/totp/verify", { code: await totpCode(secret, step + 1) })).status, 200);

  await chef.send("DELETE", "/admin/totp/session");
  for (let i = 0; i < 5; i++)
    await chef.send("POST", "/admin/totp/verify", { code: wrong });
  assert.equal((await chef.send("POST", "/admin/totp/verify", { code: await totpCode(secret, step - 1) })).code, "totp_locked");
  assert.deepEqual((await secured.env.DB.prepare("SELECT action FROM admin_log").all()).results.map(row => row.action), ["totp.setup"]);
});

// ---------- Releases ----------

/** GitHub nachbilden: Releases, Workflow-Läufe, und was der Dienst dorthin schickt */
function fakeGithub(releases, hidden = []) {
  const calls = [];
  const original = globalThis.fetch;
  globalThis.fetch = async (url, init = {}) => {
    const path = new URL(url).pathname.replace("/repos/MrLotl/axoclient", "");
    calls.push({ method: init.method ?? "GET", path, body: init.body ? JSON.parse(init.body) : null, auth: init.headers?.Authorization });
    if (path === "/releases")
      return Response.json(releases);
    // Releases, die GitHubs Liste (noch) nicht führt, gibt es über ihren Tag
    if (path === "/tags")
      return Response.json([...hidden, ...releases].map(release => ({ name: release.tag_name })));
    if (path.startsWith("/releases/tags/")) {
      const found = [...hidden, ...releases].find(release => release.tag_name === decodeURIComponent(path.slice(15)));
      return found ? Response.json(found) : Response.json({ message: "Not Found" }, { status: 404 });
    }
    if (path.endsWith("/runs"))
      return Response.json({ workflow_runs: [{ id: 1, display_title: "AxoClient 2.1.0 (stable)", status: "completed", conclusion: "success",
        created_at: "2026-12-01T10:00:00Z", html_url: "https://github.com/x" }] });
    return new Response(null, { status: 204 });
  };
  return { calls, restore: () => (globalThis.fetch = original) };
}

test("Releases: nur Besitzer mit Zwei-Faktor, Vorschlag der nächsten Version, Workflow starten, Beta übernehmen", async () => {
  const release = (tag, prerelease, id) => ({ id, tag_name: tag, prerelease, draft: false, created_at: "2026-12-01T10:00:00Z", html_url: "u" });
  const github = fakeGithub([release("v2.1.0", false, 1), release("v2.1.1", true, 2), release("v2.0.2", false, 3)]);
  try {
    const service = await createService({ GITHUB_REPO: "MrLotl/axoclient", GITHUB_TOKEN: "ghp_test" });
    const owner = await service.player("Chef", OWNER);
    assert.equal((await owner.send("GET", "/admin/release")).code, "totp_setup_required");
    await owner.elevate();
    const state = (await owner.send("GET", "/admin/release")).data;
    assert.deepEqual([state.stable.version, state.beta.version, state.promotable.version], ["2.1.0", "2.1.1", "2.1.1"]);
    assert.deepEqual(state.next, { patch: "2.1.2", minor: "2.2.0", major: "3.0.0" });
    assert.equal(state.runs[0].title, "AxoClient 2.1.0 (stable)");

    assert.equal((await owner.send("POST", "/admin/release", { version: "2.1.1", channel: "stable" })).code, "version_exists");
    assert.equal((await owner.send("POST", "/admin/release", { version: "2.2", channel: "beta" })).code, "invalid_version");
    assert.equal((await owner.send("POST", "/admin/release", { version: "2.1.2", channel: "beta" })).status, 200);
    const dispatch = github.calls.find(call => call.method === "POST");
    assert.deepEqual([dispatch.path, dispatch.body, dispatch.auth],
      ["/actions/workflows/release.yml/dispatches", { ref: "dev", inputs: { version: "2.1.2", channel: "beta" } }, "Bearer ghp_test"]);

    assert.equal((await owner.send("POST", "/admin/release/promote", { version: "2.1.1" })).status, 200);
    const patch = github.calls.find(call => call.method === "PATCH");
    assert.deepEqual([patch.path, patch.body], ["/releases/2", { prerelease: false, make_latest: "true" }]);
    assert.equal((await owner.send("POST", "/admin/release/promote", { version: "2.1.0" })).code, "not_found");

    const admin = await service.player("Admin");
    await service.env.DB.prepare("INSERT INTO admins (uuid, name, added_by, created) VALUES (?1, 'Admin', ?2, 1)").bind(admin.uuid, OWNER).run();
    await admin.elevate();
    assert.equal((await admin.send("POST", "/admin/release", { version: "9.9.9", channel: "stable" })).code, "forbidden");
    const log = (await owner.send("GET", "/admin/log")).data.map(entry => entry.action);
    assert.deepEqual(log, ["release.promote", "release"]);
  } finally {
    github.restore();
  }
});

test("Releases: neue Beta, die GitHubs Liste noch nicht führt, wird über den Tag gefunden", async () => {
  const release = (tag, prerelease, id) => ({ id, tag_name: tag, prerelease, draft: false, created_at: "2026-12-02T18:00:00Z", html_url: "u" });
  const github = fakeGithub([release("v2.1.0", false, 1)], [release("v2.2.0", true, 7)]);
  try {
    const service = await createService({ GITHUB_REPO: "MrLotl/axoclient", GITHUB_TOKEN: "t" });
    const owner = await service.player("Chef", OWNER);
    await owner.elevate();
    const state = (await owner.send("GET", "/admin/release")).data;
    assert.deepEqual([state.beta?.version, state.promotable?.version, state.next.patch], ["2.2.0", "2.2.0", "2.2.1"]);
    assert.equal((await owner.send("POST", "/admin/release", { version: "2.2.0", channel: "beta" })).code, "version_exists");
  } finally {
    github.restore();
  }
});

test("Releases ohne Token: nicht eingerichtet statt Fehler", async () => {
  const service = await createService();
  const owner = await service.player("Chef", OWNER);
  await owner.elevate();
  assert.equal((await owner.send("GET", "/admin/release")).data.configured, false);
  assert.equal((await owner.send("POST", "/admin/release", { version: "1.0.0", channel: "beta" })).code, "release_unavailable");
});

test("Alte Schnittstelle: keine Verwaltung mehr ohne Zwei-Faktor", async () => {
  const service = await createService();
  const owner = await service.player("Chef", OWNER);
  for (const path of ["/admins", "/admins/add", "/admins/remove"])
    assert.equal((await service.call("POST", path, { body: { token: owner.token } })).status, 410, path);
  const upload = await service.call("POST", "/capes/upload", { body: { token: owner.token, global: true, name: "x", png: "x" } });
  assert.equal(upload.status, 410);
});

/** Ein Code, der in keinem der gerade gültigen Zeitschritte passt */
async function wrongCode(secret, step) {
  const valid = new Set(await Promise.all([-2, -1, 0, 1, 2].map(offset => totpCode(secret, step + offset))));
  for (let code = 0; ; code++)
    if (!valid.has(String(code).padStart(6, "0")))
      return String(code).padStart(6, "0");
}

function base32Decode(text) {
  const alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
  let bits = 0;
  let value = 0;
  const bytes = [];
  for (const character of text) {
    value = (value << 5) | alphabet.indexOf(character);
    bits += 5;
    if (bits >= 8) {
      bytes.push((value >>> (bits - 8)) & 255);
      bits -= 8;
    }
  }
  return new Uint8Array(bytes);
}

// ---------- Aufräumen ----------

test("Aufräumen entfernt Abgelaufenes und lässt den Rest stehen", async () => {
  const { anna, ben, db } = await friends();
  await anna.send("POST", "/chat/" + ben.uuid, { envelope: envelope() });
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

test("Screenshots gehen verschlüsselt ins Postfach, auch große", async () => {
  const { anna, ben } = await friends();
  const big = { ...envelope(), c: "A".repeat(1_000_000) };
  const { status } = await anna.send("POST", "/inbox", { kind: "screenshot", title: "2026-12-01_20.10.00.png", envelope: big, recipients: [ben.uuid] });
  assert.equal(status, 200);
  const { inbox } = await ben.sync();
  assert.deepEqual(inbox.map(item => [item.kind, item.title]), [["screenshot", "2026-12-01_20.10.00.png"]]);
  const plain = await anna.send("POST", "/inbox", { kind: "screenshot", title: "x", payload: "{}", recipients: [ben.uuid] });
  assert.equal(plain.status, 400);
});

// ---------- Namen für Minecraft-Server ----------

/** Cloudflares DNS-Schnittstelle als Liste; broken: alle Änderungen schlagen fehl. */
function fakeDns() {
  const original = globalThis.fetch;
  const dns = { records: [], error: null, restore: () => { globalThis.fetch = original; } };
  let id = 0;
  globalThis.fetch = async (url, init = {}) => {
    const { pathname, searchParams } = new URL(url);
    assert.equal(init.headers.Authorization, "Bearer dns_test");
    const answer = result => new Response(JSON.stringify({ success: true, result }));
    if (pathname.endsWith("/zones"))
      return answer(searchParams.get("name") === "axoclient.app" ? [{ id: "z1" }] : []);
    if (init.method === "GET")
      return answer(dns.records.filter(record => record.name === searchParams.get("name.exact")));
    assert.equal(pathname, "/client/v4/zones/z1/dns_records/batch");
    if (dns.error)
      return new Response(JSON.stringify({ success: false, errors: [{ code: dns.error }] }), { status: 400 });
    const { deletes, posts } = JSON.parse(init.body);
    dns.records = dns.records.filter(record => !deletes.some(gone => gone.id === record.id)).concat(posts.map(post => ({ ...post, id: "r" + ++id })));
    return answer({});
  };
  dns.targets = () => dns.records.map(record => [record.type, record.name, record.content ?? record.data.port]);
  return dns;
}

async function namesService() {
  const dns = fakeDns();
  const open = new Set(["8.8.4.4:25565", "8.8.4.4:25570", "9.9.9.9:25565"]);
  const CONNECT = ({ hostname, port }) => ({
    opened: open.has(hostname + ":" + port) ? Promise.resolve({}) : Promise.reject(new Error("refused")), close: async () => { }
  });
  const service = await createService({ DNS_TOKEN: "dns_test", NAME_DOMAIN: "play.axoclient.app", CONNECT });
  const set = (player, server, name, ip = "8.8.4.4", port = 25565) => player.send("PUT", "/names/" + server, { name, ip, port });
  return { dns, service, set, anna: await service.player("Anna"), ben: await service.player("Ben"), db: service.env.DB };
}

test("Servernamen: vergeben, Port als SRV, neue IP, umbenennen, freigeben", async () => {
  const { dns, set, anna, ben } = await namesService();
  try {
    assert.deepEqual((await set(anna, "h1.survival-1", "annas-welt", "8.8.4.4", 25570)).data,
      { server: "h1.survival-1", name: "annas-welt", address: "annas-welt.play.axoclient.app", ip: "8.8.4.4", port: 25570, tunnel: null });
    assert.deepEqual(dns.targets(), [["A", "annas-welt.play.axoclient.app", "8.8.4.4"], ["SRV", "_minecraft._tcp.annas-welt.play.axoclient.app", 25570]]);
    assert.ok(dns.records[0].proxied === false);
    assert.equal((await set(ben, "x", "annas-welt")).code, "name_taken");

    // Eine neue Adresse gilt auch, wenn der Server gerade aus ist
    assert.equal((await set(anna, "h1.survival-1", "annas-welt", "1.2.3.4")).status, 200);
    assert.deepEqual(dns.targets(), [["A", "annas-welt.play.axoclient.app", "1.2.3.4"]]);

    assert.equal((await set(anna, "h1.survival-1", "anna2")).status, 200);
    assert.deepEqual(dns.targets(), [["A", "anna2.play.axoclient.app", "8.8.4.4"]]);
    assert.deepEqual((await anna.send("GET", "/names")).data.names.map(entry => [entry.server, entry.name]), [["h1.survival-1", "anna2"]]);
    assert.equal((await set(ben, "x", "annas-welt")).status, 200);

    assert.equal((await ben.send("DELETE", "/names/h1.survival-1")).status, 200);
    assert.equal((await anna.send("GET", "/names")).data.names.length, 1);
    assert.equal((await anna.send("DELETE", "/names/h1.survival-1")).status, 200);
    assert.deepEqual(dns.targets(), [["A", "annas-welt.play.axoclient.app", "8.8.4.4"]]);
  } finally {
    dns.restore();
  }
});

test("Servernamen: nur erreichbare Server, höchstens zwei, keine gesperrten Namen und internen Adressen", async () => {
  const { dns, set, anna, ben, service } = await namesService();
  try {
    assert.equal((await set(anna, "a", "anna", "8.8.4.4", 25999)).code, "name_unreachable");
    for (const name of ["ab", "-abc", "abc-", "a--b", "Anna", "a.b", "a_b", "x".repeat(25), null])
      assert.equal((await set(anna, "a", name)).code, "name_invalid", String(name));
    assert.equal((await set(anna, "a", "hy-pixel")).code, "name_taken");
    assert.equal((await set(anna, "a", "anna", "192.168.2.5")).code, "name_address");
    assert.equal(dns.records.length, 0);
    assert.equal((await anna.send("GET", "/names")).data.names.length, 0);

    assert.equal((await set(anna, "a", "anna")).status, 200);
    assert.equal((await set(anna, "b", "anna-b")).status, 200);
    assert.equal((await set(anna, "c", "anna-c")).code, "names_limit");
    assert.equal((await set(anna, "b", "anna-neu")).status, 200);
    // Zwei wollen gleichzeitig denselben Namen
    const codes = (await Promise.all([set(ben, "x", "beliebt"), set(await service.player("Cleo"), "y", "beliebt")])).map(answer => answer.status);
    assert.deepEqual(codes.sort(), [200, 409]);
    assert.equal((await service.call("GET", "/v2/names")).status, 401);
  } finally {
    dns.restore();
  }

  for (const ip of ["8.8.8.8", "172.32.0.1", "100.128.0.1"])
    assert.ok(isPublicIpv4(ip), ip);
  for (const ip of ["10.0.0.1", "127.0.0.1", "172.16.0.1", "100.64.0.1", "169.254.1.1", "0.0.0.0", "224.0.0.1", "256.1.1.1", "08.8.8.8", "::1", "8.8.8", null])
    assert.ok(!isPublicIpv4(ip), String(ip));
  assert.ok(isFreeToUse("lukas-minecraft") && !isFreeToUse("admin") && !isFreeToUse("axo-client-team"));
});

test("Servernamen: ohne offenen Port führt der Name über AxoClient zum Server", async () => {
  const { dns, set, anna, ben, service } = await namesService();
  const tunnel = "a".repeat(52) + ".link.axoclient.app";
  const put = body => anna.send("PUT", "/names/a", { name: "anna", ...body });
  const resolve = () => ben.send("GET", "/names/anna");
  try {
    assert.equal((await put({})).code, "name_unreachable");
    assert.equal((await put({ tunnel: "a.example.org" })).code, "invalid_request");
    assert.equal((await put({ tunnel })).status, 200);
    assert.equal(dns.records.length, 0);
    assert.equal((await resolve()).data.tunnel, tunnel);
    assert.equal((await service.call("GET", "/v2/names/anna")).status, 401);
    assert.equal((await set(ben, "x", "anna")).code, "name_taken");

    // Der Port ist zu: es bleibt beim Weg über AxoClient. Geht er auf, gilt für alle der direkte.
    assert.equal((await put({ tunnel, ip: "8.8.4.4", port: 25999 })).data.ip, "");
    assert.equal((await put({ ip: "8.8.4.4", port: 25999 })).code, "name_unreachable");
    assert.equal((await put({ tunnel, ip: "8.8.4.4", port: 25565 })).data.ip, "8.8.4.4");
    assert.equal(dns.records.length, 1);
    assert.equal((await resolve()).status, 404);
    assert.equal((await put({ tunnel })).status, 200);
    assert.equal(dns.records.length, 0);

    // Wieder nur mit Einladung: der Name bleibt reserviert, führt aber nirgends hin
    assert.equal((await put({})).status, 200);
    assert.equal((await resolve()).status, 404);
    await put({ tunnel });
    assert.equal((await put({ name: "anna2", tunnel })).status, 200);
    assert.equal((await resolve()).status, 404);
    await anna.send("DELETE", "/names/a");
    assert.equal((await ben.send("GET", "/names/anna2")).status, 404);
  } finally {
    dns.restore();
  }
});

test("Servernamen: Fehler bei Cloudflare lassen nichts halb stehen, Verwaistes wird nachgeholt", async () => {
  const { dns, set, anna, ben, service, db } = await namesService();
  try {
    dns.error = 81045;
    assert.equal((await set(anna, "a", "anna")).code, "names_full");
    assert.equal((await db.prepare("SELECT COUNT(*) AS n FROM server_names").first()).n, 0);
    dns.error = null;
    await set(anna, "a", "anna");
    await set(ben, "b", "ben");

    // Freigegeben ist ein Name erst, wenn auch seine Einträge weg sind
    dns.error = 1000;
    assert.equal((await anna.send("DELETE", "/names/a")).status, 200);
    assert.equal((await anna.send("GET", "/names")).data.names.length, 0);
    dns.error = null;
    assert.equal((await set(ben, "c", "anna")).code, "name_taken");
    await cleanUpNames(service.env, db);
    assert.deepEqual(dns.targets().map(([, name]) => name), ["ben.play.axoclient.app"]);
    assert.equal((await set(ben, "c", "anna")).status, 200);

    // Konto löschen gibt alles frei, lange Abwesenheit auch
    await ben.send("DELETE", "/me");
    await cleanUpNames(service.env, db);
    assert.equal(dns.records.length, 0);
    await set(anna, "a", "anna");
    await cleanUpNames(service.env, db, Date.now() + 59 * DAY);
    assert.equal(dns.records.length, 1);
    await cleanUpNames(service.env, db, Date.now() + 61 * DAY);
    assert.equal(dns.records.length, 0);
  } finally {
    dns.restore();
  }
});

test("Servernamen ohne Token: AxoClient bietet sie nicht an", async () => {
  const anna = await (await createService()).player("Anna");
  assert.equal((await anna.send("GET", "/names")).data.available, false);
  assert.equal((await anna.send("PUT", "/names/a", { name: "anna", ip: "8.8.4.4", port: 25565 })).code, "names_unavailable");
});
