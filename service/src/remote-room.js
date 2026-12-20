// Fernsteuerung von Servern: verbindet AxoClient mit dem Server-Programm (src/Agent) auf einem anderen Rechner.
// Je gekoppeltem Rechner gibt es einen Raum (Durable Object). Er reicht nur verschlüsselte Nachrichten weiter; Code und
// Schlüssel kennen allein die beiden Seiten. Tunnel zu Minecraft-Servern (/v2/tunnel) nutzen dieselben Räume für den Aufbau.

import { parseJson } from "./util.js";

const MAX_FRAME = 512 * 1024;
const MAX_CLIENTS = 8;
/** Schließt der Raum damit, ist das Server-Programm gerade nicht verbunden. */
const NO_HOST = 4404;

/**
 * Nachrichten des Server-Programms beginnen mit 4 Byte: der Nummer der Verbindung, für die sie sind. Umgekehrt stellt der
 * Raum die Nummer voran. Text an das Server-Programm kommt vom Raum selbst:
 *   { "type": "hello", "ip": "..." } und { "type": "close", "conn": 1 }
 * Auch AxoClient bekommt am Anfang "hello" mit seiner eigenen Adresse, beim Tunnel dazu "ice" (Adressen für STUN und TURN).
 * Das Server-Programm trennt eine Verbindung mit { "type": "close", "conn": 1 }.
 */
export class RemoteRoom {
  constructor(ctx) {
    this.ctx = ctx;
    this.ctx.setWebSocketAutoResponse(new WebSocketRequestResponsePair("ping", "pong"));
  }

  async fetch(request) {
    const role = request.headers.get("X-AxoClient-Role");
    const [client, server] = Object.values(new WebSocketPair());
    if (role === "host") {
      // Ein neu gestartetes Programm löst das alte ab; dessen verschlüsselte Sitzungen sind damit hinfällig
      for (const old of this.ctx.getWebSockets())
        close(old, old.deserializeAttachment()?.role === "host" ? 1000 : NO_HOST, "replaced");
      this.ctx.acceptWebSocket(server, ["host"]);
      server.serializeAttachment({ role });
      server.send(JSON.stringify({ type: "hello", ip: request.headers.get("CF-Connecting-IP") }));
      return new Response(null, { status: 101, webSocket: client });
    }
    const conn = crypto.getRandomValues(new Uint32Array(1))[0];
    const host = this.host();
    const busy = this.open("client").length >= MAX_CLIENTS;
    this.ctx.acceptWebSocket(server, host && !busy ? ["client", "conn:" + conn] : []);
    server.serializeAttachment({ role: "client", conn });
    if (!host || busy)
      close(server, host ? 4429 : NO_HOST, host ? "busy" : "no host");
    else
      server.send(JSON.stringify({ type: "hello", ip: request.headers.get("CF-Connecting-IP"), ice: parseJson(request.headers.get("X-AxoClient-Ice")) ?? undefined }));
    return new Response(null, { status: 101, webSocket: client });
  }

  open(tag) {
    return this.ctx.getWebSockets(tag).filter(socket => socket.readyState === WebSocket.OPEN);
  }

  host() {
    return this.open("host")[0] ?? null;
  }

  async webSocketMessage(ws, message) {
    const { role, conn } = ws.deserializeAttachment() ?? {};
    if ((typeof message === "string" ? message.length : message.byteLength) > MAX_FRAME)
      return close(ws, 1009, "too big");
    if (role === "client") {
      const host = this.host();
      if (!host)
        return close(ws, NO_HOST, "no host");
      if (typeof message === "string")
        return;
      const framed = new Uint8Array(message.byteLength + 4);
      new DataView(framed.buffer).setUint32(0, conn);
      framed.set(new Uint8Array(message), 4);
      return send(host, framed);
    }
    if (typeof message === "string") {
      let data = null;
      try { data = JSON.parse(message); } catch { /* unlesbar */ }
      if (data?.type === "close" && Number.isInteger(data.conn))
        for (const target of this.open("conn:" + data.conn))
          close(target, 4403, "closed by host");
      return;
    }
    if (message.byteLength <= 4)
      return;
    const target = this.open("conn:" + new DataView(message).getUint32(0))[0];
    if (target)
      send(target, message.slice(4));
  }

  async webSocketClose(ws, code) {
    this.gone(ws);
    close(ws, code === 1005 || code === 1006 ? 1000 : code, "bye");
  }

  async webSocketError(ws) {
    this.gone(ws);
    close(ws, 1011, "error");
  }

  gone(ws) {
    const { role, conn } = ws.deserializeAttachment() ?? {};
    if (role === "client") {
      const host = this.host();
      if (host)
        send(host, JSON.stringify({ type: "close", conn }));
    } else if (!this.open("host").some(other => other !== ws)) {
      for (const client of this.open("client"))
        close(client, NO_HOST, "host gone");
    }
  }
}

function send(socket, data) {
  try { socket.send(data); } catch { /* Verbindung gerade weg */ }
}

function close(socket, code, reason) {
  try { socket.close(code, reason); } catch { /* schon zu */ }
}
