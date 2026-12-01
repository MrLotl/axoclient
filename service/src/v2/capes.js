// Umhänge: offizielle (für alle) und eigene, die ein Admin freigegeben hat

import { CAPE_ID, LOCAL_ID, MAX_CAPE_BYTES_V2, MAX_CAPE_WIDTH, MAX_PERSONAL_CAPES } from "../constants.js";
import { json, need } from "../http.js";
import { pushSync } from "../push.js";
import { adminLog, allCapes, freeId, notify, pngSize, slug } from "../shared.js";
import { cleanText, isString, randomHex } from "../util.js";

export function origin(ctx) {
  return ctx.url.origin;
}

export async function v2Capes(ctx) {
  const { results } = await ctx.db.prepare("SELECT id, name, created FROM cape_images WHERE owner IS NULL ORDER BY created").all();
  return json(results.map(r => ({ id: r.id, name: r.name, url: `${origin(ctx)}/v2/capes/${r.id}.png?v=${r.created}` })), 200,
    { "Cache-Control": "public, max-age=60" });
}

/** kind "official" (id = Bild-ID) oder "custom" (id = ID im Launcher, freigegeben); null legt ab. Antwort: getragene Bild-ID. */
export async function v2SetActiveCape({ db, body, me }) {
  if (body.kind == null || body.id == null) {
    await db.prepare("DELETE FROM capes WHERE uuid = ?1").bind(me).run();
    return json({ cape: null });
  }
  let image;
  if (body.kind === "official") {
    need(isString(body.id, CAPE_ID));
    image = await db.prepare("SELECT id FROM cape_images WHERE id = ?1 AND owner IS NULL").bind(body.id).first();
  } else {
    need(body.kind === "custom" && isString(body.id, LOCAL_ID));
    image = await db.prepare("SELECT id FROM cape_images WHERE owner = ?1 AND local_id = ?2").bind(me, body.id).first();
  }
  need(image, 404, "not_found");
  await db.prepare("INSERT INTO capes (uuid, cape) VALUES (?1, ?2) ON CONFLICT(uuid) DO UPDATE SET cape = excluded.cape")
    .bind(me, image.id).run();
  return json({ cape: image.id });
}

/** Bild aus einem Formular prüfen: PNG, 2:1, Breite 64…2048 als Zweierpotenz, höchstens 1,5 MiB. */
export async function capeFromForm(form) {
  const file = form?.get("file");
  need(file && typeof file !== "string", 400, "invalid_image");
  const png = new Uint8Array(await file.arrayBuffer());
  need(png.length <= MAX_CAPE_BYTES_V2, 413, "too_large");
  const size = pngSize(png);
  need(size && size.width * 32 === size.height * 64 && size.width >= 64 && size.width <= MAX_CAPE_WIDTH
    && (size.width & (size.width - 1)) === 0, 400, "invalid_image");
  return png;
}

/** Eigenes Cape einreichen; es gibt höchstens eine offene Einreichung je Spieler (eine neue ersetzt die alte). */
export async function v2Submit({ db, form, me }) {
  const name = cleanText(form?.get("name"), 40);
  const localId = String(form?.get("localId") ?? "");
  need(name && LOCAL_ID.test(localId));
  const png = await capeFromForm(form);
  // Schon hier prüfen: sonst bliebe die Einreichung bei der Freigabe hängen
  const { n } = await db.prepare("SELECT COUNT(*) AS n FROM cape_images WHERE owner = ?1 AND local_id IS NOT ?2").bind(me, localId).first();
  need(n < MAX_PERSONAL_CAPES, 429, "cape_limit");
  const id = randomHex(16);
  await db.batch([
    db.prepare("DELETE FROM cape_submissions WHERE uuid = ?1").bind(me),
    db.prepare("INSERT INTO cape_submissions (id, uuid, local_id, name, png, created) VALUES (?1, ?2, ?3, ?4, ?5, ?6)")
      .bind(id, me, localId, name, png.buffer, Date.now())
  ]);
  return json({ id });
}

export async function v2Withdraw({ db, me }) {
  await db.prepare("DELETE FROM cape_submissions WHERE uuid = ?1").bind(me).run();
  return json({ ok: true });
}

/** Eigenes, freigegebenes Cape beim Dienst löschen (der Launcher ruft das beim Löschen auf). */
export async function v2DeleteCustom({ db, me }, localId) {
  await db.batch([
    db.prepare("DELETE FROM capes WHERE cape IN (SELECT id FROM cape_images WHERE owner = ?1 AND local_id = ?2)").bind(me, localId),
    db.prepare("DELETE FROM cape_images WHERE owner = ?1 AND local_id = ?2").bind(me, localId),
    db.prepare("DELETE FROM cape_submissions WHERE uuid = ?1 AND local_id = ?2").bind(me, localId)
  ]);
  return json({ ok: true });
}

/** Bild einer Einreichung (für die Admin-Ansicht; die ID ist zufällig und nicht zu erraten). */
export async function v2SubmissionImage({ db }, id) {
  const row = await db.prepare("SELECT png FROM cape_submissions WHERE id = ?1").bind(id).first();
  if (!row)
    return new Response("Nicht gefunden", { status: 404 });
  return new Response(new Uint8Array(row.png), { headers: { "Content-Type": "image/png", "Cache-Control": "private, max-age=60" } });
}

export async function v2Submissions(ctx) {
  const { results } = await ctx.db.prepare(
    "SELECT s.id, s.uuid, u.name AS owner_name, s.name, s.created FROM cape_submissions s " +
    "LEFT JOIN users u ON u.uuid = s.uuid ORDER BY s.created"
  ).all();
  return json(results.map(r => ({
    id: r.id, ownerUuid: r.uuid, ownerName: r.owner_name ?? "?", name: r.name,
    url: `${origin(ctx)}/v2/submissions/${r.id}.png`, created: r.created
  })));
}

/** Freigeben: wird ein eigener Umhang des Einreichers (gleiche Launcher-ID ersetzt den alten). Ablehnen: mit Grund. */
export async function v2Review(context, id) {
  const { db, body, me } = context;
  const sub = await db.prepare("SELECT id, uuid, local_id, name, png FROM cape_submissions WHERE id = ?1").bind(id).first();
  need(sub, 404, "not_found");
  const png = new Uint8Array(sub.png).buffer;
  const approve = body.approve === true;
  const reason = approve ? null : cleanText(body.reason, 200) || null;
  const now = Date.now();
  const statements = [db.prepare("DELETE FROM cape_submissions WHERE id = ?1").bind(id)];
  if (approve) {
    const existing = await db.prepare("SELECT id FROM cape_images WHERE owner = ?1 AND local_id = ?2")
      .bind(sub.uuid, sub.local_id).first();
    if (existing)
      statements.push(db.prepare("UPDATE cape_images SET name = ?1, png = ?2, uploader = ?3, created = ?4 WHERE id = ?5")
        .bind(sub.name, png, me, now, existing.id));
    else {
      const { n } = await db.prepare("SELECT COUNT(*) AS n FROM cape_images WHERE owner = ?1").bind(sub.uuid).first();
      need(n < MAX_PERSONAL_CAPES, 429, "cape_limit", "Der Spieler hat schon die Höchstzahl eigener Umhänge.");
      const taken = new Set((await allCapes(db)).map(c => c.id));
      statements.push(db.prepare(
        "INSERT INTO cape_images (id, name, png, uploader, created, owner, local_id) VALUES (?1, ?2, ?3, ?4, ?5, ?6, ?7)"
      ).bind(freeId(slug(sub.name), taken), sub.name, png, me, now, sub.uuid, sub.local_id));
    }
  }
  statements.push(notify(db, sub.uuid, "capeReview", null, now, null, null, {
    name: sub.name,
    localId: sub.local_id,
    approved: approve,
    reason,
    // Der Launcher übersetzt Parameter, die selbst ein Textschlüssel sind
    result: approve ? "notifications.capeApproved" : "notifications.capeRejected"
  }));
  statements.push(adminLog(db, me, approve ? "cape.approve" : "cape.reject", sub.uuid, sub.name));
  await db.batch(statements);
  pushSync(context, [sub.uuid]);
  return json({ ok: true });
}

export async function v2UploadOfficial({ db, form, me }) {
  const name = cleanText(form?.get("name"), 40);
  need(name);
  const png = await capeFromForm(form);
  const id = freeId(slug(name), new Set((await allCapes(db)).map(c => c.id)));
  await db.prepare("INSERT INTO cape_images (id, name, png, uploader, created, owner) VALUES (?1, ?2, ?3, ?4, ?5, NULL)")
    .bind(id, name, png.buffer, me, Date.now()).run();
  await adminLog(db, me, "cape.upload", null, name).run();
  return json({ id, name });
}

export async function v2DeleteOfficial({ db, me }, id) {
  const image = await db.prepare("SELECT name, owner FROM cape_images WHERE id = ?1").bind(id).first();
  need(image, 404, "not_found");
  await db.batch([
    adminLog(db, me, "cape.delete", image.owner, image.name),
    db.prepare("DELETE FROM cape_images WHERE id = ?1").bind(id),
    db.prepare("DELETE FROM capes WHERE cape = ?1").bind(id)
  ]);
  return json({ ok: true });
}
