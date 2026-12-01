// Push an offene Launcher. Je Spieler gibt es einen PushHub (Durable Object) mit seinen WebSocket-Verbindungen.
// Nachrichten: { "type": "sync" } (bitte neu abgleichen), { "type": "presence", "friend": {…} }, { "type": "chat", "message": {…} }.

import { DAY, DEFAULT_TTL, MAX_PUSH_FANOUT, UUID } from "./constants.js";
import { isString } from "./util.js";

/** Schickt eine Nachricht an alle Geräte dieser Spieler. Läuft nach der Antwort weiter und scheitert leise. */
export function push({ env, execution }, uuids, message) {
  if (!env.PUSH || uuids.length === 0)
    return;
  const body = JSON.stringify(message);
  const work = Promise.allSettled([...new Set(uuids)].slice(0, MAX_PUSH_FANOUT).map(uuid =>
    env.PUSH.get(env.PUSH.idFromName(uuid)).fetch("https://push/send", { method: "POST", body })));
  execution?.waitUntil?.(work);
}

export function pushSync(context, uuids) {
  push(context, uuids, { type: "sync" });
}

/** Alle Verbindungen eines Spielers trennen (z. B. nach einer Sperre oder beim Löschen des Kontos). */
export function disconnect({ env, execution }, uuid) {
  if (!env.PUSH)
    return;
  execution?.waitUntil?.(env.PUSH.get(env.PUSH.idFromName(uuid)).fetch("https://push/close", { method: "POST" }).catch(() => null));
}

/** Gegenseitige Freunde mit offenem Push-Kanal; nur dort lohnt sich eine Nachricht. */
export async function reachableFriends(db, me) {
  const { results } = await db.prepare(
    "SELECT s.uuid FROM friends f JOIN friends g ON g.owner = f.friend AND g.friend = f.owner " +
    "JOIN status s ON s.uuid = f.friend WHERE f.owner = ?1 AND s.ttl > ?2 AND s.updated + s.ttl > ?3 LIMIT ?4"
  ).bind(me, DEFAULT_TTL, Date.now(), MAX_PUSH_FANOUT).all();
  return results.map(row => row.uuid);
}

/**
 * Ein Objekt je Spieler. Die Hibernation-API hält Verbindungen offen, ohne zu kosten. Trennt sich das letzte Gerät,
 * gilt der Spieler sofort als offline – auch wenn der Launcher abstürzt.
 */
export class PushHub {
  constructor(ctx, env) {
    this.ctx = ctx;
    this.env = env;
    this.ctx.setWebSocketAutoResponse(new WebSocketRequestResponsePair("ping", "pong"));
  }

  async fetch(request) {
    const { pathname } = new URL(request.url);
    if (pathname === "/send") {
      const body = await request.text();
      for (const socket of this.ctx.getWebSockets())
        try { socket.send(body); } catch { /* Verbindung gerade weg */ }
      return new Response(null, { status: 204 });
    }
    if (pathname === "/close") {
      for (const socket of this.ctx.getWebSockets())
        try { socket.close(4001, "signed out"); } catch { /* schon zu */ }
      return new Response(null, { status: 204 });
    }
    const uuid = request.headers.get("X-AxoClient-Uuid");
    const device = request.headers.get("X-AxoClient-Device") ?? "";
    if (!isString(uuid, UUID))
      return new Response("Nicht angemeldet", { status: 401 });
    for (const old of this.ctx.getWebSockets(device))
      try { old.close(1000, "replaced"); } catch { /* schon zu */ }
    const [client, server] = Object.values(new WebSocketPair());
    this.ctx.acceptWebSocket(server, [device]);
    server.serializeAttachment({ uuid, opened: Date.now() });
    return new Response(null, { status: 101, webSocket: client });
  }

  /** Vom Launcher kommt nur "ping" (beantwortet Cloudflare selbst). */
  async webSocketMessage() { }

  async webSocketClose(socket, code) {
    try { socket.close(code === 1005 || code === 1006 ? 1000 : code, "bye"); } catch { /* schon zu */ }
    await this.gone(socket);
  }

  async webSocketError(socket) {
    try { socket.close(1011, "error"); } catch { /* schon zu */ }
    await this.gone(socket);
  }

  async gone(socket) {
    const others = this.ctx.getWebSockets().filter(other => other !== socket && other.readyState === WebSocket.OPEN);
    const { uuid } = socket.deserializeAttachment() ?? {};
    if (others.length > 0 || !isString(uuid, UUID))
      return;
    // Kurz warten: ein Wechsel des Netzes verbindet gleich wieder neu
    await this.ctx.storage.put("uuid", uuid);
    await this.ctx.storage.setAlarm(Date.now() + 20_000);
  }

  async alarm() {
    const uuid = await this.ctx.storage.get("uuid");
    if (!uuid || this.ctx.getWebSockets().some(socket => socket.readyState === WebSocket.OPEN))
      return;
    const changed = await this.env.DB.prepare(
      "UPDATE status SET state = 'offline', server = NULL, since = NULL WHERE uuid = ?1 AND state != 'offline' AND ttl > ?2 AND updated > ?3"
    ).bind(uuid, DEFAULT_TTL, Date.now() - DAY).run();
    if (changed.meta?.changes > 0)
      push({ env: this.env, execution: this.ctx }, await reachableFriends(this.env.DB, uuid),
        { type: "presence", friend: { uuid, state: "offline", since: null, join: null } });
  }
}
