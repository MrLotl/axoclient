// Tägliches Aufräumen (Cron-Trigger in wrangler.toml): nichts bleibt länger liegen als versprochen,
// auch wenn jemand seinen Launcher nie wieder öffnet.

import { ADMIN_LOG_DAYS, DAY, MESSAGE_DAYS, NOTIFICATION_DAYS, PARTY_IDLE_MILLIS, SESSION_DAYS, SHARE_DAYS, TOKEN_DAYS } from "./constants.js";
import { totpCleanUp } from "./v2/totp.js";

export async function cleanUp(db, now = Date.now()) {
  const before = days => now - days * DAY;
  await db.batch([
    db.prepare("DELETE FROM notifications WHERE created < ?1").bind(before(NOTIFICATION_DAYS)),
    db.prepare("DELETE FROM inbox WHERE expires < ?1").bind(now),
    db.prepare("DELETE FROM shares WHERE created < ?1").bind(before(SHARE_DAYS)),
    db.prepare("DELETE FROM sessions WHERE ended < ?1").bind(before(SESSION_DAYS)),
    db.prepare("DELETE FROM tokens WHERE created < ?1").bind(before(TOKEN_DAYS)),
    db.prepare("DELETE FROM status WHERE updated < ?1").bind(before(7)),
    db.prepare("DELETE FROM messages WHERE created < ?1").bind(before(MESSAGE_DAYS)),
    db.prepare("DELETE FROM chat_reads WHERE NOT EXISTS (SELECT 1 FROM messages m WHERE m.channel = chat_reads.channel)"),
    db.prepare("DELETE FROM party_members WHERE party IN (SELECT id FROM parties WHERE updated < ?1)").bind(now - PARTY_IDLE_MILLIS),
    db.prepare("DELETE FROM parties WHERE updated < ?1").bind(now - PARTY_IDLE_MILLIS),
    db.prepare("DELETE FROM party_invites WHERE party NOT IN (SELECT id FROM parties)"),
    db.prepare("DELETE FROM messages WHERE channel LIKE 'party:%' AND substr(channel, 7) NOT IN (SELECT id FROM parties)"),
    db.prepare("DELETE FROM pack_members WHERE pack NOT IN (SELECT id FROM packs)"),
    db.prepare("DELETE FROM bans WHERE until IS NOT NULL AND until < ?1").bind(now),
    db.prepare("DELETE FROM admin_log WHERE created < ?1").bind(before(ADMIN_LOG_DAYS)),
    db.prepare("DELETE FROM capes WHERE cape NOT IN (SELECT id FROM cape_images)"),
    // Schlüssel abgemeldeter Geräte braucht man nur, solange es Nachrichten gibt, deren Unterschrift sie prüfen
    db.prepare("DELETE FROM device_keys WHERE updated < ?1").bind(before(MESSAGE_DAYS)),
    totpCleanUp(db, now)
  ]);
}
