// Image ⇄ Base64: turn an image into a data URI (for HTML, CSS or JSON) and back into a file.
const V = new URL(import.meta.url).searchParams.get("v") || "";
const K = await import(`/ui/kit.mjs?v=${V}`);
const TYPES = { "image/png": "png", "image/jpeg": "jpg", "image/gif": "gif", "image/webp": "webp", "image/svg+xml": "svg", "image/avif": "avif", "image/x-icon": "ico", "image/bmp": "bmp" };

export function mount({ host }) {
  host.innerHTML = `
    <div class="app">
      <div class="seg ib-tab"><button type="button" data-v="to" class="active">Image → Base64</button><button type="button" data-v="from">Base64 → Image</button></div>
      <section class="ib-to">
        <input type="file" class="ib-file" accept="image/*" aria-label="Image">
        <div class="ib-res" hidden>
          <div class="ib-prev"><img alt="Preview"></div>
          <p class="muted ib-meta"></p>
          ${["Data URI", "Base64 only", "HTML", "CSS"].map((l, i) => `<div class="field"><label>${l}</label><textarea readonly rows="${i ? 2 : 4}" class="mono ib-o" data-i="${i}"></textarea><button type="button" class="btn small ib-c" data-i="${i}" style="align-self:flex-start">Copy</button></div>`).join("")}
        </div>
      </section>
      <section class="ib-from" hidden>
        <div class="field"><label for="ib-in">Paste Base64 or a data: URI</label><textarea id="ib-in" rows="6" class="mono"></textarea></div>
        <div class="ib-res2" hidden><div class="ib-prev"><img alt="Decoded image"></div><p class="muted ib-meta2"></p><button type="button" class="btn primary ib-dl" style="width:auto">Download image</button></div>
      </section>
      <p class="error ib-err" hidden></p>
    </div>`;
  const q = (s) => host.querySelector(s);
  let out = [], decoded = null, url = null;
  const setUrl = (u) => { if (url) URL.revokeObjectURL(url); url = u; return u; };
  q(".ib-tab").addEventListener("click", (e) => {
    const b = e.target.closest("button"); if (!b) return;
    q(".ib-tab").querySelectorAll("button").forEach((x) => x.classList.toggle("active", x === b));
    q(".ib-to").hidden = b.dataset.v !== "to"; q(".ib-from").hidden = b.dataset.v !== "from"; K.say(q(".ib-err"), "");
  });
  q(".ib-file").addEventListener("change", async () => {
    const f = q(".ib-file").files[0]; if (!f) return;
    if (f.size > 10 * 1048576) return K.say(q(".ib-err"), "Choose an image under 10 MB: larger data URIs slow pages down.");
    K.say(q(".ib-err"), "");
    const type = f.type || "image/png";
    const b64 = await new Promise((r) => { const fr = new FileReader(); fr.onload = () => r(String(fr.result).split(",")[1]); fr.readAsDataURL(f); });
    const uri = `data:${type};base64,${b64}`;
    out = [uri, b64, `<img src="${uri}" alt="">`, `background-image: url("${uri}");`];
    host.querySelectorAll(".ib-o").forEach((t, i) => (t.value = out[i]));
    q(".ib-prev img").src = setUrl(URL.createObjectURL(f));
    q(".ib-meta").textContent = `${f.name} · ${K.fmtSize(f.size)} → ${K.fmtSize(uri.length)} as text (+${Math.round((uri.length / f.size - 1) * 100)}%)`;
    q(".ib-res").hidden = false;
  });
  host.addEventListener("click", (e) => { const b = e.target.closest(".ib-c"); if (b) K.copyText(b, out[b.dataset.i]); });
  q("#ib-in").addEventListener("input", () => {
    const raw = q("#ib-in").value.trim();
    decoded = null; q(".ib-res2").hidden = true; K.say(q(".ib-err"), "");
    if (!raw) return;
    const m = /^data:([\w/+.-]+)?(;base64)?,/i.exec(raw);
    const b64 = (m ? raw.slice(m[0].length) : raw).replace(/\s+/g, "").replace(/-/g, "+").replace(/_/g, "/");
    let bytes;
    try { const bin = atob(b64); bytes = Uint8Array.from(bin, (c) => c.charCodeAt(0)); } catch { return K.say(q(".ib-err"), "That isn't valid Base64."); }
    const sig = (...s) => s.every((v, i) => bytes[i] === v);
    const type = m?.[1] || (sig(0x89, 0x50) ? "image/png" : sig(0xff, 0xd8) ? "image/jpeg" : sig(0x47, 0x49, 0x46) ? "image/gif" : sig(0x52, 0x49, 0x46, 0x46) ? "image/webp" : sig(0x42, 0x4d) ? "image/bmp" : /^\s*</.test(new TextDecoder().decode(bytes.subarray(0, 64))) ? "image/svg+xml" : "");
    if (!TYPES[type]) return K.say(q(".ib-err"), "This doesn't decode to a known image type.");
    decoded = new Blob([bytes], { type });
    q(".ib-res2 img").src = setUrl(URL.createObjectURL(decoded));
    q(".ib-meta2").textContent = `${type} · ${K.fmtSize(bytes.length)}`;
    q(".ib-res2").hidden = false;
  });
  q(".ib-dl").addEventListener("click", () => decoded && K.download(decoded, `image.${TYPES[decoded.type]}`));
  return { setFiles() {}, destroy() { setUrl(null); } };
}
