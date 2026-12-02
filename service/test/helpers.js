// Testumgebung ohne Cloudflare: D1 über node:sqlite, Durable Objects als einfache Nachbildung

import { DatabaseSync } from "node:sqlite";
import worker from "../src/index.js";
import { sha256 } from "../src/util.js";

class Statement {
  constructor(database, sql, values = []) {
    this.database = database;
    this.sql = sql;
    this.values = values;
  }

  bind(...values) {
    if (values.some(value => value === undefined))
      throw new Error("D1_TYPE_ERROR: undefined in " + this.sql);
    return new Statement(this.database, this.sql,
      values.map(value => value instanceof ArrayBuffer ? new Uint8Array(value) : typeof value === "boolean" ? Number(value) : value));
  }

  run_() {
    this.database.queries++;
    const statement = this.database.sqlite.prepare(this.sql);
    // SQLite nummeriert ?1, ?2 …; node:sqlite will die Werte in dieser Reihenfolge
    if (/^\s*(SELECT|PRAGMA)|RETURNING/i.test(this.sql))
      return { results: statement.all(...this.values).map(row => ({ ...row })), meta: { changes: 0 } };
    const { changes } = statement.run(...this.values);
    return { results: [], meta: { changes: Number(changes) } };
  }

  async all() {
    return this.run_();
  }

  async run() {
    return this.run_();
  }

  async first() {
    return this.run_().results[0] ?? null;
  }
}

export class Database {
  constructor() {
    this.sqlite = new DatabaseSync(":memory:");
    this.queries = 0;
  }

  prepare(sql) {
    return new Statement(this, sql);
  }

  async batch(statements) {
    this.sqlite.exec("BEGIN");
    try {
      const results = statements.map(statement => statement.run_());
      this.sqlite.exec("COMMIT");
      return results;
    } catch (error) {
      this.sqlite.exec("ROLLBACK");
      throw error;
    }
  }
}

/** Merkt sich, was an welchen Spieler gepusht wurde. */
class FakePush {
  constructor() {
    this.sent = [];
  }

  idFromName(name) {
    return name;
  }

  get(uuid) {
    return {
      fetch: async (url, init) => {
        this.sent.push({ uuid, path: new URL(url).pathname, message: init?.body ? JSON.parse(init.body) : null });
        return new Response(null, { status: 204 });
      }
    };
  }
}

export const OWNER = "f".repeat(32);

export async function createService(vars = {}) {
  const env = { DB: new Database(), PUSH: new FakePush(), OWNER_UUID: OWNER, ...vars };
  const execution = { waitUntil() { } };
  const call = (method, path, { token, body, headers = {} } = {}) => worker.fetch(new Request("https://service" + path, {
    method,
    headers: {
      ...(token ? { Authorization: "Bearer " + token } : {}),
      ...(body && !(body instanceof FormData) ? { "Content-Type": "application/json" } : {}),
      ...headers
    },
    body: body == null ? undefined : body instanceof FormData ? body : JSON.stringify(body)
  }), env, execution);
  await call("GET", "/v2/health");

  let count = 0;
  return {
    env,
    call,
    worker,
    /** Spieler mit Token anlegen, ohne Zertifikat */
    async player(name, uuid = (++count).toString(16).padStart(32, "0")) {
      const token = count.toString(16).padStart(2, "0").repeat(32).slice(0, 62) + uuid.slice(-2);
      const now = Date.now();
      await env.DB.prepare("INSERT INTO users (uuid, name, last_seen) VALUES (?1, ?2, ?3)").bind(uuid, name, now).run();
      await env.DB.prepare("INSERT INTO tokens (hash, uuid, created, device, used) VALUES (?1, ?2, ?3, 'PC', ?3)")
        .bind(await sha256(token), uuid, now).run();
      const send = async (method, path, body) => {
        const response = await call(method, "/v2" + path, { token, body });
        const text = await response.text();
        return { status: response.status, data: text ? JSON.parse(text) : null, code: text ? JSON.parse(text).error?.code : null };
      };
      /** Admin-Aktionen freischalten, als wäre der Zwei-Faktor-Code eingegeben */
      const elevate = () => env.DB.prepare("UPDATE tokens SET elevated = ?2 WHERE uuid = ?1").bind(uuid, Date.now() + 3_600_000).run();
      return { uuid, name, token, send, elevate, sync: async () => (await send("GET", "/sync")).data };
    },
    async befriend(a, b) {
      await a.send("POST", "/friends/requests", { uuid: b.uuid });
      await b.send("POST", "/friends/" + a.uuid);
    }
  };
}

/** Kleinstes PNG, das die Prüfung besteht: nur Kopf mit Breite und Höhe */
export function png(width = 64, height = 32) {
  const bytes = new Uint8Array(40);
  bytes.set([0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a]);
  const view = new DataView(bytes.buffer);
  view.setUint32(16, width);
  view.setUint32(20, height);
  return bytes;
}

export function capeForm(name, localId) {
  const form = new FormData();
  form.set("name", name);
  form.set("localId", localId);
  form.set("file", new Blob([png()], { type: "image/png" }), "cape.png");
  return form;
}
