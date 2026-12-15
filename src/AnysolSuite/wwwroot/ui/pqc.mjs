// Quantum-safe building blocks shared by the encryption and signing tools. Everything runs in the browser:
// keys, passwords and files never leave the device.
//
//  * Key exchange: X-Wing, the hybrid of ML-KEM-768 (FIPS 203) and X25519. It stays secure if either part is
//    broken, so it protects against "harvest now, decrypt later" attacks by future quantum computers.
//  * Signatures: ML-DSA-65 (FIPS 204).
//  * Data: AES-256-GCM (Web Crypto). A 256-bit key keeps 128-bit security even against Grover's algorithm.
//  * Passwords: PBKDF2-HMAC-SHA-512 with a random salt and 310,000 iterations, then AES-256-GCM.
const V = new URL(import.meta.url).searchParams.get("v") || "";
let lib = null;
export const pq = () => (lib ||= import(`/vendor/noble/pq.min.mjs?v=${V}`));

const subtle = globalThis.crypto.subtle;
const enc = new TextEncoder();
const dec = new TextDecoder();
export const MAGIC = enc.encode("ANYSOLQ1");
export const MODE_PASSWORD = 1, MODE_XWING = 2;
export const PBKDF2_ITER = 310_000;

export const random = (n) => crypto.getRandomValues(new Uint8Array(n));
export const concat = (...parts) => {
  const out = new Uint8Array(parts.reduce((s, p) => s + p.length, 0));
  let o = 0;
  for (const p of parts) { out.set(p, o); o += p.length; }
  return out;
};
const u32 = (n) => { const b = new Uint8Array(4); new DataView(b.buffer).setUint32(0, n); return b; };
const readU32 = (b, o) => new DataView(b.buffer, b.byteOffset).getUint32(o);
const eq = (a, b) => a.length === b.length && a.every((x, i) => x === b[i]);

// ------------------------------------------------------------------ armour (PEM-style text blocks)
export function b64(bytes) {
  let s = "";
  for (let i = 0; i < bytes.length; i += 0x8000) s += String.fromCharCode(...bytes.subarray(i, i + 0x8000));
  return btoa(s);
}
export function unb64(s) {
  const bin = atob(s.replace(/[^A-Za-z0-9+/=]/g, ""));
  const out = new Uint8Array(bin.length);
  for (let i = 0; i < bin.length; i++) out[i] = bin.charCodeAt(i);
  return out;
}
export const armor = (label, bytes) => `-----BEGIN ${label}-----\n${b64(bytes).replace(/.{1,64}/g, "$&\n")}-----END ${label}-----\n`;
export function unarmor(text, label) {
  const l = label.replace(/[.*+?^${}()|[\]\\]/g, "\\$&");
  const m = new RegExp(`-----BEGIN ${l}-----([\\s\\S]*?)-----END ${l}-----`).exec(text || "");
  if (!m) return null;
  try { return unb64(m[1]); } catch { return null; }
}
export const LABEL = {
  kemPub: "ANYSOL ML-KEM-768+X25519 PUBLIC KEY",
  kemSec: "ANYSOL ML-KEM-768+X25519 SECRET KEY",
  dsaPub: "ANYSOL ML-DSA-65 PUBLIC KEY",
  dsaSec: "ANYSOL ML-DSA-65 SECRET KEY",
  sig: "ANYSOL ML-DSA-65 SIGNATURE",
  msg: "ANYSOL ENCRYPTED MESSAGE",
};

/** Short, readable fingerprint of a key: the first 16 bytes of its SHA-256, in groups. */
export async function fingerprint(bytes) {
  const h = new Uint8Array(await subtle.digest("SHA-256", bytes)).subarray(0, 16);
  return [...h].map((b) => b.toString(16).padStart(2, "0")).join("").toUpperCase().replace(/(.{4})(?!$)/g, "$1 ");
}

// ------------------------------------------------------------------ payload: file name + data
const pack = (name, data) => {
  const n = enc.encode((name || "").slice(0, 200));
  return concat(new Uint8Array([n.length >> 8, n.length & 255]), n, data);
};
const unpack = (b) => {
  const len = (b[0] << 8) | b[1];
  return { name: dec.decode(b.subarray(2, 2 + len)), data: b.subarray(2 + len) };
};

async function aesKey(raw) { return subtle.importKey("raw", raw, "AES-GCM", false, ["encrypt", "decrypt"]); }

async function seal(key, header, iv, plain) {
  return new Uint8Array(await subtle.encrypt({ name: "AES-GCM", iv, additionalData: header, tagLength: 128 }, key, plain));
}
async function open(key, header, iv, body) {
  try {
    return new Uint8Array(await subtle.decrypt({ name: "AES-GCM", iv, additionalData: header, tagLength: 128 }, key, body));
  } catch {
    throw new Error("WRONG_KEY");
  }
}

async function passwordKey(password, salt, iterations) {
  const base = await subtle.importKey("raw", enc.encode(password.normalize("NFC")), "PBKDF2", false, ["deriveKey"]);
  return subtle.deriveKey({ name: "PBKDF2", hash: "SHA-512", salt, iterations }, base, { name: "AES-GCM", length: 256 }, false, ["encrypt", "decrypt"]);
}

async function kemKey(shared, header) {
  const base = await subtle.importKey("raw", shared, "HKDF", false, ["deriveKey"]);
  return subtle.deriveKey({ name: "HKDF", hash: "SHA-256", salt: header, info: enc.encode("Anysol X-Wing AES-256-GCM v1") },
    base, { name: "AES-GCM", length: 256 }, false, ["encrypt", "decrypt"]);
}

/** Encrypts data with a password. Returns the encrypted file bytes. */
export async function encryptWithPassword(data, name, password) {
  const salt = random(16), iv = random(12);
  const header = concat(MAGIC, new Uint8Array([MODE_PASSWORD]), u32(PBKDF2_ITER), salt, iv);
  const key = await passwordKey(password, salt, PBKDF2_ITER);
  return concat(header, await seal(key, header, iv, pack(name, data)));
}

/** Encrypts data for the holder of an X-Wing secret key. */
export async function encryptForKey(data, name, publicKey) {
  const { xwing } = await pq();
  const { cipherText, sharedSecret } = xwing.encapsulate(publicKey);
  const iv = random(12);
  const header = concat(MAGIC, new Uint8Array([MODE_XWING]), cipherText, iv);
  const key = await kemKey(sharedSecret, header);
  sharedSecret.fill(0);
  return concat(header, await seal(key, header, iv, pack(name, data)));
}

/** What an encrypted blob needs to be opened: "password", "key" or null when it isn't one of ours. */
export function inspect(bytes) {
  if (bytes.length < MAGIC.length + 1 || !eq(bytes.subarray(0, MAGIC.length), MAGIC)) return null;
  return bytes[MAGIC.length] === MODE_PASSWORD ? "password" : bytes[MAGIC.length] === MODE_XWING ? "key" : null;
}

/** Decrypts with a password or a secret key. Returns { name, data }. Throws Error("WRONG_KEY") on failure. */
export async function decrypt(bytes, { password, secretKey }) {
  const kind = inspect(bytes);
  let o = MAGIC.length + 1;
  if (kind === "password") {
    const iterations = readU32(bytes, o); o += 4;
    if (iterations < 100_000 || iterations > 10_000_000) throw new Error("BAD_FILE");
    const salt = bytes.subarray(o, o + 16); o += 16;
    const iv = bytes.subarray(o, o + 12); o += 12;
    const key = await passwordKey(password || "", salt, iterations);
    return unpack(await open(key, bytes.subarray(0, o), iv, bytes.subarray(o)));
  }
  if (kind === "key") {
    const { xwing } = await pq();
    const ct = bytes.subarray(o, o + 1120); o += 1120;
    const iv = bytes.subarray(o, o + 12); o += 12;
    if (!secretKey || secretKey.length !== 32) throw new Error("WRONG_KEY");
    const shared = xwing.decapsulate(ct, secretKey);
    const key = await kemKey(shared, bytes.subarray(0, o));
    shared.fill(0);
    return unpack(await open(key, bytes.subarray(0, o), iv, bytes.subarray(o)));
  }
  throw new Error("BAD_FILE");
}

export function download(bytes, name, type = "application/octet-stream") {
  const url = URL.createObjectURL(new Blob([bytes], { type }));
  const a = Object.assign(document.createElement("a"), { href: url, download: name });
  document.body.append(a);
  a.click();
  a.remove();
  setTimeout(() => URL.revokeObjectURL(url), 30_000);
}

export const readFile = async (file) => new Uint8Array(await file.arrayBuffer());
export const textBytes = (s) => enc.encode(s);
export const bytesText = (b) => dec.decode(b);

export async function copy(btn, text) {
  try { await navigator.clipboard.writeText(text); btn.textContent = "Copied"; } catch { btn.textContent = "Select and copy"; }
  setTimeout(() => (btn.textContent = btn.dataset.label || "Copy"), 1400);
}
