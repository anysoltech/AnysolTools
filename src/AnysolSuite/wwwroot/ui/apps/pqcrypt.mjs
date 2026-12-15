// Quantum-safe Encrypt: files or text, with a password (AES-256-GCM) or with someone's public key
// (X-Wing: ML-KEM-768 + X25519, then AES-256-GCM). Nothing is uploaded.
const V = new URL(import.meta.url).searchParams.get("v") || "";
const C = await import(`/ui/pqc.mjs?v=${V}`);
const esc = (s) => String(s).replace(/[&<>"']/g, (c) => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" }[c]));

export function mount({ host }) {
  host.innerHTML = `
    <div class="app pq">
      <div class="app-row pq-top">
        <div class="seg pq-tab" role="tablist" aria-label="Action">
          <button type="button" data-v="enc" class="active">Encrypt</button><button type="button" data-v="dec">Decrypt</button><button type="button" data-v="keys">Make a key pair</button>
        </div>
        <span class="pq-badge" title="ML-KEM-768 (FIPS 203) + X25519 hybrid key exchange, AES-256-GCM encryption">Quantum-safe · runs on your device</span>
      </div>

      <section class="pq-pane" data-pane="enc">
        <div class="app-row">
          <div class="field"><label>Protect with</label><div class="seg pq-how"><button type="button" data-v="password" class="active">Password</button><button type="button" data-v="key">Recipient's public key</button></div></div>
          <div class="field"><label>Encrypt</label><div class="seg pq-what"><button type="button" data-v="file" class="active">A file</button><button type="button" data-v="text">Text</button></div></div>
        </div>
        <div class="pq-in-file"><input type="file" class="pq-file" aria-label="File to encrypt"></div>
        <div class="field pq-in-text" hidden><label for="pq-text">Text to encrypt</label><textarea id="pq-text" rows="5" placeholder="Type or paste a message"></textarea></div>
        <div class="app-row pq-pw">
          <div class="field"><label for="pq-p1">Password</label><input id="pq-p1" type="password" autocomplete="new-password"></div>
          <div class="field"><label for="pq-p2">Repeat password</label><input id="pq-p2" type="password" autocomplete="new-password"></div>
        </div>
        <div class="pq-meter" hidden><span></span></div>
        <div class="field pq-pub" hidden><label for="pq-pub">Recipient's public key</label><textarea id="pq-pub" rows="4" class="mono" placeholder="-----BEGIN ${C.LABEL.kemPub}-----"></textarea><small class="muted pq-fp"></small></div>
        <button type="button" class="btn primary pq-go">Encrypt</button>
      </section>

      <section class="pq-pane" data-pane="dec" hidden>
        <div class="app-row">
          <div class="field"><label>Decrypt</label><div class="seg pq-dwhat"><button type="button" data-v="file" class="active">A file</button><button type="button" data-v="text">Text</button></div></div>
        </div>
        <div class="pq-din-file"><input type="file" class="pq-dfile" aria-label="Encrypted file"></div>
        <div class="field pq-din-text" hidden><label for="pq-dtext">Encrypted message</label><textarea id="pq-dtext" rows="5" class="mono" placeholder="-----BEGIN ${C.LABEL.msg}-----"></textarea></div>
        <p class="muted pq-kind"></p>
        <div class="field pq-dpw" hidden><label for="pq-dp">Password</label><input id="pq-dp" type="password" autocomplete="current-password"></div>
        <div class="field pq-dsec" hidden><label for="pq-sec">Your secret key</label><textarea id="pq-sec" rows="3" class="mono" placeholder="-----BEGIN ${C.LABEL.kemSec}-----"></textarea></div>
        <button type="button" class="btn primary pq-dgo">Decrypt</button>
      </section>

      <section class="pq-pane" data-pane="keys" hidden>
        <p class="muted">Make a key pair, then give your <b>public key</b> to anyone who should send you files. Only your <b>secret key</b> can open them, so keep it safe: it can't be recovered.</p>
        <button type="button" class="btn primary pq-gen" style="width:auto">Make a new key pair</button>
        <div class="pq-keys" hidden>
          <div class="app-out"><div class="app-out-head"><strong>Public key</strong><small class="muted pq-kfp"></small></div><pre class="pq-kpub"></pre>
            <div class="app-row"><button type="button" class="btn small" data-copy="pub" data-label="Copy">Copy</button><button type="button" class="btn small" data-save="pub">Download</button></div></div>
          <div class="app-out"><div class="app-out-head"><strong>Secret key</strong><small class="muted">keep private</small></div><pre class="pq-ksec"></pre>
            <div class="app-row"><button type="button" class="btn small" data-copy="sec" data-label="Copy">Copy</button><button type="button" class="btn small" data-save="sec">Download</button></div></div>
        </div>
      </section>

      <p class="error pq-err" hidden></p>
      <div class="app-out pq-out" hidden></div>
      <details class="app-help"><summary>How it works</summary>
        <p class="muted">Everything happens in your browser; nothing is uploaded. With a password, a 256-bit key is derived using PBKDF2-SHA-512 (${C.PBKDF2_ITER.toLocaleString()} rounds) and the data is sealed with AES-256-GCM. With a public key, a fresh shared secret is agreed using X-Wing, a hybrid of the post-quantum ML-KEM-768 (NIST FIPS 203) and classic X25519, so the file stays safe even if one of them is broken. AES-256 keeps 128-bit strength against quantum computers. The tag on every file detects any tampering.</p>
      </details>
    </div>`;
  const q = (s) => host.querySelector(s);
  const state = { tab: "enc", how: "password", what: "file", dwhat: "file", keys: null };
  const err = (m) => { q(".pq-err").textContent = m || ""; q(".pq-err").hidden = !m; };
  const out = (html) => { q(".pq-out").innerHTML = html || ""; q(".pq-out").hidden = !html; };

  function seg(sel, key, after) {
    q(sel).addEventListener("click", (e) => {
      const b = e.target.closest("button"); if (!b) return;
      q(sel).querySelectorAll("button").forEach((x) => x.classList.toggle("active", x === b));
      state[key] = b.dataset.v; err(""); out(""); after?.();
    });
  }
  function sync() {
    host.querySelectorAll(".pq-pane").forEach((p) => (p.hidden = p.dataset.pane !== state.tab));
    q(".pq-in-file").hidden = state.what !== "file";
    q(".pq-in-text").hidden = state.what !== "text";
    q(".pq-pw").hidden = state.how !== "password";
    q(".pq-meter").hidden = state.how !== "password" || !q("#pq-p1").value;
    q(".pq-pub").hidden = state.how !== "key";
    q(".pq-din-file").hidden = state.dwhat !== "file";
    q(".pq-din-text").hidden = state.dwhat !== "text";
  }
  seg(".pq-tab", "tab", sync); seg(".pq-how", "how", sync); seg(".pq-what", "what", sync); seg(".pq-dwhat", "dwhat", () => { sync(); detect(); });

  // a quick strength hint while typing the password
  q("#pq-p1").addEventListener("input", () => {
    const p = q("#pq-p1").value;
    const pool = (/[a-z]/.test(p) ? 26 : 0) + (/[A-Z]/.test(p) ? 26 : 0) + (/\d/.test(p) ? 10 : 0) + (/[^A-Za-z0-9]/.test(p) ? 33 : 0);
    const bits = p.length * Math.log2(Math.max(pool, 1)) * (new Set(p).size < p.length / 2 ? 0.6 : 1);
    const lvl = bits < 40 ? 0 : bits < 60 ? 1 : bits < 80 ? 2 : 3;
    const m = q(".pq-meter");
    m.dataset.l = lvl;
    m.querySelector("span").textContent = ["Weak: anyone could guess this", "Fair: use a longer password", "Strong", "Very strong"][lvl];
    sync();
  });

  const readPub = () => C.unarmor(q("#pq-pub").value, C.LABEL.kemPub);
  q("#pq-pub").addEventListener("input", async () => {
    const k = readPub();
    q(".pq-fp").textContent = k?.length === 1216 ? `Fingerprint ${await C.fingerprint(k)}. Check it with the recipient.` : q("#pq-pub").value.trim() ? "This doesn't look like an Anysol public key." : "";
  });

  async function busy(btn, label, fn) {
    const t = btn.textContent; btn.disabled = true; btn.textContent = label;
    try { await fn(); } catch (e) { if (!["WRONG_KEY", "BAD_FILE"].includes(e.message)) console.error(e); err(e.message === "WRONG_KEY" ? "That password or key doesn't open this. Check it and try again." : e.message === "BAD_FILE" ? "This isn't something encrypted with this tool." : "Something went wrong: " + e.message); }
    finally { btn.disabled = false; btn.textContent = t; }
  }

  q(".pq-go").addEventListener("click", (e) => busy(e.currentTarget, "Encrypting…", async () => {
    err(""); out("");
    let data, name;
    if (state.what === "file") {
      const f = q(".pq-file").files[0];
      if (!f) return err("Choose a file to encrypt.");
      if (f.size > 1024 * 1024 * 1024) return err("Files up to 1 GB can be encrypted in the browser.");
      data = await C.readFile(f); name = f.name;
    } else {
      if (!q("#pq-text").value) return err("Type the text to encrypt.");
      data = C.textBytes(q("#pq-text").value); name = "";
    }
    let blob;
    if (state.how === "password") {
      const p = q("#pq-p1").value;
      if (p.length < 8) return err("Use a password of at least 8 characters.");
      if (p !== q("#pq-p2").value) return err("The two passwords don't match.");
      blob = await C.encryptWithPassword(data, name, p);
    } else {
      const k = readPub();
      if (!k || k.length !== 1216) return err("Paste the recipient's public key (from “Make a key pair”).");
      blob = await C.encryptForKey(data, name, k);
    }
    if (state.what === "file") {
      C.download(blob, `${name}.anysolq`);
      out(`<strong>✓ Encrypted</strong><span class="muted">Saved <b>${esc(name)}.anysolq</b> (${blob.length.toLocaleString()} bytes). Open it with this tool's Decrypt tab.</span>`);
    } else {
      const text = C.armor(C.LABEL.msg, blob);
      out(`<div class="app-out-head"><strong>✓ Encrypted message</strong></div><pre>${esc(text)}</pre><div class="app-row"><button type="button" class="btn small pq-copy" data-label="Copy">Copy</button></div>`);
      q(".pq-copy").onclick = (ev) => C.copy(ev.currentTarget, text);
    }
  }));

  // ------------------------------------------------------------ decrypt
  let encBytes = null;
  async function detect() {
    encBytes = null;
    if (state.dwhat === "file") {
      const f = q(".pq-dfile").files[0];
      if (f) encBytes = await C.readFile(f);
    } else encBytes = C.unarmor(q("#pq-dtext").value, C.LABEL.msg);
    const kind = encBytes && C.inspect(encBytes);
    q(".pq-kind").textContent = !encBytes ? "" : kind === "password" ? "Locked with a password." : kind === "key" ? "Locked for a key pair: paste your secret key." : "This isn't something encrypted with this tool.";
    q(".pq-dpw").hidden = kind !== "password";
    q(".pq-dsec").hidden = kind !== "key";
  }
  q(".pq-dfile").addEventListener("change", detect);
  q("#pq-dtext").addEventListener("input", detect);

  q(".pq-dgo").addEventListener("click", (e) => busy(e.currentTarget, "Decrypting…", async () => {
    err(""); out("");
    if (!encBytes) return err(state.dwhat === "file" ? "Choose the encrypted file." : "Paste the encrypted message.");
    const kind = C.inspect(encBytes);
    if (!kind) return err("This isn't something encrypted with this tool.");
    const secretKey = kind === "key" ? C.unarmor(q("#pq-sec").value, C.LABEL.kemSec) : null;
    if (kind === "key" && !secretKey) return err("Paste your secret key.");
    const { name, data } = await C.decrypt(encBytes, { password: q("#pq-dp").value, secretKey });
    if (name) {
      C.download(data, name);
      out(`<strong>✓ Decrypted and verified</strong><span class="muted">Saved <b>${esc(name)}</b> (${data.length.toLocaleString()} bytes).</span>`);
    } else {
      const text = C.bytesText(data);
      out(`<div class="app-out-head"><strong>✓ Decrypted and verified</strong></div><pre>${esc(text)}</pre><div class="app-row"><button type="button" class="btn small pq-copy" data-label="Copy">Copy</button></div>`);
      q(".pq-copy").onclick = (ev) => C.copy(ev.currentTarget, text);
    }
  }));

  // ------------------------------------------------------------ keys
  q(".pq-gen").addEventListener("click", (e) => busy(e.currentTarget, "Making keys…", async () => {
    const { xwing } = await C.pq();
    const k = xwing.keygen();
    state.keys = { pub: C.armor(C.LABEL.kemPub, k.publicKey), sec: C.armor(C.LABEL.kemSec, k.secretKey) };
    q(".pq-kpub").textContent = state.keys.pub;
    q(".pq-ksec").textContent = state.keys.sec;
    q(".pq-kfp").textContent = `Fingerprint ${await C.fingerprint(k.publicKey)}`;
    q(".pq-keys").hidden = false;
  }));
  q(".pq-keys").addEventListener("click", (e) => {
    const b = e.target.closest("button"); if (!b || !state.keys) return;
    if (b.dataset.copy) C.copy(b, state.keys[b.dataset.copy]);
    if (b.dataset.save) C.download(C.textBytes(state.keys[b.dataset.save]), b.dataset.save === "pub" ? "anysol-public-key.txt" : "anysol-SECRET-key.txt", "text/plain");
  });

  sync();
  return { setFiles() {}, destroy() { state.keys = null; encBytes = null; } };
}
