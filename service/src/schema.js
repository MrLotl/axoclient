// Tabellen der Datenbank. Jede Änderung ist ein eigener Schritt; welche schon gelaufen sind, steht in "meta".
// Beim Kaltstart kostet das nur eine kleine Abfrage statt aller CREATE/ALTER-Befehle.

const BASE = [
  "CREATE TABLE IF NOT EXISTS users (uuid TEXT PRIMARY KEY, name TEXT NOT NULL, last_seen INTEGER NOT NULL)",
  "CREATE INDEX IF NOT EXISTS users_last_seen ON users (last_seen)",
  "CREATE TABLE IF NOT EXISTS tokens (hash TEXT PRIMARY KEY, uuid TEXT NOT NULL, created INTEGER NOT NULL)",
  "CREATE TABLE IF NOT EXISTS status (uuid TEXT PRIMARY KEY, server TEXT, version TEXT, updated INTEGER NOT NULL)",
  "CREATE TABLE IF NOT EXISTS friends (owner TEXT NOT NULL, friend TEXT NOT NULL, created INTEGER NOT NULL, " +
  "PRIMARY KEY (owner, friend))",
  "CREATE INDEX IF NOT EXISTS friends_friend ON friends (friend)",
  "CREATE TABLE IF NOT EXISTS sessions (id INTEGER PRIMARY KEY AUTOINCREMENT, uuid TEXT NOT NULL, server TEXT, " +
  "instance TEXT, started INTEGER NOT NULL, ended INTEGER NOT NULL)",
  "CREATE INDEX IF NOT EXISTS sessions_uuid ON sessions (uuid, ended)",
  "CREATE INDEX IF NOT EXISTS sessions_server ON sessions (server, ended)",
  "CREATE TABLE IF NOT EXISTS notifications (id INTEGER PRIMARY KEY AUTOINCREMENT, recipient TEXT NOT NULL, " +
  "kind TEXT NOT NULL, sender TEXT, text TEXT, server TEXT, version TEXT, created INTEGER NOT NULL, " +
  "read INTEGER NOT NULL DEFAULT 0)",
  "CREATE INDEX IF NOT EXISTS notifications_recipient ON notifications (recipient, created)",
  "CREATE TABLE IF NOT EXISTS admins (uuid TEXT PRIMARY KEY, name TEXT NOT NULL, added_by TEXT NOT NULL, " +
  "created INTEGER NOT NULL)",
  "CREATE TABLE IF NOT EXISTS cape_images (id TEXT PRIMARY KEY, name TEXT NOT NULL, png BLOB NOT NULL, " +
  "uploader TEXT NOT NULL, created INTEGER NOT NULL)",
  "CREATE TABLE IF NOT EXISTS capes (uuid TEXT PRIMARY KEY, cape TEXT NOT NULL)",
  "CREATE TABLE IF NOT EXISTS shares (id INTEGER PRIMARY KEY AUTOINCREMENT, sender TEXT NOT NULL, " +
  "recipient TEXT NOT NULL, kind TEXT NOT NULL, title TEXT NOT NULL, payload TEXT NOT NULL, created INTEGER NOT NULL)",
  "CREATE INDEX IF NOT EXISTS shares_recipient ON shares (recipient, created)",
  "CREATE INDEX IF NOT EXISTS shares_sender ON shares (sender, created)",
  "CREATE TABLE IF NOT EXISTS blocks (owner TEXT NOT NULL, blocked TEXT NOT NULL, created INTEGER NOT NULL, " +
  "PRIMARY KEY (owner, blocked))",
  "CREATE INDEX IF NOT EXISTS blocks_blocked ON blocks (blocked)",
  "CREATE TABLE IF NOT EXISTS inbox (id TEXT PRIMARY KEY, sender TEXT NOT NULL, recipient TEXT NOT NULL, " +
  "kind TEXT NOT NULL, title TEXT NOT NULL, payload TEXT NOT NULL, created INTEGER NOT NULL, expires INTEGER NOT NULL)",
  "CREATE INDEX IF NOT EXISTS inbox_recipient ON inbox (recipient, created)",
  "CREATE INDEX IF NOT EXISTS inbox_sender ON inbox (sender, created)",
  "CREATE TABLE IF NOT EXISTS cape_submissions (id TEXT PRIMARY KEY, uuid TEXT NOT NULL, local_id TEXT NOT NULL, " +
  "name TEXT NOT NULL, png BLOB NOT NULL, created INTEGER NOT NULL)",
  "CREATE INDEX IF NOT EXISTS cape_submissions_uuid ON cape_submissions (uuid)"
];

// Spalten, die nach und nach dazugekommen sind; in bestehenden Datenbanken gibt es sie teils schon.
const ADDED_COLUMNS = [
  ["status", "instance TEXT"],
  ["cape_images", "owner TEXT"],
  ["tokens", "device TEXT"],
  ["status", "state TEXT"],
  ["status", "since INTEGER"],
  ["notifications", "data TEXT"],
  ["cape_images", "local_id TEXT"],
  ["status", "ttl INTEGER"],
  ["tokens", "used INTEGER"]
];

const STEP_1 = [
  "CREATE INDEX IF NOT EXISTS users_name ON users (name COLLATE NOCASE)",
  "CREATE INDEX IF NOT EXISTS tokens_uuid ON tokens (uuid)",
  "CREATE INDEX IF NOT EXISTS tokens_created ON tokens (created)",
  "CREATE INDEX IF NOT EXISTS notifications_sender ON notifications (sender, kind, created)",
  "CREATE INDEX IF NOT EXISTS cape_images_owner ON cape_images (owner, local_id)",
  "CREATE TABLE IF NOT EXISTS messages (id INTEGER PRIMARY KEY AUTOINCREMENT, channel TEXT NOT NULL, sender TEXT NOT NULL, " +
  "text TEXT NOT NULL, created INTEGER NOT NULL)",
  "CREATE INDEX IF NOT EXISTS messages_channel ON messages (channel, id)",
  "CREATE INDEX IF NOT EXISTS messages_sender ON messages (sender, created)",
  "CREATE INDEX IF NOT EXISTS messages_created ON messages (created)",
  "CREATE TABLE IF NOT EXISTS chat_reads (uuid TEXT NOT NULL, channel TEXT NOT NULL, last_id INTEGER NOT NULL, " +
  "PRIMARY KEY (uuid, channel))",
  "CREATE TABLE IF NOT EXISTS parties (id TEXT PRIMARY KEY, leader TEXT NOT NULL, address TEXT, minecraft TEXT, " +
  "created INTEGER NOT NULL, updated INTEGER NOT NULL)",
  "CREATE TABLE IF NOT EXISTS party_members (uuid TEXT PRIMARY KEY, party TEXT NOT NULL, joined INTEGER NOT NULL)",
  "CREATE INDEX IF NOT EXISTS party_members_party ON party_members (party, joined)",
  "CREATE TABLE IF NOT EXISTS party_invites (party TEXT NOT NULL, uuid TEXT NOT NULL, sender TEXT NOT NULL, " +
  "created INTEGER NOT NULL, PRIMARY KEY (party, uuid))",
  "CREATE INDEX IF NOT EXISTS party_invites_uuid ON party_invites (uuid)",
  "CREATE TABLE IF NOT EXISTS packs (id TEXT PRIMARY KEY, owner TEXT NOT NULL, name TEXT NOT NULL, revision INTEGER NOT NULL, " +
  "note TEXT, payload TEXT NOT NULL, created INTEGER NOT NULL, updated INTEGER NOT NULL)",
  "CREATE INDEX IF NOT EXISTS packs_owner ON packs (owner)",
  "CREATE TABLE IF NOT EXISTS pack_members (pack TEXT NOT NULL, uuid TEXT NOT NULL, state TEXT NOT NULL, " +
  "revision INTEGER NOT NULL DEFAULT 0, joined INTEGER NOT NULL, PRIMARY KEY (pack, uuid))",
  "CREATE INDEX IF NOT EXISTS pack_members_uuid ON pack_members (uuid)",
  "CREATE TABLE IF NOT EXISTS reports (id TEXT PRIMARY KEY, reporter TEXT NOT NULL, target TEXT NOT NULL, kind TEXT NOT NULL, " +
  "text TEXT, context TEXT, created INTEGER NOT NULL)",
  "CREATE INDEX IF NOT EXISTS reports_reporter ON reports (reporter, created)",
  "CREATE TABLE IF NOT EXISTS bans (uuid TEXT PRIMARY KEY, name TEXT NOT NULL, reason TEXT, until INTEGER, actor TEXT NOT NULL, " +
  "created INTEGER NOT NULL)",
  "CREATE TABLE IF NOT EXISTS admin_log (id INTEGER PRIMARY KEY AUTOINCREMENT, actor TEXT NOT NULL, action TEXT NOT NULL, " +
  "target TEXT, detail TEXT, created INTEGER NOT NULL)"
];

// Ende-zu-Ende-Verschlüsselung und Zwei-Faktor für Admins
const STEP_2 = [
  // Öffentliche Schlüssel je Gerät; "device" ist das Gerät (Token), das ihn zuletzt hochgeladen hat
  "CREATE TABLE IF NOT EXISTS device_keys (uuid TEXT NOT NULL, kid TEXT NOT NULL, device TEXT NOT NULL, agreement TEXT NOT NULL, " +
  "signing TEXT NOT NULL, cert_key TEXT NOT NULL, cert_signature TEXT NOT NULL, cert_expires INTEGER NOT NULL, signature TEXT NOT NULL, " +
  "created INTEGER NOT NULL, updated INTEGER NOT NULL, PRIMARY KEY (uuid, kid))",
  "CREATE INDEX IF NOT EXISTS device_keys_device ON device_keys (device)",
  "CREATE TABLE IF NOT EXISTS admin_totp (uuid TEXT PRIMARY KEY, secret TEXT NOT NULL, confirmed INTEGER, last_step INTEGER NOT NULL, " +
  "failures INTEGER NOT NULL, locked_until INTEGER, created INTEGER NOT NULL)"
];

const MIGRATIONS = [
  async db => {
    await db.batch(BASE.map(sql => db.prepare(sql)));
    const known = {};
    for (const [table, column] of ADDED_COLUMNS) {
      known[table] ??= new Set((await db.prepare(`PRAGMA table_info(${table})`).all()).results.map(row => row.name));
      if (!known[table].has(column.split(" ")[0]))
        await addColumn(db, table, column);
    }
    await db.batch(STEP_1.map(sql => db.prepare(sql)));
  },
  async db => {
    // Neue Nachrichten stehen verschlüsselt in "body"; "text" bleibt nur für ältere, die nach 30 Tagen verschwinden
    await addColumn(db, "messages", "body TEXT");
    // Bis wann dieses Gerät Admin-Aktionen ausführen darf (nach Eingabe des Zwei-Faktor-Codes)
    await addColumn(db, "tokens", "elevated INTEGER");
    await db.batch(STEP_2.map(sql => db.prepare(sql)));
  },
  async db => {
    // Pakete und geteilte Instanzen Ende-zu-Ende verschlüsselt: "payload" enthält dann einen Umschlag statt Klartext
    await addColumn(db, "inbox", "sealed INTEGER");
    await addColumn(db, "packs", "sealed INTEGER");
  },
  // Namen für Minecraft-Server. Ohne "uuid" wartet ein Name nur noch darauf, dass seine DNS-Einträge verschwinden
  db => db.batch([
    "CREATE TABLE IF NOT EXISTS server_names (name TEXT PRIMARY KEY, uuid TEXT NOT NULL, server TEXT NOT NULL, ip TEXT NOT NULL, " +
    "port INTEGER NOT NULL, created INTEGER NOT NULL, used INTEGER NOT NULL)",
    "CREATE UNIQUE INDEX IF NOT EXISTS server_names_owner ON server_names (uuid, server)"
  ].map(sql => db.prepare(sql))),

  // Zugang über AxoClient für Namen, deren Server keinen offenen Port hat
  db => addColumn(db, "server_names", "tunnel TEXT")
];

/** Läuft gleichzeitig eine zweite Worker-Instanz, kann die Spalte inzwischen da sein. */
async function addColumn(db, table, column) {
  try {
    await db.prepare(`ALTER TABLE ${table} ADD COLUMN ${column}`).run();
  } catch (error) {
    if (!/duplicate column/i.test(error.message))
      throw error;
  }
}

let ready = null;
let readyFor = null;

/** Einmal je Worker-Instanz prüfen, ob die Datenbank aktuell ist. */
export function ensureSchema(db) {
  // Nur die Tests haben mehrere Datenbanken in einer Instanz
  if (!ready || readyFor !== db) {
    readyFor = db;
    ready = migrate(db).catch(error => { ready = null; throw error; });
  }
  return ready;
}

async function migrate(db) {
  let version = 0;
  try {
    version = (await db.prepare("SELECT value FROM meta WHERE key = 'schema'").first())?.value ?? 0;
  } catch (error) {
    if (!/no such table/i.test(error.message))
      throw error;
    await db.prepare("CREATE TABLE IF NOT EXISTS meta (key TEXT PRIMARY KEY, value INTEGER NOT NULL)").run();
  }
  for (; version < MIGRATIONS.length; version++) {
    await MIGRATIONS[version](db);
    await db.prepare(
      "INSERT INTO meta (key, value) VALUES ('schema', ?1) ON CONFLICT(key) DO UPDATE SET value = MAX(value, excluded.value)"
    ).bind(version + 1).run();
  }
}
