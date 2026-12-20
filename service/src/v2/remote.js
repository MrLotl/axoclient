// Fernsteuerung: /v2/remote/<raum>?role=host|client (WebSocket), siehe remote-room.js

import { authenticateV2 } from "../auth.js";
import { need } from "../http.js";
import { limitByUser } from "../limits.js";

const base64Url = text => Uint8Array.from(atob(text.replaceAll("-", "+").replaceAll("_", "/")), char => char.charCodeAt(0));

/** Der Raum heißt nach dem Hash eines Schlüssels. Nur wer ihn kennt, darf dort als Server auftreten. */
async function ownsRoom(request, room) {
  const token = request.headers.get("Authorization")?.match(/^Bearer ([A-Za-z0-9_-]{43})$/)?.[1];
  if (!token)
    return false;
  const hash = new Uint8Array(await crypto.subtle.digest("SHA-256", base64Url(token)));
  return [...hash].map(byte => byte.toString(16).padStart(2, "0")).join("") === room;
}

export async function v2Remote({ env, db, request, url }, room) {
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
  return env.REMOTE.get(env.REMOTE.idFromName(room)).fetch(forwarded);
}
