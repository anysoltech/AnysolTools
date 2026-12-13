// PDF previews: small first-page thumbnails, a lazily rendered page strip and a
// zoom view. Pages render only when they scroll into view, at low resolution, and
// one document at a time, so big files stay light on memory and CPU.
import { openPdf, renderPage, closePdf } from "./pdf.mjs";

const thumbs = new WeakMap(); // File -> Promise<{url, pages}>
let queue = Promise.resolve();
const serial = (fn) => (queue = queue.then(fn, fn));

/** First-page thumbnail as an image URL, plus the page count. Cached per file. */
export function thumbnail(file) {
  if (!thumbs.has(file)) {
    thumbs.set(file, serial(async () => {
      const pdf = await openPdf(file);
      try {
        const page = await pdf.getPage(1);
        const canvas = document.createElement("canvas");
        await renderPage(page, canvas, 84);
        const blob = await new Promise((r) => canvas.toBlob(r, "image/jpeg", 0.8));
        canvas.width = canvas.height = 0;
        return { url: blob ? URL.createObjectURL(blob) : "", pages: pdf.numPages };
      } finally {
        closePdf(pdf);
      }
    }).catch(() => ({ url: "", pages: 0 })));
  }
  return thumbs.get(file);
}

/** Page strip for a PDF (File or Blob). Returns a destroy function. */
export async function pageStrip(file, host, { max = 300, width = 132 } = {}) {
  host.innerHTML = '<p class="muted strip-msg">Loading preview…</p>';
  let pdf;
  try {
    pdf = await openPdf(file);
  } catch {
    host.innerHTML = '<p class="muted strip-msg">Preview isn\'t available for this file (it may be password protected).</p>';
    return () => {};
  }
  host.innerHTML = "";
  const n = Math.min(pdf.numPages, max);
  const strip = document.createElement("div");
  strip.className = "page-strip";
  host.appendChild(strip);
  const first = await pdf.getPage(1);
  const vp1 = first.getViewport({ scale: 1, rotation: first.rotate });
  const ratio = vp1.height / vp1.width;
  let alive = true;
  const io = new IntersectionObserver((entries) => {
    entries.forEach((e) => {
      if (!e.isIntersecting) return;
      io.unobserve(e.target);
      const i = Number(e.target.dataset.page);
      serial(async () => {
        if (!alive) return;
        const page = await pdf.getPage(i);
        const canvas = e.target.querySelector("canvas");
        await renderPage(page, canvas, width);
        e.target.classList.add("ready");
      }).catch(() => {});
    });
  }, { root: null, rootMargin: "300px" });
  for (let i = 1; i <= n; i++) {
    const b = document.createElement("button");
    b.type = "button";
    b.className = "strip-page";
    b.dataset.page = String(i);
    b.title = `Page ${i}: click to enlarge`;
    b.innerHTML = `<canvas style="width:${width}px;height:${Math.round(width * ratio)}px"></canvas><span>${i}</span>`;
    b.onclick = () => zoom(pdf, i, n);
    strip.appendChild(b);
    io.observe(b);
  }
  if (pdf.numPages > n) {
    const more = document.createElement("p");
    more.className = "muted strip-msg";
    more.textContent = `Showing the first ${n} of ${pdf.numPages} pages.`;
    host.appendChild(more);
  }
  return () => { alive = false; io.disconnect(); closePdf(pdf); host.innerHTML = ""; };
}

function zoom(pdf, start, n) {
  const dlg = document.createElement("dialog");
  dlg.className = "zoom-dialog";
  dlg.innerHTML = `
    <div class="zoom-bar">
      <button type="button" class="btn small prev" aria-label="Previous page">‹</button>
      <span class="zoom-n"></span>
      <button type="button" class="btn small next" aria-label="Next page">›</button>
      <button type="button" class="btn small close" aria-label="Close">✕</button>
    </div>
    <div class="zoom-body"><canvas></canvas></div>`;
  document.body.appendChild(dlg);
  let i = start;
  const canvas = dlg.querySelector("canvas");
  const draw = async () => {
    dlg.querySelector(".zoom-n").textContent = `Page ${i} of ${n}`;
    dlg.querySelector(".prev").disabled = i <= 1;
    dlg.querySelector(".next").disabled = i >= n;
    const page = await pdf.getPage(i);
    await renderPage(page, canvas, Math.min(860, window.innerWidth - 48));
  };
  const close = () => { canvas.width = canvas.height = 0; dlg.close(); dlg.remove(); document.removeEventListener("keydown", key); };
  const key = (e) => {
    if (e.key === "ArrowLeft" && i > 1) { i--; draw(); }
    if (e.key === "ArrowRight" && i < n) { i++; draw(); }
  };
  dlg.querySelector(".prev").onclick = () => { i--; draw(); };
  dlg.querySelector(".next").onclick = () => { i++; draw(); };
  dlg.querySelector(".close").onclick = close;
  dlg.addEventListener("cancel", close);
  dlg.addEventListener("click", (e) => { if (e.target === dlg) close(); });
  document.addEventListener("keydown", key);
  dlg.showModal();
  draw();
}
