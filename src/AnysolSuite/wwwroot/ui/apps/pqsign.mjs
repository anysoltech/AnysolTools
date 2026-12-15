// Quantum-safe Signatures: sign files or text with ML-DSA-65 (NIST FIPS 204) and verify them. Nothing is uploaded.
const V = new URL(import.meta.url).searchParams.get("v") || "";
const C = await import(`/ui/pqc.mjs?v=${V}`);
const esc = (s) => String(s).replace(/[&<>"']/g, (c) => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" }[c]));
const CONTEXT = new TextEncoder().encode("anysol-sign-v1");

export function mount({ host }) {
  host.innerHTML = `
    <div class="app pq">
      <div class="app-row pq-top">
        <div class="seg pq-tab" role="tablist" aria-label="Action">
          <button type="button" data-v="sign" class="active">Sign</button><button type="button" data-v="verify">Verify</button><button type="button" data-v="keys">Make a key pair</button>
        </div>
        <span class="pq-badge" title="ML-DSA-65, NIST FIPS 204">Quantum-safe · runs on your device</span>
      </div>
      <div class="app-row pq-what-row">
        <div class="field"><label>What</label><div class="seg pq-what"><button type="button" data-v="file" class="active">A file</button><button type="button" data-v="text">Text</button></div></div>
      </div>
      <div class="pq-in-file"><input type="file" class="pq-file" aria-label="File"></div>
      <div class="field pq-in-text" hidden><label for="sg-text">Text</label><textarea id="sg-text" rows="5"></textarea></div>

      <section class="pq-pane" data-pane="sign">
        <div class="field"><label for="sg-sec">Your secret signing key</label><textarea id="sg-sec" rows="3" class="mono" placeholder="-----BEGIN ${C.LABEL.dsaSec}-----"></textarea></div>
        <button type="button" class="btn primary sg-go">Sign</button>
      </section>
      <section class="pq-pane" data-pane="verify" hidden>
        <div class="field"><label for="sg-sig">Signature</label><textarea id="sg-sig" rows="4" class="mono" placeholder="-----BEGIN ${C.LABEL.sig}-----"></textarea>
          <input type="file" class="sg-sigfile" accept=".txt,.sig,text/plain" aria-label="Signature file"></div>
        <div class="field"><label for="sg-pub">Signer's public key</label><textarea id="sg-pub" rows="4" class="mono" placeholder="-----BEGIN ${C.LABEL.dsaPub}-----"></textarea><small class="muted sg-fp"></small></div>
        <button type="button" class="btn primary sg-vgo">Verify</button>
      </section>
      <section class="pq-pane" data-pane="keys" hidden>
        <p class="muted">Share your <b>public key</b> so others can check your signatures. Keep your <b>secret key</b> private: anyone who has it can sign as you.</p>
        <button type="button" class="btn primary sg-gen" style="width:auto">Make a new key pair</button>
        <div class="pq-keys" hidden>
          <div class="app-out"><div class="app-out-head"><strong>Public key</strong><small class="muted sg-kfp"></small></div><pre class="sg-kpub"></pre>
            <div class="app-row"><button type="button" class="btn small" data-copy="pub" data-label="Copy">Copy</button><button type="button" class="btn small" data-save="pub">Download</button></div></div>
          <div class="app-out"><div class="app-out-head"><strong>Secret key</strong><small class="muted">keep private</small></div><pre class="sg-ksec"></pre>
            <div class="app-row"><button type="button" class="btn small" data-copy="sec" data-label="Copy">Copy</button><button type="button" class="btn small" data-save="sec">Download</button></div></div>
        </div>
      </section>

      <p class="error pq-err" hidden></p>
      <div class="app-out pq-out" hidden></div>
      <details class="app-help"><summary>How it works</summary>
        <p class="muted">ML-DSA-65 is the post-quantum signature standard published by NIST as FIPS 204 (formerly CRYSTALS-Dilithium). A signature proves the file was signed by the holder of the secret key and has not changed by a single byte since. Keys and files stay in your browser.</p>
      </details>
    </div>`;
  const q = (s) => host.querySelector(s);
  const state = { tab: "sign", what: "file", keys: null };
  const err = (m) => { q(".pq-err").textContent = m || ""; q(".pq-err").hidden = !m; };
  const out = (html) => { q(".pq-out").innerHTML = html || ""; q(".pq-out").hidden = !html; };
  function seg(sel, key) {
    q(sel).addEventListener("click", (e) => {
      const b = e.target.closest("button"); if (!b) return;
      q(sel).querySelectorAll("button").forEach((x) => x.classList.toggle("active", x === b));
      state[key] = b.dataset.v; err(""); out(""); sync();
    });
  }
  function sync() {
    host.querySelectorAll(".pq-pane").forEach((p) => (p.hidden = p.dataset.pane !== state.tab));
    const keys = state.tab === "keys";
    q(".pq-what-row").hidden = keys;
    q(".pq-in-file").hidden = keys || state.what !== "file";
    q(".pq-in-text").hidden = keys || state.what !== "text";
  }
  seg(".pq-tab", "tab"); seg(".pq-what", "what");

  async function message() {
    if (state.what === "file") {
      const f = q(".pq-file").files[0];
      if (!f) throw new Error("NEED:Choose the file.");
      if (f.size > 1024 * 1024 * 1024) throw new Error("NEED:Files up to 1 GB can be signed in the browser.");
      return { data: await C.readFile(f), name: f.name };
    }
    if (!q("#sg-text").value) throw new Error("NEED:Type the text.");
    return { data: C.textBytes(q("#sg-text").value), name: "message" };
  }
  async function busy(btn, label, fn) {
    const t = btn.textContent; btn.disabled = true; btn.textContent = label; err(""); out("");
    try { await fn(); } catch (e) { if (String(e.message).startsWith("NEED:")) err(e.message.slice(5)); else { console.error(e); err("Something went wrong: " + e.message); } }
    finally { btn.disabled = false; btn.textContent = t; }
  }

  q(".sg-go").addEventListener("click", (e) => busy(e.currentTarget, "Signing…", async () => {
    const sk = C.unarmor(q("#sg-sec").value, C.LABEL.dsaSec);
    if (!sk || sk.length !== 4032) throw new Error("NEED:Paste your secret signing key (from “Make a key pair”).");
    const { data, name } = await message();
    const { ml_dsa65 } = await C.pq();
    const sig = ml_dsa65.sign(data, sk, { context: CONTEXT });
    const text = C.armor(C.LABEL.sig, sig);
    out(`<div class="app-out-head"><strong>✓ Signed</strong><small class="muted">${esc(name)}</small></div><pre>${esc(text)}</pre>
      <div class="app-row"><button type="button" class="btn small sg-c" data-label="Copy">Copy</button><button type="button" class="btn small sg-d">Download .sig</button></div>`);
    q(".sg-c").onclick = (ev) => C.copy(ev.currentTarget, text);
    q(".sg-d").onclick = () => C.download(C.textBytes(text), `${name}.sig`, "text/plain");
  }));

  q(".sg-sigfile").addEventListener("change", async (e) => {
    const f = e.target.files[0];
    if (f && f.size < 100_000) q("#sg-sig").value = await f.text();
  });
  q("#sg-pub").addEventListener("input", async () => {
    const k = C.unarmor(q("#sg-pub").value, C.LABEL.dsaPub);
    q(".sg-fp").textContent = k?.length === 1952 ? `Fingerprint ${await C.fingerprint(k)}` : q("#sg-pub").value.trim() ? "This doesn't look like an Anysol signing public key." : "";
  });
  q(".sg-vgo").addEventListener("click", (e) => busy(e.currentTarget, "Checking…", async () => {
    const sig = C.unarmor(q("#sg-sig").value, C.LABEL.sig);
    if (!sig) throw new Error("NEED:Paste the signature or choose the .sig file.");
    const pk = C.unarmor(q("#sg-pub").value, C.LABEL.dsaPub);
    if (!pk || pk.length !== 1952) throw new Error("NEED:Paste the signer's public key.");
    const { data } = await message();
    const { ml_dsa65 } = await C.pq();
    let ok = false;
    try { ok = sig.length === 3309 && ml_dsa65.verify(sig, data, pk, { context: CONTEXT }); } catch { ok = false; }
    const fp = await C.fingerprint(pk);
    out(ok
      ? `<strong class="ok">✓ Valid signature</strong><span class="muted">Signed by the key with fingerprint <b class="mono">${fp}</b>, and unchanged since it was signed.</span>`
      : `<strong class="bad">✗ Not valid</strong><span class="muted">The ${state.what === "file" ? "file" : "text"} was changed after signing, or it was signed with a different key.</span>`);
  }));

  q(".sg-gen").addEventListener("click", (e) => busy(e.currentTarget, "Making keys…", async () => {
    const { ml_dsa65 } = await C.pq();
    const k = ml_dsa65.keygen();
    state.keys = { pub: C.armor(C.LABEL.dsaPub, k.publicKey), sec: C.armor(C.LABEL.dsaSec, k.secretKey) };
    k.secretKey.fill(0);
    q(".sg-kpub").textContent = state.keys.pub;
    q(".sg-ksec").textContent = state.keys.sec;
    q(".sg-kfp").textContent = `Fingerprint ${await C.fingerprint(k.publicKey)}`;
    q(".pq-keys").hidden = false;
  }));
  q(".pq-keys").addEventListener("click", (e) => {
    const b = e.target.closest("button"); if (!b || !state.keys) return;
    if (b.dataset.copy) C.copy(b, state.keys[b.dataset.copy]);
    if (b.dataset.save) C.download(C.textBytes(state.keys[b.dataset.save]), b.dataset.save === "pub" ? "anysol-signing-public-key.txt" : "anysol-signing-SECRET-key.txt", "text/plain");
  });
  sync();
  return { setFiles() {}, destroy() { state.keys = null; } };
}
