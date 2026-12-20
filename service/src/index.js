// AxoClient-Dienst (Cloudflare Worker + D1 + Durable Objects), Einrichtung siehe ANLEITUNG.md
//
// Zwei Schnittstellen in einem Worker:
//   - die alte (ohne Präfix, POST mit Token im Body) für Launcher bis 1.x, abschaltbar mit LEGACY_UNTIL
//   - v2 unter /v2/… (REST, Token im Authorization-Header) für den neuen Launcher und die AxoMod
// Beide nutzen dieselben Tabellen: Freunde, Status, Umhänge und Benachrichtigungen sind gemeinsam.
//
// Bindungen und Variablen des Workers (wrangler.toml):
//   DB            D1-Datenbank
//   LIVE          Durable Object "LiveRoom" (Emotes je Minecraft-Server); ohne Bindung antwortet /v2/live mit 503
//   PUSH          Durable Object "PushHub" (Push je Spieler); ohne Bindung antwortet /v2/push mit 503
//   REMOTE        Durable Object "RemoteRoom" (Fernsteuerung von Servern); ohne Bindung antwortet /v2/remote mit 503
//   LIMIT_…       Rate-Limits (REGISTER, PUBLIC, USER, SEND); fehlende Bindungen begrenzen nichts
//   OWNER_UUID    Minecraft-UUID des Besitzers (mehrere mit Komma getrennt); er ernennt die Admins
//   MIN_LAUNCHER  optional: kleinste Launcher-Version für v2 (z. B. "1.0.0"); ältere bekommen "update_required"
//   LEGACY_UNTIL  optional: Datum, ab dem die alte Schnittstelle mit 410 antwortet (z. B. "2027-06-30")
//   GITHUB_REPO, RELEASE_BRANCH, Secret GITHUB_TOKEN: Launcher-Releases aus der Verwaltung starten (v2/release.js)
//   NAME_DOMAIN, Secret DNS_TOKEN: Namen für Minecraft-Server (v2/names.js); ohne sie gibt es keine Namen
//   TOTP_KEY      Secret: verschlüsselt die Zwei-Faktor-Geheimnisse der Admins; ohne es lässt sich Zwei-Faktor nicht einrichten

import { cleanUp } from "./cron.js";
import { legacyError, v2Error } from "./http.js";
import { handleLegacy } from "./legacy.js";
import { ensureSchema } from "./schema.js";
import { publicPage } from "./site.js";
import { handleV2 } from "./v2/index.js";
import { cleanUpNames } from "./v2/names.js";

export { LiveRoom } from "./live-room.js";
export { PushHub } from "./push.js";
export { RemoteRoom } from "./remote-room.js";

export default {
  async fetch(request, env, execution) {
    const page = publicPage(request);
    if (page)
      return page;

    const { pathname } = new URL(request.url);
    const isV2 = pathname === "/v2" || pathname.startsWith("/v2/");
    try {
      await ensureSchema(env.DB);
      return isV2 ? await handleV2(request, env, execution) : await handleLegacy(request, env, execution);
    } catch (error) {
      return isV2 ? v2Error(error) : legacyError(error);
    }
  },

  async scheduled(controller, env) {
    await ensureSchema(env.DB);
    await cleanUp(env.DB);
    await cleanUpNames(env, env.DB);
  }
};
