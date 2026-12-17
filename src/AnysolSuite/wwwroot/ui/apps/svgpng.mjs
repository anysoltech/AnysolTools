// SVG to PNG / JPG / WebP at any size, drawn by the browser. The SVG is shown as an image, never as
// part of the page, so scripts inside it can't run.
const V = new URL(import.meta.url).searchParams.get("v") || "";
const K = await import(`/ui/kit.mjs?v=${V}`);

export function mount({ host }) {
  host.innerHTML = `
    <div class="app">
      <div class="app-row"><input type="file" class="sv-file" accept=".svg,image/svg+xml" aria-label="SVG file"><span class="muted">or paste SVG code below</span></div>
      <div class="field"><label for="sv-code">SVG code</label><textarea id="sv-code" rows="6" class="mono" placeholder="&lt;svg xmlns=&quot;http://www.w3.org/2000/svg&quot; …"></textarea></div>
      <div class="app-row">
        <div class="field"><label for="sv-w">Width (px)</label><input id="sv-w" type="number" min="1" max="8000" value="1024"></div>
        <div class="field"><label for="sv-h">Height (px)</label><input id="sv-h" type="number" disabled></div>
        <div class="field"><label for="sv-f">Format</label><select id="sv-f"><option value="image/png">PNG</option><option value="image/jpeg">JPG</option><option value="image/webp">WebP</option></select></div>
        <div class="field"><label for="sv-bg">Background</label><select id="sv-bg"><option value="">Transparent</option><option value="#ffffff">White</option><option value="#000000">Black</option></select></div>
      </div>
      <p class="error sv-err" hidden></p>
      <div class="sv-prev ib-prev" hidden><canvas></canvas></div>
      <button type="button" class="btn primary sv-go" style="width:auto" disabled>Download</button>
    </div>`;
  const q = (s) => host.querySelector(s);
  let img = null, ratio = 1, name = "image";
  async function load(text) {
    img = null; q(".sv-go").disabled = true; q(".sv-prev").hidden = true;
    if (!text.trim()) return K.say(q(".sv-err"), "");
    if (!/<svg[\s>]/i.test(text)) return K.say(q(".sv-err"), "This isn't SVG code.");
    let svg = text;
    if (!/xmlns=/.test(svg)) svg = svg.replace(/<svg/i, '<svg xmlns="http://www.w3.org/2000/svg"');
    const url = URL.createObjectURL(new Blob([svg], { type: "image/svg+xml" }));
    const im = new Image();
    try { im.src = url; await im.decode(); } catch { URL.revokeObjectURL(url); return K.say(q(".sv-err"), "This SVG couldn't be drawn. Check that it is complete."); }
    URL.revokeObjectURL(url);
    let w = im.naturalWidth, h = im.naturalHeight;
    const vb = /viewBox\s*=\s*["']\s*[-\d.]+[\s,]+[-\d.]+[\s,]+([\d.]+)[\s,]+([\d.]+)/i.exec(svg);
    if ((!w || !h) && vb) { w = +vb[1]; h = +vb[2]; }
    if (!w || !h) { w = 300; h = 150; }
    ratio = h / w; img = im; K.say(q(".sv-err"), "");
    if (!q("#sv-w").dataset.touched) q("#sv-w").value = String(Math.min(8000, Math.max(w, 1024)));
    draw();
  }
  function draw() {
    if (!img) return;
    const w = Math.max(1, Math.min(8000, Number(q("#sv-w").value) || 1024)), h = Math.max(1, Math.min(8000, Math.round(w * ratio)));
    q("#sv-h").value = String(h);
    const c = q(".sv-prev canvas");
    c.width = w; c.height = h;
    const g = c.getContext("2d");
    const bg = q("#sv-bg").value || (q("#sv-f").value === "image/jpeg" ? "#ffffff" : "");
    if (bg) { g.fillStyle = bg; g.fillRect(0, 0, w, h); }
    g.drawImage(img, 0, 0, w, h);
    q(".sv-prev").hidden = false; q(".sv-go").disabled = false;
  }
  q(".sv-file").addEventListener("change", async () => {
    const f = q(".sv-file").files[0]; if (!f) return;
    if (f.size > 5 * 1048576) return K.say(q(".sv-err"), "Choose an SVG under 5 MB.");
    name = f.name.replace(/\.svg$/i, "");
    q("#sv-code").value = await f.text();
    load(q("#sv-code").value);
  });
  q("#sv-code").addEventListener("input", () => load(q("#sv-code").value));
  q("#sv-w").addEventListener("input", () => { q("#sv-w").dataset.touched = "1"; draw(); });
  q("#sv-f").addEventListener("change", draw);
  q("#sv-bg").addEventListener("change", draw);
  q(".sv-go").addEventListener("click", () => {
    const type = q("#sv-f").value;
    q(".sv-prev canvas").toBlob((b) => b && K.download(b, `${name}.${type === "image/png" ? "png" : type === "image/jpeg" ? "jpg" : "webp"}`), type, 0.92);
  });
  return { setFiles() {}, destroy() { img = null; } };
}
