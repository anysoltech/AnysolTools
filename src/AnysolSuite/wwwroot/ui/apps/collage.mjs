// Photo collage: lay 2–9 photos out in a grid on a canvas and save it as one image.
const V = new URL(import.meta.url).searchParams.get("v") || "";
const K = await import(`/ui/kit.mjs?v=${V}`);
// Each layout is a list of [x, y, w, h] cells on a 0–1 square, per photo count.
const LAYOUTS = {
  grid: (n) => { const c = Math.ceil(Math.sqrt(n)), r = Math.ceil(n / c); return Array.from({ length: n }, (_, i) => [(i % c) / c, Math.floor(i / c) / r, 1 / c, 1 / r]); },
  row: (n) => Array.from({ length: n }, (_, i) => [i / n, 0, 1 / n, 1]),
  column: (n) => Array.from({ length: n }, (_, i) => [0, i / n, 1, 1 / n]),
  feature: (n) => n < 2 ? [[0, 0, 1, 1]] : [[0, 0, 1, 0.62], ...Array.from({ length: n - 1 }, (_, i) => [i / (n - 1), 0.62, 1 / (n - 1), 0.38])],
};
const RATIOS = { "1:1": 1, "4:5": 0.8, "16:9": 16 / 9, "9:16": 9 / 16, "3:2": 1.5 };

export function mount({ host }) {
  host.innerHTML = `
    <div class="app">
      <input type="file" class="cl-file" accept="image/*" multiple aria-label="Photos">
      <div class="app-row">
        <div class="field"><label for="cl-lay">Layout</label><select id="cl-lay"><option value="grid">Grid</option><option value="feature">One big + row</option><option value="row">Side by side</option><option value="column">Stacked</option></select></div>
        <div class="field"><label for="cl-ratio">Shape</label><select id="cl-ratio">${Object.keys(RATIOS).map((r) => `<option>${r}</option>`).join("")}</select></div>
        <div class="field"><label for="cl-gap">Spacing</label><input id="cl-gap" type="range" min="0" max="60" value="16"></div>
        <div class="field"><label for="cl-rad">Corners</label><input id="cl-rad" type="range" min="0" max="80" value="12"></div>
        <div class="field"><label for="cl-bg">Background</label><input id="cl-bg" type="color" value="#ffffff"></div>
      </div>
      <canvas class="cl-canvas" style="max-width:100%;border:1px solid var(--line);border-radius:10px;background:var(--soft)" hidden></canvas>
      <p class="muted small cl-hint">Choose 2 to 9 photos. Each is cropped to fill its cell.</p>
      <p class="error cl-err" hidden></p>
      <div class="app-row"><div class="field"><label for="cl-fmt">Save as</label><select id="cl-fmt"><option value="image/jpeg">JPG</option><option value="image/png">PNG</option><option value="image/webp">WebP</option></select></div>
      <button type="button" class="btn primary cl-dl" disabled style="width:auto">Download collage</button></div>
    </div>`;
  const q = (s) => host.querySelector(s);
  const cv = q(".cl-canvas"), ctx = cv.getContext("2d");
  let imgs = [];

  function draw() {
    if (!imgs.length) return;
    const ratio = RATIOS[q("#cl-ratio").value], W = 2000, H = Math.round(W / ratio);
    cv.width = W; cv.height = H;
    const gap = +q("#cl-gap").value * 2, rad = +q("#cl-rad").value * 2;
    ctx.fillStyle = q("#cl-bg").value; ctx.fillRect(0, 0, W, H);
    LAYOUTS[q("#cl-lay").value](imgs.length).forEach(([x, y, w, h], i) => {
      const cx = x * (W - gap) + gap, cy = y * (H - gap) + gap, cw = w * (W - gap) - gap, ch = h * (H - gap) - gap;
      if (cw <= 0 || ch <= 0) return;
      const im = imgs[i], s = Math.max(cw / im.width, ch / im.height), sw = cw / s, sh = ch / s;
      ctx.save(); ctx.beginPath(); ctx.roundRect(cx, cy, cw, ch, Math.min(rad, cw / 2, ch / 2)); ctx.clip();
      ctx.drawImage(im, (im.width - sw) / 2, (im.height - sh) / 2, sw, sh, cx, cy, cw, ch);
      ctx.restore();
    });
    cv.hidden = false; q(".cl-dl").disabled = false;
  }

  q(".cl-file").addEventListener("change", async () => {
    const files = [...q(".cl-file").files].slice(0, 9);
    K.say(q(".cl-err"), files.length > 0 && files.length < 2 ? "Add at least 2 photos for a collage." : "");
    imgs.forEach((b) => b.close?.());
    imgs = [];
    for (const f of files) { try { imgs.push(await createImageBitmap(f)); } catch { K.say(q(".cl-err"), `Couldn't open ${f.name}.`); } }
    draw();
  });
  host.addEventListener("input", (e) => { if (e.target.id?.startsWith("cl-")) draw(); });
  q(".cl-dl").addEventListener("click", () => {
    const type = q("#cl-fmt").value;
    cv.toBlob((b) => b && K.download(b, `collage.${type.split("/")[1].replace("jpeg", "jpg")}`), type, 0.92);
  });
  return { setFiles() {}, destroy() { imgs.forEach((b) => b.close?.()); } };
}
