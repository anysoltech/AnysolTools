// Blur, pixelate or black out parts of an image (faces, number plates, account numbers). All in the browser.
const V = new URL(import.meta.url).searchParams.get("v") || "";
const K = await import(`/ui/kit.mjs?v=${V}`);

export function mount({ host }) {
  host.innerHTML = `
    <div class="app">
      <input type="file" class="rd-file" accept="image/*" aria-label="Image">
      <div class="app-row">
        <div class="seg rd-mode"><button type="button" data-m="pixel" class="active">Pixelate</button><button type="button" data-m="blur">Blur</button><button type="button" data-m="black">Black box</button></div>
        <div class="field"><label for="rd-s">Strength</label><input id="rd-s" type="range" min="1" max="10" value="6"></div>
        <button type="button" class="btn small rd-undo" style="width:auto" disabled>Undo</button>
        <button type="button" class="btn small rd-clear" style="width:auto" disabled>Clear all</button>
      </div>
      <p class="muted small rd-hint">Choose an image, then drag over each area to hide.</p>
      <div class="rd-wrap" style="position:relative;align-self:flex-start;max-width:100%;touch-action:none" hidden><canvas class="rd-cv" style="max-width:100%;display:block;border-radius:8px;cursor:crosshair"></canvas></div>
      <p class="error rd-err" hidden></p>
      <div class="app-row"><div class="field"><label for="rd-fmt">Save as</label><select id="rd-fmt"><option value="image/png">PNG</option><option value="image/jpeg">JPG</option><option value="image/webp">WebP</option></select></div>
      <button type="button" class="btn primary rd-dl" style="width:auto" disabled>Download image</button></div>
      <p class="muted small">The saved file is a new image with the areas permanently changed, and without the photo's hidden metadata.</p>
    </div>`;
  const q = (s) => host.querySelector(s);
  const cv = q(".rd-cv"), ctx = cv.getContext("2d");
  let img = null, name = "image", boxes = [], drag = null;

  function apply(c, x, b) {
    const s = +q("#rd-s").value;
    const [bx, by, bw, bh] = [Math.round(b.x), Math.round(b.y), Math.round(b.w), Math.round(b.h)];
    if (bw < 2 || bh < 2) return;
    if (b.m === "black") { x.fillStyle = "#000"; x.fillRect(bx, by, bw, bh); return; }
    if (b.m === "pixel") {
      const cell = Math.max(4, Math.round(Math.max(c.width, c.height) / 400 * s * 2.5));
      const tw = Math.max(1, Math.round(bw / cell)), th = Math.max(1, Math.round(bh / cell));
      const t = new OffscreenCanvas(tw, th); t.getContext("2d").drawImage(c, bx, by, bw, bh, 0, 0, tw, th);
      x.imageSmoothingEnabled = false; x.drawImage(t, 0, 0, tw, th, bx, by, bw, bh); x.imageSmoothingEnabled = true;
      return;
    }
    // blur: shrink a lot and enlarge with smoothing. Unlike ctx.filter this works in every browser,
    // so a browser without filter support never saves an unblurred area.
    const f = Math.max(6, Math.round(Math.max(c.width, c.height) / 400 * s * 3));
    const tw = Math.max(1, Math.round(bw / f)), th = Math.max(1, Math.round(bh / f));
    const t = new OffscreenCanvas(tw, th), tx = t.getContext("2d");
    tx.imageSmoothingQuality = "high"; tx.drawImage(c, bx, by, bw, bh, 0, 0, tw, th);
    x.imageSmoothingEnabled = true; x.imageSmoothingQuality = "high"; x.drawImage(t, 0, 0, tw, th, bx, by, bw, bh);
  }
  function render(target = cv) {
    if (!img) return;
    target.width = img.width; target.height = img.height;
    const x = target.getContext("2d");
    x.drawImage(img, 0, 0);
    for (const b of boxes) apply(target, x, b);
    if (target === cv && drag) { x.strokeStyle = "#e5322d"; x.lineWidth = Math.max(2, img.width / 400); x.setLineDash([8, 6]); x.strokeRect(drag.x, drag.y, drag.w, drag.h); }
    q(".rd-undo").disabled = q(".rd-clear").disabled = !boxes.length;
  }
  const pt = (e) => { const r = cv.getBoundingClientRect(); return [(e.clientX - r.left) * (cv.width / r.width), (e.clientY - r.top) * (cv.height / r.height)]; };
  cv.addEventListener("pointerdown", (e) => { if (!img) return; cv.setPointerCapture(e.pointerId); const [x, y] = pt(e); drag = { x0: x, y0: y, x, y, w: 0, h: 0 }; });
  cv.addEventListener("pointermove", (e) => {
    if (!drag) return; const [x, y] = pt(e);
    Object.assign(drag, { x: Math.min(x, drag.x0), y: Math.min(y, drag.y0), w: Math.abs(x - drag.x0), h: Math.abs(y - drag.y0) });
    render();
  });
  cv.addEventListener("pointerup", () => {
    if (!drag) return;
    const m = q(".rd-mode .active").dataset.m;
    if (drag.w > 3 && drag.h > 3) boxes.push({ x: Math.max(0, drag.x), y: Math.max(0, drag.y), w: Math.min(drag.w, img.width - drag.x), h: Math.min(drag.h, img.height - drag.y), m });
    drag = null; render(); q(".rd-dl").disabled = false;
  });
  q(".rd-mode").addEventListener("click", (e) => { const b = e.target.closest("button"); if (b) q(".rd-mode").querySelectorAll("button").forEach((x) => x.classList.toggle("active", x === b)); });
  q("#rd-s").addEventListener("input", () => render());
  q(".rd-undo").addEventListener("click", () => { boxes.pop(); render(); });
  q(".rd-clear").addEventListener("click", () => { boxes = []; render(); });
  q(".rd-file").addEventListener("change", async () => {
    const f = q(".rd-file").files[0]; if (!f) return;
    try { img?.close?.(); img = await createImageBitmap(f, { imageOrientation: "from-image" }); } catch { img = null; return K.say(q(".rd-err"), "That image couldn't be opened."); }
    if (img.width * img.height > 60e6) { img.close(); img = null; return K.say(q(".rd-err"), "That image is too large (over 60 megapixels)."); }
    K.say(q(".rd-err"), "");
    name = f.name.replace(/\.[^.]+$/, "") || "image"; boxes = [];
    q(".rd-wrap").hidden = false; q(".rd-hint").textContent = "Drag over each area to hide. Change the style before dragging."; q(".rd-dl").disabled = false;
    render();
  });
  q(".rd-dl").addEventListener("click", () => {
    const out = document.createElement("canvas"); drag = null; render(out);
    const type = q("#rd-fmt").value;
    out.toBlob((b) => b && K.download(b, `${name}-redacted.${type.split("/")[1].replace("jpeg", "jpg")}`), type, 0.92);
  });
  return { setFiles() {}, destroy() { img?.close?.(); } };
}
