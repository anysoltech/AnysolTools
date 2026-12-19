// Favicon generator: favicon.ico (16/32/48) plus PNGs for phones, from an image, text or emoji.
const V = new URL(import.meta.url).searchParams.get("v") || "";
const K = await import(`/ui/kit.mjs?v=${V}`);
const PNGS = [["favicon-16x16.png", 16], ["favicon-32x32.png", 32], ["apple-touch-icon.png", 180], ["android-chrome-192x192.png", 192], ["android-chrome-512x512.png", 512]];

/** An ICO file holding PNG images (supported by every current browser and Windows Vista+). */
function makeIco(pngs) {
  const head = new DataView(new ArrayBuffer(6 + 16 * pngs.length));
  head.setUint16(2, 1, true); head.setUint16(4, pngs.length, true);
  let off = head.byteLength;
  pngs.forEach(({ size, data }, i) => {
    const o = 6 + 16 * i;
    head.setUint8(o, size >= 256 ? 0 : size); head.setUint8(o + 1, size >= 256 ? 0 : size);
    head.setUint16(o + 4, 1, true); head.setUint16(o + 6, 32, true);
    head.setUint32(o + 8, data.length, true); head.setUint32(o + 12, off, true);
    off += data.length;
  });
  return new Blob([head.buffer, ...pngs.map((p) => p.data)], { type: "image/x-icon" });
}

export function mount({ host }) {
  host.innerHTML = `
    <div class="app">
      <div class="seg fv-src"><button type="button" data-v="img" class="active">From image</button><button type="button" data-v="text">From text or emoji</button></div>
      <input type="file" class="fv-file" accept="image/*" aria-label="Image">
      <div class="app-row fv-textrow" hidden>
        <div class="field"><label for="fv-text">Text (1–3 letters or an emoji)</label><input id="fv-text" maxlength="3" value="A"></div>
        <div class="field"><label for="fv-fg">Text colour</label><input id="fv-fg" type="color" value="#ffffff"></div>
      </div>
      <div class="app-row">
        <div class="field"><label for="fv-bg">Background</label><input id="fv-bg" type="color" value="#0d3582"></div>
        <div class="field"><label for="fv-shape">Shape</label><select id="fv-shape"><option value="sq">Square</option><option value="rd" selected>Rounded</option><option value="ci">Circle</option><option value="none">Transparent (image only)</option></select></div>
        <div class="field"><label for="fv-pad">Padding</label><input id="fv-pad" type="range" min="0" max="30" value="8"></div>
      </div>
      <div class="fv-prev" style="display:flex;gap:18px;align-items:flex-end;flex-wrap:wrap"></div>
      <p class="error fv-err" hidden></p>
      <button type="button" class="btn primary fv-dl" style="width:auto;align-self:flex-start">Download favicon pack (.zip)</button>
      <div class="field"><label>Paste into your page's &lt;head&gt;</label><textarea readonly rows="5" class="mono fv-html"></textarea><button type="button" class="btn small fv-copy" style="align-self:flex-start">Copy</button></div>
    </div>`;
  const q = (s) => host.querySelector(s);
  let src = "text", img = null;
  const html = `<link rel="icon" href="/favicon.ico" sizes="48x48">
<link rel="icon" type="image/png" sizes="32x32" href="/favicon-32x32.png">
<link rel="apple-touch-icon" href="/apple-touch-icon.png">
<link rel="manifest" href="/site.webmanifest">`;
  q(".fv-html").value = html;

  function render(size) {
    const c = document.createElement("canvas"); c.width = c.height = size;
    const x = c.getContext("2d"), shape = q("#fv-shape").value, pad = (+q("#fv-pad").value / 100) * size;
    x.save();
    if (shape !== "none") {
      x.beginPath();
      if (shape === "ci") x.arc(size / 2, size / 2, size / 2, 0, Math.PI * 2); else x.roundRect(0, 0, size, size, shape === "rd" ? size * 0.2 : 0);
      x.fillStyle = q("#fv-bg").value; x.fill(); x.clip();
    }
    const inner = size - pad * 2;
    if (src === "img" && img) {
      const s = Math.min(inner / img.width, inner / img.height), w = img.width * s, h = img.height * s;
      x.imageSmoothingQuality = "high"; x.drawImage(img, (size - w) / 2, (size - h) / 2, w, h);
    } else {
      const t = q("#fv-text").value || "A";
      x.fillStyle = q("#fv-fg").value; x.textAlign = "center"; x.textBaseline = "middle";
      let fs = inner * (t.length > 2 ? 0.5 : t.length > 1 ? 0.62 : 0.8);
      x.font = `700 ${fs}px system-ui, "Segoe UI Emoji", "Apple Color Emoji", sans-serif`;
      const m = x.measureText(t).width; if (m > inner) { fs *= inner / m; x.font = `700 ${fs}px system-ui, "Segoe UI Emoji", sans-serif`; }
      x.fillText(t, size / 2, size / 2 + fs * 0.05);
    }
    x.restore();
    return c;
  }
  function preview() {
    q(".fv-prev").innerHTML = "";
    for (const s of [16, 32, 64, 128]) { const c = render(s); c.style.cssText = `width:${s}px;height:${s}px`; c.title = `${s}×${s}`; q(".fv-prev").append(c); }
  }
  const png = (c) => new Promise((r) => c.toBlob(async (b) => r(new Uint8Array(await b.arrayBuffer())), "image/png"));

  q(".fv-src").addEventListener("click", (e) => {
    const b = e.target.closest("button"); if (!b) return;
    src = b.dataset.v; q(".fv-src").querySelectorAll("button").forEach((x) => x.classList.toggle("active", x === b));
    q(".fv-file").hidden = src !== "img"; q(".fv-textrow").hidden = src !== "text"; preview();
  });
  q(".fv-file").addEventListener("change", async () => {
    const f = q(".fv-file").files[0]; if (!f) return;
    try { img?.close?.(); img = await createImageBitmap(f); K.say(q(".fv-err"), ""); } catch { img = null; K.say(q(".fv-err"), "That image couldn't be opened. For SVG, convert it to PNG first."); }
    preview();
  });
  host.addEventListener("input", (e) => { if (e.target.id?.startsWith("fv-")) preview(); });
  q(".fv-copy").addEventListener("click", (e) => K.copyText(e.target, html));
  q(".fv-dl").addEventListener("click", async () => {
    if (src === "img" && !img) return K.say(q(".fv-err"), "Choose an image first.");
    const files = [];
    const ico = [];
    for (const s of [16, 32, 48]) ico.push({ size: s, data: await png(render(s)) });
    files.push({ name: "favicon.ico", data: new Uint8Array(await makeIco(ico).arrayBuffer()) });
    for (const [name, s] of PNGS) files.push({ name, data: await png(render(s)) });
    const manifest = { name: "", short_name: "", icons: [{ src: "/android-chrome-192x192.png", sizes: "192x192", type: "image/png" }, { src: "/android-chrome-512x512.png", sizes: "512x512", type: "image/png" }], theme_color: q("#fv-bg").value, background_color: "#ffffff", display: "standalone" };
    files.push({ name: "site.webmanifest", data: new TextEncoder().encode(JSON.stringify(manifest, null, 2)) });
    K.download(K.makeZip(files), "favicon.zip");
  });
  q(".fv-file").hidden = true; q(".fv-textrow").hidden = false;
  q(".fv-src").querySelectorAll("button").forEach((x) => x.classList.toggle("active", x.dataset.v === "text"));
  preview();
  return { setFiles() {}, destroy() { img?.close?.(); } };
}
