// Für die Mod (wer nutzt AxoClient, welcher Umhang) und die beiden WebSocket-Kanäle

import { MAX_UUIDS, SERVER_ADDRESS, UUID } from "../constants.js";
import { json, need } from "../http.js";
import { activePlayers } from "../shared.js";
import { isString } from "../util.js";

/** { "players": { "<uuid>": { "cape": "<id>" | null } } } – nur aktive AxoClient-Spieler. */
export async function v2Players({ db, body }) {
  const uuids = Array.isArray(body.uuids)
    ? [...new Set(body.uuids.filter(uuid => isString(uuid, UUID)))].slice(0, MAX_UUIDS)
    : [];
  const players = {};
  if (uuids.length > 0)
    for (const row of await activePlayers(db, uuids))
      players[row.uuid] = { cape: row.cape ?? null };
  return json({ players });
}

function roomName(address) {
  const name = address.trim().toLowerCase();
  return name.endsWith(":25565") ? name.slice(0, -6) : name;
}

function requireWebSocket(request) {
  need(request.headers.get("Upgrade")?.toLowerCase() === "websocket", 426, "websocket_required");
}

/** Emotes und offene Welten: ein Raum je Minecraft-Server (/v2/live?server=<adresse>). */
export async function v2Live({ env, request, url, me }) {
  requireWebSocket(request);
  need(env.LIVE, 503, "live_unavailable");
  const server = url.searchParams.get("server") ?? "";
  need(isString(server, SERVER_ADDRESS), 400, "invalid_request");
  const forwarded = new Request(request);
  forwarded.headers.set("X-AxoClient-Uuid", me);
  return env.LIVE.get(env.LIVE.idFromName(roomName(server))).fetch(forwarded);
}

/** Push: eine Verbindung je Gerät, solange der Launcher läuft. */
export async function v2Push({ env, request, me, device }) {
  requireWebSocket(request);
  need(env.PUSH, 503, "push_unavailable");
  const forwarded = new Request(request);
  forwarded.headers.set("X-AxoClient-Uuid", me);
  forwarded.headers.set("X-AxoClient-Device", device);
  return env.PUSH.get(env.PUSH.idFromName(me)).fetch(forwarded);
}
