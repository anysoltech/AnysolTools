// Visual page organizer: thumbnails for every page of one or more PDFs.
// Reorder by dragging, rotate, delete, add blank pages; the server rebuilds the PDF
// from a small JSON list ({f: file index, p: page index or -1 for blank, r: rotation}).
import { openPdf, renderPage, closePdf } from "./pdf.mjs";

const FILE_COLORS = ["#3b6fd8", "#e0782f", "#12a37f", "#8a55d6", "#c24b5a", "#0b8fb3"];
const THUMB = 150;

export async function mount(ctx) {
  const host = ctx.host;
  host.innerHTML = `
    <div class="editor-bar">
      <div class="bar-group">
        <button type="button" class="tbtn add-pdf">＋ Add PDF</button>
        <button type="button" class="tbtn add-blank">＋ Blank page</button>
        <button type="button" class="tbtn reverse">⇅ Reverse</button>
        <button type="button" class="tbtn reset">Reset</button>
      </div>
      <div class="bar-group">
        <span class="muted page-count"></span>
        <button type="button" class="btn primary save">${ctx.tool.cta}</button>
      </div>
    </div>
    <p class="muted hint">Drag pages to reorder. Hover a page to rotate or delete it.</p>
    <div class="legend"></div>
    <div class="thumbs" aria-live="polite"></div>`;
  const grid = host.querySelector(".thumbs");
  const docs = []; // {file, pdf}
  let items = [];   // {f, p, r, key}
  let keySeq = 0;

  async function loadNew() {
    for (let i = docs.length; i < ctx.files.length; i++) {
      const pdf = await openPdf(ctx.files[i]);
      docs.push({ file: ctx.files[i], pdf });
      for (let p = 0; p < pdf.numPages; p++) items.push({ f: i, p, r: 0, key: keySeq++ });
    }
    draw();
  }

  function legend() {
    host.querySelector(".legend").innerHTML = docs.length > 1
      ? docs.map((d, i) => `<span><i style="background:${FILE_COLORS[i % FILE_COLORS.length]}"></i>${escapeHtml(d.file.name)}</span>`).join("")
      : "";
    host.querySelector(".page-count").textContent = `${items.length} page${items.length === 1 ? "" : "s"}`;
  }

  const canvases = new Map(); // key -> canvas (reuse renders)
  let dragKey = null;

  function draw() {
    legend();
    grid.innerHTML = "";
    items.forEach((it, idx) => {
      const card = document.createElement("div");
      card.className = "thumb";
      card.draggable = true;
      card.dataset.key = it.key;
      card.innerHTML = `
        <div class="thumb-page" style="--fc:${it.p === -1 ? "#bbb" : FILE_COLORS[it.f % FILE_COLORS.length]}"></div>
        <div class="thumb-tools">
          <button type="button" title="Rotate left" data-a="l">↺</button>
          <button type="button" title="Rotate right" data-a="r">↻</button>
          <button type="button" title="Delete page" data-a="d">✕</button>
        </div>
        <div class="thumb-label">${idx + 1}</div>`;
      const pageEl = card.querySelector(".thumb-page");
      if (it.p === -1) {
        pageEl.innerHTML = '<div class="blank-page">Blank</div>';
      } else {
        let cv = canvases.get(it.key);
        if (!cv) {
          cv = document.createElement("canvas");
          canvases.set(it.key, cv);
          docs[it.f].pdf.getPage(it.p + 1).then((pg) => renderPage(pg, cv, THUMB)).catch(() => {});
        }
        cv.style.transform = `rotate(${it.r}deg)`;
        pageEl.appendChild(cv);
      }
      card.querySelector(".thumb-tools").addEventListener("click", (e) => {
        const a = e.target.dataset.a;
        if (!a) return;
        if (a === "d") items.splice(items.indexOf(it), 1);
        else it.r = (it.r + (a === "r" ? 90 : 270)) % 360;
        draw();
      });
      card.addEventListener("dragstart", (e) => { dragKey = it.key; card.classList.add("dragging"); e.dataTransfer.effectAllowed = "move"; e.dataTransfer.setData("text/plain", "page"); });
      card.addEventListener("dragend", () => { dragKey = null; card.classList.remove("dragging"); });
      card.addEventListener("dragover", (e) => {
        if (dragKey === null) return;
        e.preventDefault();
        const r = card.getBoundingClientRect();
        card.classList.toggle("drop-before", e.clientX < r.left + r.width / 2);
        card.classList.toggle("drop-after", e.clientX >= r.left + r.width / 2);
      });
      card.addEventListener("dragleave", () => card.classList.remove("drop-before", "drop-after"));
      card.addEventListener("drop", (e) => {
        if (dragKey === null) return;
        e.preventDefault();
        const after = card.classList.contains("drop-after");
        const from = items.findIndex((x) => x.key === dragKey);
        const moving = items.splice(from, 1)[0];
        let to = items.indexOf(it) + (after ? 1 : 0);
        items.splice(to, 0, moving);
        draw();
      });
      grid.appendChild(card);
    });
  }

  host.querySelector(".add-pdf").onclick = () => ctx.pickMore();
  host.querySelector(".add-blank").onclick = () => { items.push({ f: 0, p: -1, r: 0, key: keySeq++ }); draw(); };
  host.querySelector(".reverse").onclick = () => { items.reverse(); draw(); };
  host.querySelector(".reset").onclick = () => {
    items = [];
    docs.forEach((d, f) => { for (let p = 0; p < d.pdf.numPages; p++) items.push({ f, p, r: 0, key: keySeq++ }); });
    draw();
  };
  host.querySelector(".save").onclick = () => {
    if (!items.length) return ctx.error("There are no pages left. Add a PDF or press Reset.");
    ctx.submit({ spec: JSON.stringify(items.map(({ f, p, r }) => ({ f, p, r }))) });
  };

  await loadNew();
  return {
    setFiles: () => loadNew().catch(() => ctx.error("That PDF couldn't be opened.")),
    destroy: () => docs.forEach((d) => closePdf(d.pdf)),
  };
}

function escapeHtml(s) {
  return String(s).replace(/[&<>"']/g, (c) => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" }[c]));
}
