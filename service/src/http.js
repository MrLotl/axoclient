// Antworten, Fehler und das begrenzte Einlesen von Anfragen

export function json(data, status = 200, headers = {}) {
  return new Response(JSON.stringify(data), {
    status,
    headers: { "Content-Type": "application/json; charset=utf-8", ...headers }
  });
}

/** Fehler der alten Schnittstelle: { "error": "Text" } */
export class HttpError extends Error {
  constructor(status, message) {
    super(message);
    this.status = status;
  }
}

export function expect(condition, message = "Ungültige Anfrage", status = 400) {
  if (!condition)
    throw new HttpError(status, message);
}

/** Fehler von v2: { "error": { "code": "…", "message": "…" } } */
export class ApiError extends Error {
  constructor(status, code, message = code) {
    super(message);
    this.status = status;
    this.code = code;
  }
}

export function need(condition, status = 400, code = "invalid_request", message = undefined) {
  if (!condition)
    throw new ApiError(status, code, message);
}

export function legacyError(error) {
  if (error instanceof HttpError || error instanceof ApiError)
    return json({ error: error.message }, error.status);
  console.error(error);
  return json({ error: "Interner Fehler" }, 500);
}

export function v2Error(error) {
  if (error instanceof ApiError)
    return json({ error: { code: error.code, message: error.message } }, error.status);
  // Fehler aus gemeinsamen Hilfsfunktionen (HttpError) in v2-Form übersetzen
  if (error instanceof HttpError) {
    const code = { 400: "invalid_request", 401: "unauthorized", 403: "forbidden", 404: "not_found", 413: "too_large",
      429: "rate_limited" }[error.status] ?? "error";
    return json({ error: { code, message: error.message } }, error.status);
  }
  // Einzelheiten nur ins Protokoll (wrangler tail), nie zum Aufrufer
  console.error(error);
  return json({ error: { code: "error", message: "Interner Fehler" } }, 500);
}

/** Liest den Body höchstens bis zur Grenze, auch wenn Content-Length fehlt oder nicht stimmt. */
export async function readBytes(request, limit) {
  const tooLarge = () => new ApiError(413, "too_large", "Die Anfrage ist zu groß.");
  if (Number(request.headers.get("Content-Length") ?? 0) > limit)
    throw tooLarge();
  if (!request.body)
    return new Uint8Array(0);
  const reader = request.body.getReader();
  const parts = [];
  let total = 0;
  for (;;) {
    const { done, value } = await reader.read();
    if (done)
      break;
    total += value.byteLength;
    if (total > limit) {
      await reader.cancel();
      throw tooLarge();
    }
    parts.push(value);
  }
  const bytes = new Uint8Array(total);
  let offset = 0;
  for (const part of parts) {
    bytes.set(part, offset);
    offset += part.byteLength;
  }
  return bytes;
}

export async function readJson(request, limit) {
  const bytes = await readBytes(request, limit);
  try {
    const value = JSON.parse(new TextDecoder().decode(bytes));
    return value && typeof value === "object" ? value : {};
  } catch {
    return {};
  }
}

export async function readForm(request, limit) {
  const bytes = await readBytes(request, limit);
  const headers = { "Content-Type": request.headers.get("Content-Type") ?? "" };
  return new Response(bytes, { headers }).formData().catch(() => null);
}
