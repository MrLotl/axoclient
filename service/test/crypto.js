// Kryptografie für die Tests: ein eigenes "Mojang", Spieler-Zertifikate, Geräteschlüssel und unterschriebene Nachrichten

import { useMojangKeysForTests } from "../src/auth.js";
import { bindingMessage, signedText } from "../src/v2/keys.js";
import { hexToBytes } from "../src/util.js";

const subtle = crypto.subtle;
const encoder = new TextEncoder();
export const toBase64 = bytes => Buffer.from(bytes).toString("base64");

const rsa = hash => subtle.generateKey({ name: "RSASSA-PKCS1-v1_5", modulusLength: 2048, publicExponent: new Uint8Array([1, 0, 1]), hash },
  true, ["sign", "verify"]);

let mojang = null;

/** Einmal je Testlauf: Schlüssel, mit dem das Test-"Mojang" Zertifikate unterschreibt. */
async function mojangKey() {
  if (!mojang) {
    mojang = await rsa("SHA-1");
    useMojangKeysForTests([toBase64(new Uint8Array(await subtle.exportKey("spki", mojang.publicKey)))]);
  }
  return mojang;
}

/** Spieler-Zertifikat wie von Mojang: { key, signature, expiresAt } und der private Schlüssel des Spielers. */
export async function certificate(uuid, expiresAt = Date.now() + 86_400_000) {
  const issuer = await mojangKey();
  const player = await rsa("SHA-256");
  const spki = new Uint8Array(await subtle.exportKey("spki", player.publicKey));
  const certified = new Uint8Array(24 + spki.length);
  certified.set(hexToBytes(uuid), 0);
  new DataView(certified.buffer).setBigUint64(16, BigInt(expiresAt));
  certified.set(spki, 24);
  const signature = new Uint8Array(await subtle.sign("RSASSA-PKCS1-v1_5", issuer.privateKey, certified));
  return { certificate: { key: toBase64(spki), signature: toBase64(signature), expiresAt }, privateKey: player.privateKey };
}

/** Geräteschlüssel eines Spielers anlegen und hochladen. Liefert kid und eine Funktion zum Unterschreiben. */
export async function uploadKeys(player) {
  const { certificate: cert, privateKey } = await certificate(player.uuid);
  const agreement = await subtle.generateKey({ name: "ECDH", namedCurve: "P-256" }, true, ["deriveBits"]);
  const signing = await subtle.generateKey({ name: "ECDSA", namedCurve: "P-256" }, true, ["sign", "verify"]);
  const body = {
    agreement: toBase64(new Uint8Array(await subtle.exportKey("spki", agreement.publicKey))),
    signing: toBase64(new Uint8Array(await subtle.exportKey("spki", signing.publicKey))),
    certificate: cert
  };
  body.signature = toBase64(new Uint8Array(await subtle.sign("RSASSA-PKCS1-v1_5", privateKey,
    encoder.encode(bindingMessage(player.uuid, body.agreement, body.signing)))));
  const result = await player.send("PUT", "/keys", body);
  const sign = async (channel, timestamp, text) => toBase64(new Uint8Array(await subtle.sign({ name: "ECDSA", hash: "SHA-256" },
    signing.privateKey, encoder.encode(signedText(channel, player.uuid, timestamp, text)))));
  return { result, body, kid: result.data?.kid, sign };
}

/** Verschlüsselte Nachricht in der Form, die der Dienst erwartet (Inhalt ist hier nur Zufall). */
export function envelope(kid = "a".repeat(32)) {
  const random = length => toBase64(crypto.getRandomValues(new Uint8Array(length)));
  return { v: 1, e: random(91), n: random(12), c: random(64), k: [{ id: kid, n: random(12), w: random(48) }] };
}
