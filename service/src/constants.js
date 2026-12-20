// Feste Werte, Grenzen und Muster des Dienstes

export const DAY = 24 * 60 * 60 * 1000;
export const HOUR = 60 * 60 * 1000;
export const MINUTE = 60 * 1000;

export const ACTIVE_DAYS = 30;               // wer so lange nicht spielt, verliert das Symbol
export const TOKEN_DAYS = 60;                // so lange gilt ein Anmelde-Token
export const MAX_CLOCK_SKEW = MINUTE;        // so weit darf die Uhr des Spielers abweichen (je Richtung)
export const ONLINE_MILLIS = 150 * 1000;     // der Launcher meldet sich mindestens jede Minute
export const SEEN_WRITE_MILLIS = MINUTE;     // "zuletzt gesehen" höchstens so oft schreiben
export const MAX_UUIDS = 90;                 // D1 erlaubt höchstens 100 Parameter pro Abfrage
export const MAX_FRIENDS = 200;

export const SESSION_GAP = 3 * MINUTE;       // längere Pause = neue Spielsitzung
export const SESSION_DAYS = 90;              // so lange bleiben Spielsitzungen für Freundesprofile

export const NOTIFICATION_DAYS = 30;
export const MAX_INVITES_PER_HOUR = 20;
export const ONLINE_NOTICE_AFTER = 30 * MINUTE;  // wer so lange weg war, meldet sich bei Freunden als "online"
export const ONLINE_NOTICE_REPEAT = 6 * HOUR;    // höchstens so oft je Freund

export const SHARE_KINDS = ["instance", "overlay", "content", "server"];
export const SHARE_DAYS = 14;
export const MAX_SHARE_CHARS = 250_000;      // der Launcher kennt dasselbe Limit
export const MAX_INBOX = 40;
export const MAX_PENDING_PER_PAIR = 8;
export const MAX_SENDS_PER_HOUR = 30;

export const MAX_CAPE_BYTES = 1_500_000;     // D1 speichert höchstens 2 MB pro Zeile
export const MAX_CAPE_WIDTH = 2048;
export const MAX_PERSONAL_CAPES = 5;

export const UUID = /^[0-9a-f]{32}$/;
export const TOKEN = /^[0-9a-f]{64}$/;
export const PLAYER_NAME = /^[A-Za-z0-9_]{1,16}$/;
export const SERVER_ADDRESS = /^[A-Za-z0-9.\-_:\[\]]{1,255}$/;
export const CAPE_ID = /^[a-z0-9_-]{1,32}$/;
export const CAPE_IMAGE_PATH = /^\/capes\/([a-z0-9_-]{1,32})\.png$/;

// Mojangs Schlüssel für Spieler-Zertifikate (https://api.minecraftservices.com/publickeys, "playerCertificateKeys")
export const MOJANG_KEYS = [
  "MIICIjANBgkqhkiG9w0BAQEFAAOCAg8AMIICCgKCAgEAylB4B6m5lz7jwrcFz6Fd/fnfUhcvlxsTSn5kIK/2aGG1C3kMy4VjhwlxF6BFUSnfxhNswPjh3ZitkBxEAFY25uzkJFRwHwVA9mdwjashXILtR6OqdLXXFVyUPIURLOSWqGNBtb08EN5fMnG8iFLgEJIBMxs9BvF3s3/FhuHyPKiVTZmXY0WY4ZyYqvoKR+XjaTRPPvBsDa4WI2u1zxXMeHlodT3lnCzVvyOYBLXL6CJgByuOxccJ8hnXfF9yY4F0aeL080Jz/3+EBNG8RO4ByhtBf4Ny8NQ6stWsjfeUIvH7bU/4zCYcYOq4WrInXHqS8qruDmIl7P5XXGcabuzQstPf/h2CRAUpP/PlHXcMlvewjmGU6MfDK+lifScNYwjPxRo4nKTGFZf/0aqHCh/EAsQyLKrOIYRE0lDG3bzBh8ogIMLAugsAfBb6M3mqCqKaTMAf/VAjh5FFJnjS+7bE+bZEV0qwax1CEoPPJL1fIQjOS8zj086gjpGRCtSy9+bTPTfTR/SJ+VUB5G2IeCItkNHpJX2ygojFZ9n5Fnj7R9ZnOM+L8nyIjPu3aePvtcrXlyLhH/hvOfIOjPxOlqW+O5QwSFP4OEcyLAUgDdUgyW36Z5mB285uKW/ighzZsOTevVUG2QwDItObIV6i8RCxFbN2oDHyPaO5j1tTaBNyVt8CAwEAAQ==",
  "MIICIjANBgkqhkiG9w0BAQEFAAOCAg8AMIICCgKCAgEAt4t9NPuu7cktclnaH7eZj0omkLcJHeLz5MKsyJEntHZ0INtuBjSSul3Pp3pBeJN8k3ADdcdBLUN90bcAi7WsQqTx3Ft363q3W7TbM8j2iTEdp/0uVspoRt/DP1tkaWFs/w2WwUv9jbVoBUzfUc4pSTIxRwdjmqjZQfvjwKNDbOx3IhP2H0WXodbISejPi1wBZqNW4m1rnZAXp/EpUguxA8mobCa4vUCBkyFDyXdl69/wUSJHyCPmgcMJ364OlAhIqtwVPShBZObvrK/f0BYk6ShJD3N7TFDatSYsIIdcTKRknaIm91s+EsMrdB9U4Yw+ZJ/pyCB4S3vk8zfDCnb0DWIxYH3/EMzaxl77djmTmMzi/JDITup5z3jfWtRZmrAhU2/+W5IO5hEpo3/bCS9PXIY5xb41Lmp2ZO8dXKtyD66Chchy0W129n8vPl2GIruOdrxsjZAHnneyAb9jm0uaGaphwnEnuecX/qgHY6ZMtayvLLsPst8PO6R1vufMy8WqjK+j7LnC1krL7CPDg0NEhyQTmw5l+NCNjSlvB1juM9V4PARg0bYCOkGXm7ydRCjSSH8CJXZpwnd5cBB5WKAX3KPzutRgMi/LFwNSMZzFuUyXaYOZPpD259yqph1LmGqegEdDriACVU+dVEONFMm8eIuBofe7ljmsAFKW9BINwK0CAwEAAQ=="
];

// ---------- v2 ----------

export const V2_INBOX_KINDS = ["instance", "mod", "server", "invite", "screenshot"];
export const V2_INBOX_DAYS = 14;
export const V2_MAX_RECIPIENTS = 20;
export const V2_MAX_SENDS_PER_HOUR = 60;      // Pakete je Stunde (jeder Empfänger zählt einzeln)
export const V2_PRESENCE = ["offline", "launcher", "ingame"];
export const LOCAL_ID = /^[a-z0-9_-]{1,64}$/;
export const HEX_ID = /^[0-9a-f]{32}$/;
export const MAX_CAPE_BYTES_V2 = 1_572_864;   // wie im Launcher (1,5 MiB)

export const DEFAULT_TTL = ONLINE_MILLIS;     // so lange gilt ein Status ohne eigene Angabe
export const MIN_TTL = MINUTE;
export const MAX_TTL = 15 * MINUTE;           // Launcher mit Push-Kanal melden sich seltener
export const SEEN_WRITE_MILLIS_V2 = 10 * MINUTE;

export const MAX_JSON_BYTES = 1_200_000;      // Pakete bis 250 000 Zeichen, notfalls mit 4 Byte je Zeichen
export const MAX_LEGACY_BYTES = 2_400_000;    // alter Umhang-Upload (Base64)
export const MAX_FORM_BYTES = 1_800_000;
export const MAX_PLAYERS_BYTES = 16_000;

export const MAX_MESSAGE_CHARS = 500;          // prüft der Launcher; der Dienst sieht nur die verschlüsselte Länge
export const MESSAGE_DAYS = 30;
export const MESSAGE_PAGE = 50;
export const MAX_MESSAGES_PER_MINUTE = 30;

export const MAX_PARTY = 16;
export const PARTY_IDLE_MILLIS = 24 * HOUR;

export const MAX_PACKS_PER_OWNER = 10;
export const MAX_PACK_MEMBERS = 50;
export const MAX_PACK_CHARS = 250_000;           // Klartext; prüft der Launcher, der Dienst sieht nur den Umschlag

export const MAX_REPORTS_PER_DAY = 10;
export const ADMIN_LOG_DAYS = 365;
// ---------- Namen für Minecraft-Server ----------

export const MAX_NAMES = 2;                     // je Spieler
export const NAME_IDLE_DAYS = 60;               // so lange ohne AxoClient, dann wird der Name frei
export const SERVER_NAME = /^[a-z0-9][a-z0-9-]{1,22}[a-z0-9]$/;
export const SERVER_ID = /^[A-Za-z0-9._-]{1,120}$/;
/** Zugang über AxoClient, siehe TunnelAddress im Programm */
export const TUNNEL_ADDRESS = /^[a-z2-7]{52}\.link\.axoclient\.app$/;
export const RESERVED_NAMES = ["admin", "administrator", "api", "beta", "dev", "help", "hilfe", "install", "login", "mail", "minecraft", "mod",
  "official", "offiziell", "owner", "play", "root", "security", "server", "status", "support", "team", "test", "www"];
export const RESERVED_PARTS = ["axoclient", "axoserver", "hypixel", "microsoft", "mojang"];

export const MAX_PUSH_FANOUT = 40;            // Free-Plan: höchstens 50 Unteranfragen je Aufruf

// ---------- Ende-zu-Ende-Verschlüsselung (Chat) ----------

export const KEY_ID = /^[0-9a-f]{32}$/;          // Kennung eines Geräteschlüssels: SHA-256 des öffentlichen Schlüssels, gekürzt
export const BASE64 = /^[A-Za-z0-9+/]+={0,2}$/;
export const MAX_KEY_CHARS = 2048;              // öffentliche Schlüssel und Signaturen (Base64)
export const MAX_KEY_DEVICES = 8;               // so viele Geräte je Spieler bekommen eine Nachricht
export const MAX_ENVELOPE_CHARS = 32_000;       // verschlüsselte Nachricht samt Schlüssel für alle Geräte der Gruppe
export const MAX_ENVELOPE_KEYS = MAX_PARTY * MAX_KEY_DEVICES;
export const MAX_SEALED_CHARS = 1_100_000;     // verschlüsselte Pakete und geteilte Instanzen (bis 250 000 Zeichen Klartext)
export const MAX_SEALED_KEYS = 200;            // Geräte, die ein Paket bzw. eine geteilte Instanz lesen dürfen
export const EVIDENCE_SKEW = 10 * MINUTE;       // Zeitstempel in der Signatur gegenüber dem Eingang beim Dienst

// ---------- Zwei-Faktor für Admins (TOTP, RFC 6238) ----------

export const TOTP_PERIOD = 30;                  // Sekunden je Code
export const TOTP_WINDOW = 1;                   // ein Code davor und danach gilt noch (Uhrabweichung)
export const TOTP_ELEVATED = 15 * MINUTE;       // so lange gilt die Bestätigung für dieses Gerät
export const TOTP_MAX_FAILURES = 5;             // danach ist die Eingabe gesperrt
export const TOTP_LOCK = 15 * MINUTE;

/** Verbindungen zwischen Freunden und Servern (v2/remote.js). */
export const STUN_SERVER = "stun:stun.cloudflare.com:3478";
export const TURN_SERVER = "turn.cloudflare.com:3478?transport=udp";
/** So lange gelten Zugangsdaten für TURN. Danach endet auch eine weitergeleitete Verbindung. */
export const TURN_SECONDS = 12 * 60 * 60;
