// Crop, rotate, flip and resize an image in the browser, then save as PNG, JPG or WebP.
export function mount({ host }) {
  host.innerHTML = `
    <div class="app">
      <label class="drop ci-drop"><input type="file" accept="image/*" hidden><span class="drop-title">Choose an image</span><span class="drop-sub">or drop it here · stays on your device</span></label>
      <div class="ci-work" hidden>
        <div class="cmp-bar">
          <div class="seg ci-aspect" role="group">${[["free", "Free"], ["1", "1:1"], ["1.3333", "4:3"], ["1.7778", "16:9"], ["0.75", "3:4"], ["0.7778", "Passport 35×45"]].map(([v, l], i) => `<button type="button" data-a="${v}" class="${i ? "" : "active"}">${l}</button>`).join("")}</div>
          <button type="button" class="btn small" data-act="rl" title="Rotate left">⟲</button>
          <button type="button" class="btn small" data-act="rr" title="Rotate right">⟳</button>
          <button type="button" class="btn small" data-act="fh" title="Flip horizontally">⇋</button>
          <button type="button" class="btn small" data-act="fv" title="Flip vertically">⇵</button>
          <button type="button" class="btn small" data-act="reset">Reset</button>
          <button type="button" class="btn small" data-act="new">New image</button>
        </div>
        <div class="ci-stage"><canvas class="ci-canvas"></canvas><div class="ci-box"><i data-h="nw"></i><i data-h="ne"></i><i data-h="sw"></i><i data-h="se"></i></div></div>
        <div class="app-row ci-out">
          <div class="field"><label for="ci-w">Width (px)</label><input id="ci-w" type="number" min="1" max="12000"></div>
          <div class="field"><label for="ci-h">Height (px)</label><input id="ci-h" type="number" disabled></div>
          <div class="field"><label for="ci-f">Format</label><select id="ci-f"><option value="image/png">PNG</option><option value="image/jpeg" selected>JPG</option><option value="image/webp">WebP</option></select></div>
          <div class="field"><label for="ci-q">Quality <span class="ci-qv">90</span></label><input id="ci-q" type="range" min="40" max="100" value="90"></div>
          <button type="button" class="btn primary ci-save">Download</button>
        </div>
        <p class="muted ci-meta"></p>
      </div>
    </div>`;
  const q = (s) => host.querySelector(s);
  let src = null, name = "image", aspect = null; // src: canvas holding the rotated/flipped image
  let box = { x: 0.1, y: 0.1, w: 0.8, h: 0.8 }; // fractions of the displayed canvas
  const canvas = q(".ci-canvas"), boxEl = q(".ci-box");

  async function open(file) {
    const img = await new Promise((res, rej) => { const i = new Image(); i.onload = () => res(i); i.onerror = rej; i.src = URL.createObjectURL(file); }).catch(() => null);
    if (!img) { q(".ci-meta").textContent = "This image couldn't be opened."; return; }
    name = file.name.replace(/\.[^.]+$/, "");
    src = document.createElement("canvas");
    src.width = img.naturalWidth; src.height = img.naturalHeight;
    src.getContext("2d").drawImage(img, 0, 0);
    URL.revokeObjectURL(img.src);
    q(".ci-drop").hidden = true; q(".ci-work").hidden = false;
    box = { x: 0.05, y: 0.05, w: 0.9, h: 0.9 };
    draw(); fitAspect();
  }
  function draw() {
    const maxW = Math.min(900, host.clientWidth - 4), maxH = 560;
    const s = Math.min(1, maxW / src.width, maxH / src.height);
    canvas.width = Math.round(src.width * s); canvas.height = Math.round(src.height * s);
    canvas.getContext("2d").drawImage(src, 0, 0, canvas.width, canvas.height);
    place();
  }
  function place() {
    Object.assign(boxEl.style, { left: `${box.x * 100}%`, top: `${box.y * 100}%`, width: `${box.w * 100}%`, height: `${box.h * 100}%` });
    const pw = Math.round(box.w * src.width), ph = Math.round(box.h * src.height);
    if (document.activeElement !== q("#ci-w")) q("#ci-w").value = pw;
    q("#ci-h").value = Math.round((+q("#ci-w").value || pw) * ph / pw);
    q(".ci-meta").textContent = `Crop: ${pw} × ${ph} px from ${src.width} × ${src.height} px`;
  }
  function fitAspect() {
    if (!aspect) return place();
    const r = canvas.width / canvas.height; // fraction-space ratio factor
    let w = box.w, h = (w * r) / aspect;
    if (h > 1) { h = 1; w = (h * aspect) / r; }
    box = { x: Math.min(box.x, 1 - w), y: Math.min(box.y, 1 - h), w, h };
    place();
  }
  function transform(act) {
    const c = document.createElement("canvas"), g = c.getContext("2d");
    const rot = act === "rl" || act === "rr";
    c.width = rot ? src.height : src.width; c.height = rot ? src.width : src.height;
    g.translate(c.width / 2, c.height / 2);
    if (act === "rr") g.rotate(Math.PI / 2);
    if (act === "rl") g.rotate(-Math.PI / 2);
    if (act === "fh") g.scale(-1, 1);
    if (act === "fv") g.scale(1, -1);
    g.drawImage(src, -src.width / 2, -src.height / 2);
    src = c;
    box = { x: 0.05, y: 0.05, w: 0.9, h: 0.9 };
    draw(); fitAspect();
  }
  // dragging the box or its corners
  boxEl.addEventListener("pointerdown", (e) => {
    e.preventDefault();
    const r = canvas.getBoundingClientRect(), h = e.target.dataset.h, start = { ...box }, sx = e.clientX, sy = e.clientY;
    const move = (ev) => {
      const dx = (ev.clientX - sx) / r.width, dy = (ev.clientY - sy) / r.height;
      let { x, y, w, h: hh } = start;
      if (!h) { x = Math.min(1 - w, Math.max(0, x + dx)); y = Math.min(1 - hh, Math.max(0, y + dy)); }
      else {
        if (h.includes("e")) w = Math.max(0.02, Math.min(1 - x, w + dx));
        if (h.includes("s")) hh = Math.max(0.02, Math.min(1 - y, hh + dy));
        if (h.includes("w")) { const nx = Math.max(0, Math.min(x + w - 0.02, x + dx)); w += x - nx; x = nx; }
        if (h.includes("n")) { const ny = Math.max(0, Math.min(y + hh - 0.02, y + dy)); hh += y - ny; y = ny; }
        if (aspect) { const ratio = canvas.width / canvas.height; hh = (w * ratio) / aspect; if (y + hh > 1) { hh = 1 - y; w = (hh * aspect) / ratio; } }
      }
      box = { x, y, w, h: hh };
      place();
    };
    const up = () => { window.removeEventListener("pointermove", move); window.removeEventListener("pointerup", up); };
    window.addEventListener("pointermove", move); window.addEventListener("pointerup", up);
  });
  q(".ci-drop input").addEventListener("change", (e) => e.target.files[0] && open(e.target.files[0]));
  q(".ci-drop").addEventListener("dragover", (e) => e.preventDefault());
  q(".ci-drop").addEventListener("drop", (e) => { e.preventDefault(); e.dataTransfer.files[0] && open(e.dataTransfer.files[0]); });
  q(".ci-aspect").addEventListener("click", (e) => {
    const b = e.target.closest("button[data-a]"); if (!b) return;
    aspect = b.dataset.a === "free" ? null : Number(b.dataset.a);
    host.querySelectorAll(".ci-aspect button").forEach((x) => x.classList.toggle("active", x === b));
    fitAspect();
  });
  host.querySelector(".ci-work .cmp-bar").addEventListener("click", (e) => {
    const a = e.target.closest("[data-act]")?.dataset.act; if (!a) return;
    if (a === "new") { q(".ci-work").hidden = true; q(".ci-drop").hidden = false; return; }
    if (a === "reset") { box = { x: 0, y: 0, w: 1, h: 1 }; place(); return; }
    transform(a);
  });
  q("#ci-w").addEventListener("input", place);
  q("#ci-q").addEventListener("input", () => (q(".ci-qv").textContent = q("#ci-q").value));
  q(".ci-save").onclick = () => {
    const sx = Math.round(box.x * src.width), sy = Math.round(box.y * src.height), sw = Math.max(1, Math.round(box.w * src.width)), sh = Math.max(1, Math.round(box.h * src.height));
    const ow = Math.max(1, Math.min(12000, Math.round(+q("#ci-w").value || sw))), oh = Math.max(1, Math.round((ow * sh) / sw));
    const out = document.createElement("canvas"); out.width = ow; out.height = oh;
    const g = out.getContext("2d"); const fmt = q("#ci-f").value;
    if (fmt === "image/jpeg") { g.fillStyle = "#fff"; g.fillRect(0, 0, ow, oh); }
    g.imageSmoothingQuality = "high";
    g.drawImage(src, sx, sy, sw, sh, 0, 0, ow, oh);
    out.toBlob((blob) => {
      if (!blob) return;
      const a = document.createElement("a");
      a.href = URL.createObjectURL(blob);
      a.download = `${name}_edited.${fmt.split("/")[1].replace("jpeg", "jpg")}`;
      a.click();
      q(".ci-meta").textContent = `Saved ${ow} × ${oh} px · ${(blob.size / 1024).toFixed(1)} KB`;
      setTimeout(() => URL.revokeObjectURL(a.href), 2000);
    }, fmt, Number(q("#ci-q").value) / 100);
  };
  return { setFiles() {}, destroy() {} };
}
