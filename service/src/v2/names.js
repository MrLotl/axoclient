// Namen für Minecraft-Server: <name>.play.axoclient.app zeigt auf die IP des Servers. Der Dienst trägt dafür bei Cloudflare
// einen A-Eintrag ein und, wenn der Server nicht auf dem Standard-Port läuft, einen SRV-Eintrag mit dem Port.
// Ohne offenen Port gibt es keinen Eintrag. Dann führt der Name über AxoClient zum Server, und nur Spieler mit AxoClient kommen hin.
//
// Einrichtung einmalig: API-Token mit der Vorlage "Edit zone DNS" nur für axoclient.app anlegen und als Secret hinterlegen:
// npx wrangler secret put DNS_TOKEN. Die Domain der Namen steht in wrangler.toml (NAME_DOMAIN).

import { DAY, MAX_NAMES, NAME_IDLE_DAYS, RESERVED_NAMES, RESERVED_PARTS, SERVER_ID, SERVER_NAME, TUNNEL_ADDRESS } from "../constants.js";
import { json, need } from "../http.js";
import { isString } from "../util.js";

const MINECRAFT_PORT = 25565;
const CHECK_MILLIS = 5000;
/** Kurz, damit eine neue IP schnell überall ankommt. */
const TTL = 60;
/** Je Name sind es vier Anfragen an Cloudflare, erlaubt sind 50 je Aufruf. */
const MAX_REMOVED_PER_RUN = 8;

const isConfigured = env => Boolean(env.NAME_DOMAIN && env.DNS_TOKEN);

async function cloudflare(env, method, path, body) {
  let response;
  let answer = null;
  try {
    response = await fetch("https://api.cloudflare.com/client/v4" + path, {
      method,
      headers: { Authorization: "Bearer " + env.DNS_TOKEN, "Content-Type": "application/json" },
      body: body ? JSON.stringify(body) : undefined
    });
    answer = await response.json();
  } catch (error) {
    console.error("DNS", path, error);
  }
  if (response?.ok && answer?.success)
    return answer.result;
  const codes = (answer?.errors ?? []).map(error => error.code);
  console.error("DNS", response?.status, JSON.stringify(answer?.errors));
  need(!codes.includes(81045), 503, "names_full", "Es sind gerade keine Namen mehr frei.");
  need(false, 502, "names_failed", "Der Eintrag bei Cloudflare hat nicht geklappt.");
}

let zone = null;

async function zoneOf(env) {
  const domain = env.NAME_DOMAIN.split(".").slice(-2).join(".");
  if (zone?.domain !== domain) {
    const [found] = await cloudflare(env, "GET", "/zones?name=" + domain);
    need(found, 502, "names_failed", "Das Token kennt die Domain nicht.");
    zone = { domain, id: found.id };
  }
  return zone.id;
}

/** Ersetzt alle Einträge eines Namens in einem Schritt. Ohne Ziel verschwinden sie. */
async function writeRecords(env, name, target) {
  const host = `${name}.${env.NAME_DOMAIN}`;
  const service = "_minecraft._tcp." + host;
  const records = `/zones/${await zoneOf(env)}/dns_records`;
  const old = (await Promise.all([host, service].map(entry => cloudflare(env, "GET", `${records}?name.exact=${entry}`)))).flat();
  const posts = target ? [{ type: "A", name: host, content: target.ip, ttl: TTL, proxied: false }] : [];
  if (target && target.port !== MINECRAFT_PORT)
    posts.push({ type: "SRV", name: service, ttl: TTL, data: { priority: 0, weight: 0, port: target.port, target: host } });
  if (old.length || posts.length)
    await cloudflare(env, "POST", records + "/batch", { deletes: old.map(({ id }) => ({ id })), posts });
}

/** Nur Adressen, die es im Internet wirklich gibt: kein Heimnetz, kein eigener PC, keine reservierten Bereiche. */
export function isPublicIpv4(ip) {
  if (!isString(ip, /^\d{1,3}(\.\d{1,3}){3}$/))
    return false;
  const [a, b, c, d] = ip.split(".").map(Number);
  if ([a, b, c, d].some(part => part > 255) || ip !== [a, b, c, d].join("."))
    return false;
  return !(a === 0 || a === 10 || a === 127 || a >= 224
    || (a === 100 && b >= 64 && b <= 127) || (a === 169 && b === 254) || (a === 172 && b >= 16 && b <= 31)
    || (a === 192 && (b === 168 || (b === 0 && (c === 0 || c === 2)))) || (a === 198 && (b === 18 || b === 19 || (b === 51 && c === 100)))
    || (a === 203 && b === 0 && c === 113));
}

export function isFreeToUse(name) {
  return !RESERVED_NAMES.includes(name) && !RESERVED_PARTS.some(part => name.replaceAll("-", "").includes(part));
}

/** Kommt von außen jemand auf den Port? Genau das müssen später auch die Mitspieler können. */
async function isReachable(env, ip, port) {
  // Das Modul gibt es nur bei Cloudflare, die Tests bringen ihren eigenen Ersatz mit
  const connect = env.CONNECT ?? (await import("cloudflare:sockets")).connect;
  let socket = null;
  let timer;
  try {
    socket = connect({ hostname: ip, port });
    const late = new Promise((_, reject) => { timer = setTimeout(() => reject(new Error("timeout")), CHECK_MILLIS); });
    await Promise.race([socket.opened, late]);
    return true;
  } catch {
    return false;
  } finally {
    clearTimeout(timer);
    socket?.closed?.catch(() => { });
    socket?.close()?.catch?.(() => { });
  }
}

const view = (env, row) => ({ server: row.server, name: row.name, address: `${row.name}.${env.NAME_DOMAIN}`, ip: row.ip, port: row.port, tunnel: row.tunnel ?? null });

const ownName = (db, me, server) => db.prepare("SELECT * FROM server_names WHERE uuid = ?1 AND server = ?2").bind(me, server).first();

/** GET /v2/names: eigene Namen. Zugleich das Lebenszeichen, ohne das ein Name nach einer Weile wieder frei wird. */
export async function v2Names({ env, db, me }) {
  const now = Date.now();
  await db.prepare("UPDATE server_names SET used = ?2 WHERE uuid = ?1 AND used < ?3").bind(me, now, now - DAY).run();
  const { results } = await db.prepare("SELECT * FROM server_names WHERE uuid = ?1 ORDER BY name").bind(me).all();
  return json({ available: isConfigured(env), domain: env.NAME_DOMAIN ?? null, max: MAX_NAMES, names: results.map(row => view(env, row)) });
}

/** GET /v2/names/{name}: Zugang über AxoClient. Mit offenem Port braucht es ihn nicht, dann genügt der Name im DNS. */
export async function v2ResolveName({ db }, name) {
  const row = await db.prepare("SELECT ip, tunnel FROM server_names WHERE name = ?1 AND uuid != ''").bind(name).first();
  need(row?.tunnel && !row.ip, 404, "not_found");
  return json({ tunnel: row.tunnel });
}

/**
 * PUT /v2/names/{server} { name, ip?, port?, tunnel? }: Namen vergeben, umbenennen oder auf eine neue Adresse zeigen lassen.
 * Einen neuen Namen gibt es nur für einen Server, der von außen oder für alle über AxoClient (tunnel) erreichbar ist.
 */
export async function v2SetName({ env, db, me, body }, server) {
  need(isConfigured(env), 503, "names_unavailable", "Auf dem Dienst fehlen DNS_TOKEN oder NAME_DOMAIN.");
  const { name, tunnel = null } = body;
  let { ip = null, port = null } = body;
  need(isString(server, SERVER_ID), 400, "invalid_request");
  need(isString(name, SERVER_NAME) && !name.includes("--"), 400, "name_invalid");
  need(tunnel === null || isString(tunnel, TUNNEL_ADDRESS), 400, "invalid_request");
  if (ip === null) {
    ip = "";
    port = 0;
  } else {
    need(isPublicIpv4(ip), 400, "name_address");
    need(Number.isInteger(port) && port >= 1024 && port <= 65535, 400, "invalid_request");
  }

  const current = await ownName(db, me, server);
  const renamed = current?.name !== name;
  need(!renamed || ip || tunnel, 409, "name_unreachable");
  if (!renamed && current.ip === ip && current.port === port && (current.tunnel ?? null) === tunnel)
    return json(view(env, current));

  const now = Date.now();
  if (renamed) {
    need(isFreeToUse(name), 409, "name_taken");
    const { owner } = await db.prepare("SELECT uuid AS owner FROM server_names WHERE name = ?1").bind(name).first() ?? {};
    need(owner === undefined, 409, "name_taken");
  }
  // Ein Eintrag im DNS führt jeden direkt zum Server. Geht das nicht, bleibt der Weg über AxoClient.
  if (ip && (renamed || !current.ip) && !await isReachable(env, ip, port)) {
    need(tunnel, 409, "name_unreachable");
    ip = "";
    port = 0;
  }
  if (renamed) {
    // Rest eines Umbenennens, das mittendrin abgebrochen ist
    if (current)
      await abandon(db, "uuid = ?1 AND server = ?2", me, "~" + server).run();
    // Erst reservieren, dann eintragen: so gewinnt bei gleichzeitigen Anfragen genau eine. Das Limit prüft derselbe Befehl.
    const { meta } = await db.prepare(
      "INSERT INTO server_names (name, uuid, server, ip, port, created, used, tunnel) SELECT ?1, ?2, ?3, ?4, ?5, ?6, ?6, ?8 " +
      "WHERE (SELECT COUNT(*) FROM server_names WHERE uuid = ?2 AND server != ?3) < ?7 ON CONFLICT(name) DO NOTHING"
    ).bind(name, me, current ? "~" + server : server, ip, port, now, MAX_NAMES + (current ? 1 : 0), tunnel).run();
    if (!meta.changes)
      need(await db.prepare("SELECT 1 AS taken FROM server_names WHERE name = ?1").bind(name).first(), 409, "names_limit");
    need(meta.changes, 409, "name_taken");
  }

  try {
    if (ip || current?.ip)
      await writeRecords(env, name, ip ? { ip, port } : null);
  } catch (error) {
    if (renamed)
      await db.prepare("DELETE FROM server_names WHERE name = ?1 AND uuid = ?2").bind(name, me).run();
    throw error;
  }

  if (current && renamed)
    await db.batch([
      abandon(db, "name = ?1", current.name),
      db.prepare("UPDATE server_names SET server = ?2 WHERE name = ?1").bind(name, server)
    ]);
  else
    await db.prepare("UPDATE server_names SET ip = ?2, port = ?3, used = ?4, tunnel = ?5 WHERE name = ?1").bind(name, ip, port, now, tunnel).run();
  if (current && renamed)
    await removeAbandoned(env, db);
  return json(view(env, { server, name, ip, port, tunnel }));
}

/** DELETE /v2/names/{server}: Namen freigeben. */
export async function v2DeleteName({ env, db, me }, server) {
  const current = await ownName(db, me, server);
  if (current) {
    await abandon(db, "name = ?1", current.name).run();
    await removeAbandoned(env, db);
  }
  return json({ ok: true });
}

/**
 * Löst Namen von ihrem Besitzer. Vergeben lassen sie sich erst wieder, wenn auch ihre Einträge bei Cloudflare weg sind:
 * sonst könnte der neue Besitzer Spieler des alten bekommen. Klappt das nicht sofort, holt es das tägliche Aufräumen nach.
 */
export function abandon(db, where, ...values) {
  return db.prepare(`UPDATE server_names SET uuid = '', server = name, ip = '', tunnel = NULL, used = 0 WHERE ${where}`).bind(...values);
}

export async function removeAbandoned(env, db) {
  if (!isConfigured(env))
    return;
  const { results } = await db.prepare("SELECT name FROM server_names WHERE uuid = '' LIMIT ?1").bind(MAX_REMOVED_PER_RUN).all();
  for (const { name } of results) {
    try {
      await writeRecords(env, name, null);
      await db.prepare("DELETE FROM server_names WHERE name = ?1 AND uuid = ''").bind(name).run();
    } catch (error) {
      console.error("Name bleibt vorerst belegt", name, error);
    }
  }
}

/** Täglich: Namen freigeben, deren Besitzer AxoClient lange nicht mehr gestartet hat. */
export async function cleanUpNames(env, db, now = Date.now()) {
  await abandon(db, "uuid != '' AND used < ?1", now - NAME_IDLE_DAYS * DAY).run();
  await removeAbandoned(env, db);
}
