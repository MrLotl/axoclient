// Echtzeit-Kanal (Emotes und offene Welten): der Launcher verbindet sich per WebSocket, solange auf einem Server gespielt
// wird. Je Server gibt es einen Raum (Durable Object). Was ein Spieler schickt, bekommen alle anderen im Raum.

import { UUID } from "./constants.js";
import { cleanText, isString, parseJson } from "./util.js";

const EMOTE_ID = /^[a-z0-9_]{1,32}$/;
/** Eigene (importierte) Emotes: "c_" und 12 Hex-Zeichen aus dem Hash der Animation. */
const CUSTOM_EMOTE_ID = /^c_[0-9a-f]{12}$/;
const ANIMATION_KEY = /^[\w .:-]{1,64}$/;
const EMOTE_INTERVAL = 800;      // höchstens so oft je Spieler
const CUSTOM_INTERVAL = 3000;    // Emotes mit mitgeschickter Animation seltener
const MAX_ANIM = 200000;         // Zeichen der mitgeschickten Animation (JSON-Text), wie EmoteLibrary.MaxAnimationChars
const WORLD_INTERVAL = 2000;     // Welt-Infos höchstens so oft je Spieler
const MAX_WORLD = 40000;         // Zeichen der Welt-Infos (Version, Loader, Mods)

/**
 * Ein Raum je Server. Nutzt die Hibernation-API: schlafende Räume kosten nichts, Verbindungen bleiben bestehen.
 * Nachrichten vom Launcher:
 *   { "type": "emote", "emote": "wave" } bzw. "emote": null zum Abbrechen; eigene Emotes ("c_…") mit
 *   "anim" (Animation als JSON-Text) und "animation" (Name darin).
 *   { "type": "world", "info": { minecraft, loader, mods: [...] } } vom Gastgeber einer offenen Welt; der Raum merkt
 *   sich das und schickt es jedem, der neu dazukommt (z. B. ein Freund, der vor dem Nachjoinen prüft, was ihm fehlt).
 * An die anderen: { "type": "emote", "uuid": "...", "emote": ..., "anim"?, "animation"?, "at": <ms> } bzw.
 * { "type": "world", "uuid": "...", "info": {...} }.
 * Mit ?peek=1 wird nur zugehört (kein Senden, ersetzt keine laufende Verbindung desselben Spielers).
 */
export class LiveRoom {
  constructor(ctx, env) {
    this.ctx = ctx;
    this.env = env;
    // "ping" beantwortet Cloudflare selbst, ohne den Raum aufzuwecken
    this.ctx.setWebSocketAutoResponse(new WebSocketRequestResponsePair("ping", "pong"));
  }

  async fetch(request) {
    const uuid = request.headers.get("X-AxoClient-Uuid");
    if (!isString(uuid, UUID))
      return new Response("Nicht angemeldet", { status: 401 });
    const peek = new URL(request.url).searchParams.get("peek") === "1";
    const tag = peek ? "peek:" + uuid : uuid;
    // Höchstens eine Verbindung je Spieler und Raum: alte schließen
    for (const old of this.ctx.getWebSockets(tag))
      try { old.close(1000, "replaced"); } catch { /* schon zu */ }
    const [client, server] = Object.values(new WebSocketPair());
    this.ctx.acceptWebSocket(server, [tag]);
    server.serializeAttachment({ uuid, peek, last: 0, lastCustom: 0, lastWorld: 0 });
    // Bekannte offene Welten gleich mitgeben; Einträge ohne Gastgeber im Raum sind Überbleibsel
    const worlds = await this.ctx.storage.list({ prefix: "world:" });
    for (const [key, out] of worlds) {
      const host = key.slice("world:".length);
      if (!this.isPresent(host)) {
        await this.ctx.storage.delete(key);
        continue;
      }
      try { server.send(out); } catch { /* Verbindung gerade weg */ }
    }
    return new Response(null, { status: 101, webSocket: client });
  }

  isPresent(uuid, except = null) {
    return this.ctx.getWebSockets(uuid).some(socket => socket !== except && socket.readyState === WebSocket.OPEN);
  }

  async webSocketMessage(ws, message) {
    if (typeof message !== "string" || message.length > MAX_ANIM + 1024)
      return;
    const state = ws.deserializeAttachment() ?? {};
    if (state.peek)
      return;
    const data = parseJson(message);
    if (data?.type === "world")
      return this.world(ws, state, data, message.length);
    if (data?.type !== "emote")
      return;
    const builtin = data.emote === null || isString(data.emote, EMOTE_ID) && !data.emote.startsWith("c_");
    const custom = isString(data.emote, CUSTOM_EMOTE_ID) && typeof data.anim === "string" && data.anim.length <= MAX_ANIM
      && isString(data.animation, ANIMATION_KEY) && parseJson(data.anim) !== null;
    if (!builtin && !custom)
      return;
    const now = Date.now();
    if (data.emote !== null && now - (state.last ?? 0) < EMOTE_INTERVAL)
      return;
    if (custom && now - (state.lastCustom ?? 0) < CUSTOM_INTERVAL)
      return;
    ws.serializeAttachment({ ...state, last: now, lastCustom: custom ? now : state.lastCustom ?? 0 });
    const out = JSON.stringify(custom
      ? { type: "emote", uuid: state.uuid, emote: data.emote, anim: data.anim, animation: data.animation, at: now }
      : { type: "emote", uuid: state.uuid, emote: data.emote, at: now });
    for (const other of this.ctx.getWebSockets())
      if (other !== ws)
        try { other.send(out); } catch { /* Verbindung gerade weg */ }
  }

  /** Welt-Infos des Gastgebers merken (null = Welt geschlossen) und an alle anderen weitergeben. */
  async world(ws, state, data, length) {
    const key = "world:" + state.uuid;
    if (data.info === null) {
      await this.ctx.storage.delete(key);
      return;
    }
    const now = Date.now();
    if (now - (state.lastWorld ?? 0) < WORLD_INTERVAL)
      return;
    const info = data.info;
    if (length > MAX_WORLD || !info || typeof info !== "object" || !Array.isArray(info.mods) || info.mods.length > 300)
      return;
    ws.serializeAttachment({ ...state, lastWorld: now });
    // Nur bekannte Felder weiterreichen
    const mods = info.mods.filter(mod => mod && typeof mod === "object").map(mod => ({
      name: cleanText(mod.name, 60), source: cleanText(mod.source, 16), project: cleanText(mod.project, 64),
      version: cleanText(mod.version, 64) || null, modVersion: cleanText(mod.modVersion, 32) || null
    }));
    const out = JSON.stringify({
      type: "world", uuid: state.uuid, info: { minecraft: cleanText(info.minecraft, 32), loader: cleanText(info.loader, 16), mods }
    });
    await this.ctx.storage.put(key, out);
    for (const other of this.ctx.getWebSockets())
      if (other !== ws)
        try { other.send(out); } catch { /* Verbindung gerade weg */ }
  }

  async webSocketClose(ws, code) {
    await this.leave(ws);
    try { ws.close(code === 1005 || code === 1006 ? 1000 : code, "bye"); } catch { /* schon zu */ }
  }

  async webSocketError(ws) {
    await this.leave(ws);
    try { ws.close(1011, "error"); } catch { /* schon zu */ }
  }

  /** Die Welt verschwindet mit ihrem Gastgeber – außer er ist über eine neuere Verbindung noch da. */
  async leave(ws) {
    const state = ws.deserializeAttachment() ?? {};
    if (!state.peek && state.uuid && !this.isPresent(state.uuid, ws))
      await this.ctx.storage.delete("world:" + state.uuid);
  }
}
