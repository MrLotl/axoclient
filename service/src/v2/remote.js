// WebSockets zwischen zwei Rechnern, siehe remote-room.js:
// /v2/remote/<raum>?role=host|client steuert Server aus der Ferne.
// /v2/tunnel/<raum>?role=host|client bringt einen Server und einen Freund zusammen. Das Spiel selbst läuft danach direkt
// zwischen beiden Rechnern (WebRTC), hier gehen nur die verschlüsselten Nachrichten für den Aufbau durch.

import { authenticateV2 } from "../auth.js";
import { STUN_SERVER, TURN_SECONDS, TURN_SERVER } from "../constants.js";
import { need } from "../http.js";
import { limitByUser } from "../limits.js";

const base64Url = text => Uint8Array.from(atob(text.replaceAll("-", "+").replaceAll("_", "/")), char => char.charCodeAt(0));

/** Der Raum heißt nach dem Hash eines Schlüssels (beim Tunnel nach dessen erster Hälfte, das hält die Adresse kurz). Nur wer ihn kennt, darf dort als Server auftreten. */
async function ownsRoom(request, room) {
  const token = request.headers.get("Authorization")?.match(/^Bearer ([A-Za-z0-9_-]{43})$/)?.[1];
  if (!token)
    return false;
  const hash = new Uint8Array(await crypto.subtle.digest("SHA-256", base64Url(token)));
  return [...hash].map(byte => byte.toString(16).padStart(2, "0")).join("").startsWith(room);
}

export const v2Remote = (context, room) => openRoom(context, room, room);

export const v2Tunnel = (context, room) => openRoom(context, room, "tunnel:" + room, iceServers);

async function openRoom({ env, db, request, url }, room, name, ice = null) {
  need(request.headers.get("Upgrade")?.toLowerCase() === "websocket", 426, "websocket_required");
  need(env.REMOTE, 503, "remote_unavailable");
  const role = url.searchParams.get("role");
  if (role === "host") {
    need(await ownsRoom(request, room), 403, "forbidden");
  } else {
    need(role === "client", 400, "invalid_request");
    // REMOTE_OPEN ist nur für "npm run dev": der Test auf dem eigenen PC braucht keine Anmeldung
    if (env.REMOTE_OPEN !== "1") {
      const { uuid } = await authenticateV2(db, request);
      await limitByUser(env, uuid, "USER");
    }
  }
  const forwarded = new Request(request);
  forwarded.headers.delete("Authorization");
  forwarded.headers.set("X-AxoClient-Role", role);
  forwarded.headers.delete("X-AxoClient-Ice");
  if (ice && role === "client")
    forwarded.headers.set("X-AxoClient-Ice", JSON.stringify(await ice(env)));
  return env.REMOTE.get(env.REMOTE.idFromName(name)).fetch(forwarded);
}

/**
 * Womit sich die beiden Rechner finden: STUN verrät ihnen ihre öffentliche Adresse. Klappt der direkte Weg nicht, leitet TURN
 * die verschlüsselten Pakete weiter. TURN gibt es nur mit TURN_KEY_ID und TURN_KEY_TOKEN, ohne geht eben nur der direkte Weg.
 */
async function iceServers(env) {
  const servers = [STUN_SERVER];
  if (!env.TURN_KEY_ID || !env.TURN_KEY_TOKEN)
    return servers;
  try {
    const response = await fetch(`https://rtc.live.cloudflare.com/v1/turn/keys/${env.TURN_KEY_ID}/credentials/generate-ice-servers`, {
      method: "POST",
      headers: { Authorization: "Bearer " + env.TURN_KEY_TOKEN, "Content-Type": "application/json" },
      body: JSON.stringify({ ttl: TURN_SECONDS }),
      signal: AbortSignal.timeout(4000)
    });
    const turn = response.ok ? (await response.json()).iceServers?.find(server => server.username && server.credential) : null;
    if (turn)
      servers.push(`turn:${encodeURIComponent(turn.username)}:${encodeURIComponent(turn.credential)}@${TURN_SERVER}`);
    else
      console.error("TURN: keine Zugangsdaten, Status " + response.status);
  } catch (error) {
    console.error("TURN nicht erreichbar", error);
  }
  return servers;
}
