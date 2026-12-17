// 2FA Code Generator: time-based one-time codes (RFC 6238) from a setup key or otpauth:// link,
// computed with Web Crypto. The key is kept only in this page's memory.
const V = new URL(import.meta.url).searchParams.get("v") || "";
const K = await import(`/ui/kit.mjs?v=${V}`);

export function base32(s) {
  const A = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
  const clean = s.toUpperCase().replace(/[\s=-]/g, "");
  if (!clean || /[^A-Z2-7]/.test(clean)) return null;
  const out = [];
  let bits = 0, val = 0;
  for (const ch of clean) {
    val = (val << 5) | A.indexOf(ch); bits += 5;
    if (bits >= 8) { out.push((val >>> (bits - 8)) & 255); bits -= 8; }
  }
  return new Uint8Array(out);
}

export async function code(secret, { digits = 6, period = 30, algo = "SHA-1", time = Date.now() } = {}) {
  const counter = Math.floor(time / 1000 / period);
  const msg = new Uint8Array(8);
  new DataView(msg.buffer).setUint32(0, Math.floor(counter / 2 ** 32));
  new DataView(msg.buffer).setUint32(4, counter >>> 0);
  const key = await crypto.subtle.importKey("raw", secret, { name: "HMAC", hash: algo }, false, ["sign"]);
  const h = new Uint8Array(await crypto.subtle.sign("HMAC", key, msg));
  const o = h[h.length - 1] & 15;
  const n = ((h[o] & 127) << 24) | (h[o + 1] << 16) | (h[o + 2] << 8) | h[o + 3];
  return String(n % 10 ** digits).padStart(digits, "0");
}

function parseUri(s) {
  try {
    const u = new URL(s.trim());
    if (u.protocol !== "otpauth:" || u.host !== "totp") return null;
    const p = u.searchParams;
    const label = decodeURIComponent(u.pathname.slice(1));
    return {
      secret: p.get("secret") || "", label: p.get("issuer") ? `${p.get("issuer")} (${label.replace(/^[^:]*:/, "")})` : label,
      digits: Number(p.get("digits")) || 6, period: Number(p.get("period")) || 30,
      algo: ({ SHA256: "SHA-256", SHA512: "SHA-512" })[(p.get("algorithm") || "").toUpperCase()] || "SHA-1",
    };
  } catch { return null; }
}

export function mount({ host }) {
  host.innerHTML = `
    <div class="app">
      <div class="field"><label for="tp-k">Setup key or otpauth:// link</label><input id="tp-k" class="mono" autocomplete="off" spellcheck="false" placeholder="JBSW Y3DP EHPK 3PXP"></div>
      <div class="app-row">
        <div class="field"><label for="tp-d">Digits</label><select id="tp-d"><option>6</option><option>8</option></select></div>
        <div class="field"><label for="tp-p">Every (seconds)</label><select id="tp-p"><option>30</option><option>60</option></select></div>
        <div class="field"><label for="tp-a">Algorithm</label><select id="tp-a"><option value="SHA-1">SHA-1 (standard)</option><option value="SHA-256">SHA-256</option><option value="SHA-512">SHA-512</option></select></div>
      </div>
      <p class="error tp-err" hidden></p>
      <div class="tp-out" hidden>
        <div class="tp-label muted"></div>
        <div class="tp-row"><span class="tp-code mono"></span><svg class="tp-ring" viewBox="0 0 36 36"><circle cx="18" cy="18" r="15" /><circle class="tp-left" cx="18" cy="18" r="15" /></svg><button type="button" class="btn small tp-copy">Copy</button></div>
        <div class="muted tp-next"></div>
      </div>
      <p class="muted">Use this to check a 2FA setup or as an emergency backup. The key is never sent or saved: it is forgotten when you leave this page. Keep your setup keys as safe as your passwords.</p>
    </div>`;
  const q = (s) => host.querySelector(s);
  let timer = null, current = "";
  async function tick() {
    const raw = q("#tp-k").value.trim();
    const uri = raw.startsWith("otpauth://") ? parseUri(raw) : null;
    if (uri) { q("#tp-d").value = String(uri.digits); q("#tp-p").value = String(uri.period); q("#tp-a").value = uri.algo; }
    const secret = base32(uri ? uri.secret : raw);
    if (!raw) { q(".tp-out").hidden = true; K.say(q(".tp-err"), ""); return; }
    if (!secret || secret.length < 10) { q(".tp-out").hidden = true; K.say(q(".tp-err"), "That isn't a valid setup key (letters A–Z and digits 2–7, at least 16 characters)."); return; }
    K.say(q(".tp-err"), "");
    const opts = { digits: Number(q("#tp-d").value), period: Number(q("#tp-p").value), algo: q("#tp-a").value };
    const now = Date.now();
    current = await code(secret, { ...opts, time: now });
    const next = await code(secret, { ...opts, time: now + opts.period * 1000 });
    const left = opts.period - Math.floor(now / 1000) % opts.period;
    q(".tp-code").textContent = current.replace(/(\d{3,4})(?=\d{3,4}$)/, "$1 ");
    q(".tp-label").textContent = uri?.label || "";
    q(".tp-next").textContent = `Next: ${next} · changes in ${left}s`;
    q(".tp-left").style.strokeDashoffset = String(94.25 * (1 - left / opts.period));
    q(".tp-out").hidden = false;
  }
  host.addEventListener("input", tick);
  host.addEventListener("change", tick);
  q(".tp-copy").addEventListener("click", (e) => K.copyText(e.currentTarget, current));
  timer = setInterval(tick, 1000);
  return { setFiles() {}, destroy() { clearInterval(timer); q("#tp-k").value = ""; } };
}
