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
| `src/site.js` | Installationsskript und Weiterleitung zum Download |
| `src/push.js`, `src/live-room.js` | Durable Objects (Push je Spieler, Emotes je Server) |
| `src/cron.js` | tägliches Aufräumen |
| `test/…` | Tests ohne Cloudflare: `npm test` (braucht nur Node 22.5 oder neuer) |

## Bestehenden Worker aktualisieren

1. In `wrangler.toml` den Namen des bisherigen Workers und die ID der bisherigen D1-Datenbank prüfen
   (Dashboard → Workers & Pages bzw. Storage & Databases → D1), ebenso `OWNER_UUID` und `LEGACY_UNTIL`.
2. Einmalig das Secret für die Zwei-Faktor-Bestätigung der Admins setzen (eine lange Zufallszeichenkette, mindestens
   16 Zeichen, z. B. aus einem Passwortmanager): `npx wrangler secret put TOTP_KEY`. Es verschlüsselt die TOTP-Geheimnisse
   in der Datenbank. Nicht ändern, solange Admins Zwei-Faktor eingerichtet haben, sonst müssen alle neu einrichten.
3. Im Ordner `service`: `npx wrangler deploy`
4. Erst danach den neuen Launcher veröffentlichen: er braucht die neuen Routen.

Der Deploy legt die Durable Objects `LiveRoom`, `PushHub` und `RemoteRoom` an (Abschnitte `[[migrations]]`), dazu den täglichen Cron und
die Rate-Limits. Ohne `PUSH` läuft alles weiter, der Launcher fragt dann nur öfter nach. Ohne `LIVE` fehlen nur die Emotes.

Der Worker besteht aus mehreren Dateien; Einfügen im Dashboard-Editor geht daher nicht mehr.

Im Dashboard unter *Settings → Domains & Routes* muss die `workers.dev`-Adresse aktiv sein, sonst antwortet Cloudflare
mit „error code: 1042“. Bisherige Launcher kennen nur diese Adresse, sie darf also nicht abgeschaltet werden.

## Domain

| Adresse | Zweck |
|---|---|
| `api.axoclient.app` | der Dienst, im Launcher fest eingetragen (`src/Common/AppInfo.cs`) |
| `install-server.axoclient.app` | Installationsskript für `axoserver` (`src/site.js`): `curl -fsSL https://install-server.axoclient.app \| sh` |
| `install.axoclient.app` | dasselbe Skript, diese Adresse zeigt noch die Beta 3.0.0 an |
| `<name>.play.axoclient.app` | Minecraft-Server der Spieler (siehe unten) |
| `axoclient.app`, `www.axoclient.app` | Weiterleitung zum neuesten Release auf GitHub |

Die Adressen stehen in `wrangler.toml` unter `routes`, DNS-Einträge und Zertifikate legt `npx wrangler deploy` selbst an.
Die Domain muss dafür im selben Cloudflare-Konto liegen. Sie darf nicht auslaufen, solange jemand AxoClient benutzt: wer sie
übernimmt, könnte über das Installationsskript eigene Programme verteilen.

## Emotes (Echtzeit)

- Der Launcher öffnet beim Spielen auf einem Server `wss://<worker>/v2/live?server=<adresse>` (mit Token im
  `Authorization`-Header). Je Server gibt es einen Raum.
- Nachricht vom Launcher: `{"type":"emote","emote":"wave"}` bzw. `"emote":null` zum Abbrechen.
- Alle anderen AxoClient-Spieler im selben Raum bekommen `{"type":"emote","uuid":"…","emote":"wave","at":…}`.
- Höchstens ein Emote je 0,8 s und Spieler; der Worker speichert dabei nichts.
- Auf dem Minecraft-Server ist nichts nötig. Sehen können die Emotes nur Spieler mit AxoClient.

## Ende-zu-Ende-Verschlüsselung (Chat)

- Direkt- und Gruppennachrichten verschlüsselt der Launcher selbst (P-256 ECDH, HKDF-SHA256, AES-256-GCM). Der Dienst
  speichert in `messages.body` nur den verschlüsselten Umschlag und kann den Inhalt nicht lesen. Ältere Nachrichten von
  vor der Umstellung stehen noch in `messages.text` und verschwinden nach 30 Tagen.
- Jedes Gerät hat eigene Schlüssel (`device_keys`). Sie sind mit dem Mojang-Spielerzertifikat unterschrieben; der Launcher
  prüft diese Kette selbst. Auch der Dienst kann so keinen fremden Schlüssel unterschieben.
- Jede Nachricht trägt eine Unterschrift des Absenders (ECDSA). Bei einer Chat-Meldung schickt der Melder die letzten
  Nachrichten entschlüsselt mit, der Dienst übernimmt nur, was zur Unterschrift passt.
- Pakete im Postfach (Instanz, Mod, Server) und geteilte Instanzen sind genauso verschlüsselt (`inbox.sealed`,
  `packs.sealed`). Lädt der Host jemanden in eine geteilte Instanz ein, verschlüsselt er die aktuelle Fassung neu.
  Einladungen auf einen Server bleiben lesbar, weil ihre Adresse auch in der Benachrichtigung steht.
- Sichtbar bleibt für den Dienst: wer wann wem schreibt und wie lang die Nachricht ungefähr ist, dazu Titel von Paketen
  und Name und Notiz geteilter Instanzen.
- Wer ein neues Gerät anmeldet oder die Schlüssel verliert (z. B. neues Windows), kann ältere Nachrichten dort nicht lesen.

## Server fernsteuern

`/v2/remote/<raum>` verbindet das Server-Programm `axoserver` (läuft auf dem Linux-Rechner) mit den gekoppelten Launchern.
Das Durable Object `RemoteRoom` reicht die Nachrichten nur weiter: sie sind zwischen Rechner und Launcher verschlüsselt, der
Dienst kennt weder Code noch Schlüssel. Ohne `REMOTE` fehlt nur die Fernsteuerung.

Auf dem eigenen PC ausprobieren: `npm run dev` startet den Dienst ohne Anmeldung. Server-Programm und Launcher finden ihn
über die Umgebungsvariable `AXOCLIENT_REMOTE=ws://127.0.0.1:8787/v2`.

## Namen für Minecraft-Server

Spieler geben ihrem Server in AxoClient einen Namen, z. B. `lukas.play.axoclient.app`. Der Dienst trägt bei Cloudflare die IP ein
(A-Eintrag) und, wenn der Port nicht 25565 ist, auch den Port (SRV-Eintrag). Die Verbindung geht direkt zum Server, der Port muss
also offen sein. Das prüft der Dienst, bevor er einen Namen vergibt. Ohne offenen Port führt der Name über AxoClient zum Server, wenn
sein Besitzer das für alle erlaubt. Dann gibt es keinen DNS-Eintrag, und nur Spieler mit AxoClient können beitreten.

Einmalig einrichten:
1. Im Cloudflare-Dashboard (Profil → API Tokens → Create Token) die Vorlage „Edit zone DNS“ wählen, als Zone nur `axoclient.app`.
2. Im Ordner `service`: `npx wrangler secret put DNS_TOKEN` und das Token einfügen.

Ohne `DNS_TOKEN` bietet AxoClient keine Namen an, alles andere läuft weiter.

- Zwei Namen je Spieler. Namen wie `admin` oder `hypixel` sind gesperrt (`src/constants.js`).
- Wer AxoClient 60 Tage nicht startet, gesperrt wird oder sein Online-Konto löscht, verliert den Namen.
- Cloudflare begrenzt die Zahl der Einträge je Domain. Ist sie erreicht, meldet der Dienst `names_full`.
- Einen Namen von Hand entziehen: den Spieler sperren oder
  `npx wrangler d1 execute axoclient --remote --command "UPDATE server_names SET uuid = '', server = name, ip = '', used = 0 WHERE name = '<name>'"`,
  das Aufräumen in der Nacht löscht dann die Einträge.

## Beitreten ohne offenen Port

Freunde mit AxoClient können einem Server beitreten, ohne dass sein Port offen ist (Adresse `….link.axoclient.app`). Der Dienst bringt
die beiden Rechner nur zusammen. Das Spiel läuft danach direkt zwischen ihnen und ist durchgehend verschlüsselt (WebRTC).

Manche Anschlüsse lassen keine direkte Verbindung zu. Dafür gibt es Cloudflare TURN, das die verschlüsselten Pakete weiterleitet.
1.000 GB im Monat sind frei, danach kostet jedes GB 0,05 $. Einmalig einrichten:
1. Im Cloudflare-Dashboard unter Realtime → TURN Server einen Schlüssel anlegen.
2. Im Ordner `service`: `npx wrangler secret put TURN_KEY_ID` und `npx wrangler secret put TURN_KEY_TOKEN`.

Ohne diese Secrets gibt es nur den direkten Weg.

## Zwei-Faktor für Admins

- Alle Routen unter `/v2/admin/…` (außer `/v2/admin/totp…`) brauchen neben der Rolle einen bestätigten TOTP-Code. Er gilt
  15 Minuten für das Gerät, auf dem er eingegeben wurde. Einrichten im Launcher unter Verwaltung.
- Fünf falsche Codes sperren die Eingabe für 15 Minuten. Jeder Code gilt nur einmal.
- Ein Admin hat sein Handy verloren: der Besitzer setzt es in der Verwaltung unter „Admins“ zurück.
- Der Besitzer selbst hat sein Handy verloren:
  `npx wrangler d1 execute axoclient --remote --command "DELETE FROM admin_totp WHERE uuid = '<deine UUID ohne Bindestriche>'"`
  und danach im Launcher neu einrichten.
- Die alte Schnittstelle kann keine Verwaltung mehr (410), weil sie keinen zweiten Faktor kennt.

## Launcher veröffentlichen (aus dem Launcher)

Unter Einstellungen → Verwaltung → Releases (nur Besitzer, mit Zwei-Faktor) startet ein Knopf den Workflow „Release“ auf
GitHub: Tests, Mod für alle Versionen, Launcher, Veröffentlichung als stabile Version oder Beta. Die nächste Versionsnummer
schlägt der Launcher vor. Eine getestete Beta lässt sich ohne Neubau für alle freigeben.

Einmalig einrichten:
1. Auf GitHub (Settings → Developer settings → Fine-grained tokens) ein Token nur für dieses Repository anlegen, mit
   „Actions: Read and write“ und „Contents: Read and write“.
2. Im Ordner `service`: `npx wrangler secret put GITHUB_TOKEN` und das Token einfügen.
3. `GITHUB_REPO` und `RELEASE_BRANCH` (Branch, von dem gebaut wird) stehen in `wrangler.toml`.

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
| `PUT /v2/keys` | öffentliche Chat-Schlüssel dieses Geräts hinterlegen (mit Mojang-Zertifikat unterschrieben) |
| `GET /v2/keys/{uuid}`, `GET /v2/party/keys` | Chat-Schlüssel eines Freundes bzw. aller Gruppenmitglieder |
| `PUT /v2/status` | Status `offline` / `launcher` / `ingame` mit Join-Adresse |
| `POST /v2/friends/requests`, `POST|DELETE /v2/friends/{uuid}`, `DELETE /v2/friends/requests/{uuid}` | Freunde |
| `GET /v2/blocks` | eigene Blockliste (`{ blocks: [{ uuid, name, created }] }`) |
| `POST|DELETE /v2/blocks/{uuid}` | blockieren / entblockieren |
| `GET /v2/friends/{uuid}/profile` | befreundet seit, gemeinsame Spielzeit und Server |
| `GET|POST /v2/chat/{uuid}`, `POST /v2/chat/{uuid}/read` | Nachrichten unter Freunden (30 Tage, nur verschlüsselt als `{ envelope }`) |
| `POST|DELETE /v2/party`, `/v2/party/invites`, `/v2/party/{id}/join`, `/v2/party/move`, `/v2/party/chat` | Gruppe |
| `/v2/packs…` | geteilte Instanzen: anlegen, neue Fassung, einladen, abonnieren, installierte Fassung melden |
| `POST /v2/reports` | Spieler melden |
| `POST /v2/inbox`, `GET|DELETE /v2/inbox/{id}` | Pakete und Einladungen |
| `GET /v2/names`, `PUT|DELETE /v2/names/{server}` | Namen für Minecraft-Server ansehen, vergeben oder ändern (`{ name, ip, port }`), freigeben |
| `GET /v2/capes`, `GET /v2/capes/{id}.png`, `PUT /v2/capes/active` | Umhänge |
| `POST|DELETE /v2/capes/submissions` | eigenes Cape einreichen / zurückziehen |
| `DELETE /v2/capes/custom/{localId}` | eigenes freigegebenes Cape löschen |
| `GET|POST /v2/admin/totp`, `POST /v2/admin/totp/verify`, `DELETE /v2/admin/totp/session` | Zwei-Faktor einrichten, Code eingeben, Freigabe beenden |
| `DELETE /v2/admin/totp/{uuid}` | Zwei-Faktor eines Admins zurücksetzen (nur Besitzer) |
| `GET|POST /v2/admin/release`, `POST /v2/admin/release/promote` | Launcher veröffentlichen, Beta freigeben (nur Besitzer) |
| `/v2/admin/…` | Einreichungen, offizielle Capes, Meldungen, Sperren; Admins und Protokoll nur für den Besitzer (alles mit Zwei-Faktor) |
| `POST /v2/players` | für die Mod: wer nutzt AxoClient, welcher Umhang |
| `GET /v2/live` | WebSocket für Emotes |

Fehler kommen als `{"error":{"code":"…","message":"…"}}`; der Launcher zeigt dazu den Text `service.<code>`.
