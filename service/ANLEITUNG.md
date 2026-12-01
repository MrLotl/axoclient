# AxoClient-Dienst einrichten

Ein Cloudflare Worker mit D1-Datenbank und zwei Durable Objects. Er bedient zwei Schnittstellen:

- **alt** (ohne Präfix, z. B. `POST /register`, `POST /check`): für Launcher bis 1.x. Ab `LEGACY_UNTIL` (in `wrangler.toml`)
  antwortet sie mit 410.
- **v2** (`/v2/…`): für den neuen Launcher und die AxoMod

Beide nutzen dieselben Tabellen. Freunde, Online-Status, Umhänge und Einladungen funktionieren also zwischen alten und
neuen Launchern. Neue Tabellen und Spalten legt der Worker beim ersten Aufruf selbst an (Schritte in `src/schema.js`, der
Stand steht in der Tabelle `meta`), bestehende Daten bleiben.

## Aufbau

| Datei | Inhalt |
|---|---|
| `src/index.js` | Einstieg, Bindungen |
| `src/v2/…` | v2, je Bereich eine Datei; alle Routen in `src/v2/index.js` |
| `src/legacy.js` | alte Schnittstelle |
| `src/push.js`, `src/live-room.js` | Durable Objects (Push je Spieler, Emotes je Server) |
| `src/cron.js` | tägliches Aufräumen |
| `test/…` | Tests ohne Cloudflare: `npm test` (braucht nur Node 22.5 oder neuer) |

## Bestehenden Worker aktualisieren

1. In `wrangler.toml` den Namen des bisherigen Workers und die ID der bisherigen D1-Datenbank prüfen
   (Dashboard → Workers & Pages bzw. Storage & Databases → D1), ebenso `OWNER_UUID` und `LEGACY_UNTIL`.
2. Im Ordner `service`: `npx wrangler deploy`
3. Erst danach den neuen Launcher veröffentlichen: er braucht die neuen Routen.

Der Deploy legt die Durable Objects `LiveRoom` und `PushHub` an (Abschnitte `[[migrations]]`), dazu den täglichen Cron und
die Rate-Limits. Ohne `PUSH` läuft alles weiter, der Launcher fragt dann nur öfter nach. Ohne `LIVE` fehlen nur die Emotes.

Der Worker besteht aus mehreren Dateien; Einfügen im Dashboard-Editor geht daher nicht mehr.

Im Dashboard unter *Settings → Domains & Routes* muss die `workers.dev`-Adresse aktiv sein, sonst antwortet Cloudflare
mit „error code: 1042“.

## Emotes (Echtzeit)

- Der Launcher öffnet beim Spielen auf einem Server `wss://<worker>/v2/live?server=<adresse>` (mit Token im
  `Authorization`-Header). Je Server gibt es einen Raum.
- Nachricht vom Launcher: `{"type":"emote","emote":"wave"}` bzw. `"emote":null` zum Abbrechen.
- Alle anderen AxoClient-Spieler im selben Raum bekommen `{"type":"emote","uuid":"…","emote":"wave","at":…}`.
- Höchstens ein Emote je 0,8 s und Spieler; der Worker speichert dabei nichts.
- Auf dem Minecraft-Server ist nichts nötig. Sehen können die Emotes nur Spieler mit AxoClient.

## Push

- Der Launcher hält `wss://<worker>/v2/push` offen (Token im `Authorization`-Header), solange er läuft.
- `{"type":"sync"}`: es gibt Neues, bitte abgleichen. `{"type":"presence","friend":{…}}`: Status eines Freundes.
  `{"type":"chat","friend":"…"|"party":"…","message":{…}}`: neue Nachricht.
- Mit Push meldet sich der Launcher nur noch alle 5 Minuten (Status gilt 13 Minuten, `ttl`), ohne Push wie bisher jede Minute.
- Bricht die letzte Verbindung ab, gilt der Spieler nach 20 Sekunden als offline.

## Kurzüberblick v2

| Methode und Pfad | Zweck |
|---|---|
| `POST /v2/auth/register` | Anmeldung per Mojang-Spielerzertifikat → `{ token }` |
| `DELETE /v2/auth/token` | dieses Gerät abmelden |
| `GET /v2/me`, `DELETE /v2/me` | eigenes Konto (Rolle) / alles löschen |
| `GET|DELETE /v2/devices`, `DELETE /v2/devices/{id}` | angemeldete Geräte ansehen, alle anderen bzw. eines abmelden |
| `GET|POST /v2/sync` | Freunde, Benachrichtigungen, Postfach, Gruppe, Ungelesenes, geteilte Instanzen; als POST mit `{ status }` |
| `GET /v2/push` | WebSocket für Push |
| `PUT /v2/status` | Status `offline` / `launcher` / `ingame` mit Join-Adresse |
| `POST /v2/friends/requests`, `POST|DELETE /v2/friends/{uuid}`, `DELETE /v2/friends/requests/{uuid}` | Freunde |
| `GET /v2/blocks` | eigene Blockliste (`{ blocks: [{ uuid, name, created }] }`) |
| `POST|DELETE /v2/blocks/{uuid}` | blockieren / entblockieren |
| `GET /v2/friends/{uuid}/profile` | befreundet seit, gemeinsame Spielzeit und Server |
| `GET|POST /v2/chat/{uuid}`, `POST /v2/chat/{uuid}/read` | Nachrichten unter Freunden (30 Tage) |
| `POST|DELETE /v2/party`, `/v2/party/invites`, `/v2/party/{id}/join`, `/v2/party/move`, `/v2/party/chat` | Gruppe |
| `/v2/packs…` | geteilte Instanzen: anlegen, neue Fassung, einladen, abonnieren, installierte Fassung melden |
| `POST /v2/reports` | Spieler melden |
| `POST /v2/inbox`, `GET|DELETE /v2/inbox/{id}` | Pakete und Einladungen |
| `GET /v2/capes`, `GET /v2/capes/{id}.png`, `PUT /v2/capes/active` | Umhänge |
| `POST|DELETE /v2/capes/submissions` | eigenes Cape einreichen / zurückziehen |
| `DELETE /v2/capes/custom/{localId}` | eigenes freigegebenes Cape löschen |
| `/v2/admin/…` | Einreichungen, offizielle Capes, Meldungen, Sperren; Admins und Protokoll nur für den Besitzer |
| `POST /v2/players` | für die Mod: wer nutzt AxoClient, welcher Umhang |
| `GET /v2/live` | WebSocket für Emotes |

Fehler kommen als `{"error":{"code":"…","message":"…"}}`; der Launcher zeigt dazu den Text `service.<code>`.
