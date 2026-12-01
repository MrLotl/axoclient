// Ratenbegrenzung über die Rate-Limiting-Bindungen von Cloudflare (siehe wrangler.toml). Ohne Bindung gilt kein Limit.

import { need } from "./http.js";

async function check(binding, key) {
  if (!binding)
    return;
  const { success } = await binding.limit({ key });
  need(success, 429, "rate_limited", "Zu viele Anfragen. Versuche es gleich noch einmal.");
}

/** Ohne Anmeldung zählt die IP-Adresse. name: "REGISTER" oder "PUBLIC" */
export function limitByAddress(env, request, name) {
  return check(env["LIMIT_" + name], name + ":" + (request.headers.get("CF-Connecting-IP") ?? "?"));
}

/** name: "USER" (alle Anfragen) oder "SEND" (alles, was bei anderen ankommt) */
export function limitByUser(env, uuid, name) {
  return check(env["LIMIT_" + name], name + ":" + uuid);
}
