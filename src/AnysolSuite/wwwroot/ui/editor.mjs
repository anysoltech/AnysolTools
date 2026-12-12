// Visual PDF editor and signer. Items are stored in fractions of the displayed
// page (0..1, origin top-left) and drawn onto the real PDF by the server.
import { openPdf, renderPage } from "./pdf.mjs";

const FONTS = {
  helvetica: 'Helvetica, Arial, sans-serif',
  "helvetica-bold": 'Helvetica, Arial, sans-serif',
  times: '"Times New Roman", Times, serif',
  "times-bold": '"Times New Roman", Times, serif',
  courier: '"Courier New", Courier, monospace',
};
const TOOLS = [
  ["select", "Select", '<path d="M5 3l14 8-6 1.5L10 19z"/>'],
  ["text", "Text", '<path d="M5 6V4h14v2M12 4v16M9 20h6"/>'],
  ["sign", "Signature", '<path d="M3 17c3-4 5-9 7-9s-1 9 2 9 3-4 5-4 2 3 4 3M3 21h18"/>'],
  ["image", "Image", '<rect x="3" y="4" width="18" height="16" rx="2"/><circle cx="9" cy="10" r="2"/><path d="m21 16-5-5-9 9"/>'],
  ["rect", "Rectangle", '<rect x="4" y="6" width="16" height="12" rx="1"/>'],
  ["ellipse", "Ellipse", '<ellipse cx="12" cy="12" rx="8" ry="6"/>'],
  ["highlight", "Highlight", '<path d="m9 11-5 5v4h4l5-5M14 6l4 4-6 6-4-4z"/>'],
  ["whiteout", "Whiteout", '<rect x="4" y="6" width="16" height="12" rx="1" fill="#fff"/><path d="M8 10h8M8 14h5"/>'],
  ["ink", "Draw", '<path d="M3 19c4 0 4-6 8-6s3 5 7 5 3-3 3-3"/>'],
];
const svgIcon = (p) => `<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round">${p}</svg>`;

export async function mount(ctx) {
  const host = ctx.host;
  const signMode = ctx.tool.mode === "sign";
  host.innerHTML = `
    <div class="editor-bar sticky">
      <div class="bar-group tools" role="toolbar" aria-label="Editing tools">
        ${TOOLS.map(([id, label, p]) => `<button type="button" class="tbtn tool-btn" data-tool="${id}" title="${label}" aria-label="${label}">${svgIcon(p)}<span>${label}</span></button>`).join("")}
      </div>
      <div class="bar-group props">
        <label class="prop" title="Color"><input type="color" class="p-color" value="#1a1a1a"></label>
        <select class="p-font" title="Font">
          <option value="helvetica">Sans</option><option value="helvetica-bold">Sans bold</option>
          <option value="times">Serif</option><option value="times-bold">Serif bold</option>
          <option value="courier">Mono</option>
        </select>
        <select class="p-size" title="Text size">
          ${[8, 10, 12, 14, 18, 24, 32, 48].map((s) => `<option value="${s}" ${s === 14 ? "selected" : ""}>${s} pt</option>`).join("")}
        </select>
        <button type="button" class="tbtn p-delete" title="Delete selected" disabled>🗑</button>
        <button type="button" class="tbtn p-undo" title="Undo" disabled>↶</button>
      </div>
      <button type="button" class="btn primary save">${ctx.tool.cta}</button>
    </div>
    <p class="muted hint ed-hint"></p>
    <div class="ed-pages"></div>
    <input type="file" class="ed-img-input" accept="image/png,image/jpeg,image/webp" hidden>`;

  const pagesEl = host.querySelector(".ed-pages");
  const hint = host.querySelector(".ed-hint");
  const colorIn = host.querySelector(".p-color");
  const fontIn = host.querySelector(".p-font");
  const sizeIn = host.querySelector(".p-size");
  const delBtn = host.querySelector(".p-delete");
  const undoBtn = host.querySelector(".p-undo");
  const imgInput = host.querySelector(".ed-img-input");

  let tool = "select";
  let items = [];
  let selected = null;
  let seq = 1;
  let pending = null; // {src, ratio} image waiting to be placed
  let signature = null;
  const history = [];
  const pages = []; // {el, layer, svg, wPt, hPt}

  const pdf = await openPdf(ctx.files[0]);
  const width = Math.min(900, Math.max(320, host.clientWidth - 8));
  for (let i = 1; i <= pdf.numPages; i++) {
    const pg = await pdf.getPage(i);
    const wrap = document.createElement("div");
    wrap.className = "ed-page";
    wrap.innerHTML = `<canvas></canvas><svg class="ed-ink" viewBox="0 0 1 1" preserveAspectRatio="none"></svg><div class="ed-layer"></div><span class="ed-num">${i} / ${pdf.numPages}</span>`;
    pagesEl.appendChild(wrap);
    const vp = pg.getViewport({ scale: 1, rotation: pg.rotate });
    const size = await renderPage(pg, wrap.querySelector("canvas"), width);
    wrap.style.width = `${size.width}px`;
    wrap.style.height = `${size.height}px`;
    wrap.style.setProperty("--ph", `${size.height}px`);
    pages.push({ el: wrap, layer: wrap.querySelector(".ed-layer"), svg: wrap.querySelector(".ed-ink"), wPt: vp.width, hPt: vp.height });
  }

  // ---------------------------------------------------------------- toolbar
  function setTool(t) {
    tool = t;
    host.querySelectorAll(".tool-btn").forEach((b) => b.classList.toggle("active", b.dataset.tool === t));
    pagesEl.dataset.tool = t;
    const hints = {
      select: "Click an item to select it, drag to move, use the corner handle to resize. Double-click text to edit it.",
      text: "Click on a page where the text should go, then type.",
      sign: "Click on the page where your signature should go.",
      image: "Click on the page where the image should go.",
      rect: "Drag on a page to draw a rectangle.",
      ellipse: "Drag on a page to draw an ellipse.",
      highlight: "Drag over text to highlight it.",
      whiteout: "Drag over anything you want to cover with white.",
      ink: "Draw freehand on the page.",
    };
    hint.textContent = hints[t] || "";
  }
  host.querySelector(".tools").addEventListener("click", async (e) => {
    const b = e.target.closest(".tool-btn");
    if (!b) return;
    const t = b.dataset.tool;
    if (t === "sign") {
      const s = await signatureDialog(signature);
      if (!s) return;
      signature = s;
      pending = { ...s, kind: "sign" };
    } else if (t === "image") {
      imgInput.click();
      return;
    } else {
      pending = null;
    }
    setTool(t);
  });
  imgInput.addEventListener("change", async () => {
    const f = imgInput.files[0];
    imgInput.value = "";
    if (!f) return;
    pending = { ...(await fileToImage(f)), kind: "image" };
    setTool("image");
  });

  function snapshot() {
    history.push(JSON.stringify(items));
    if (history.length > 50) history.shift();
    undoBtn.disabled = false;
  }
  undoBtn.onclick = () => {
    if (!history.length) return;
    items = JSON.parse(history.pop());
    selected = null;
    undoBtn.disabled = !history.length;
    drawAll();
  };
  delBtn.onclick = () => removeSelected();
  const onKey = (e) => {
    if (!host.isConnected) return document.removeEventListener("keydown", onKey);
    if (e.target.isContentEditable || /INPUT|SELECT|TEXTAREA/.test(e.target.tagName)) return;
    if ((e.key === "Delete" || e.key === "Backspace") && selected) { e.preventDefault(); removeSelected(); }
    if ((e.ctrlKey || e.metaKey) && e.key === "z") { e.preventDefault(); undoBtn.click(); }
  };
  document.addEventListener("keydown", onKey);

  colorIn.addEventListener("input", () => updateSelected((it) => {
    if (it.type === "text") it.color = colorIn.value;
    else if (it.type === "highlight") it.fill = colorIn.value;
    else if (it.type !== "whiteout" && it.type !== "image") it.stroke = colorIn.value;
  }));
  fontIn.addEventListener("change", () => updateSelected((it) => { if (it.type === "text") it.font = fontIn.value; }));
  sizeIn.addEventListener("change", () => updateSelected((it) => {
    if (it.type === "text") it.size = Number(sizeIn.value) / pages[it.page].hPt;
  }));

  function updateSelected(fn) {
    if (!selected) return;
    const it = items.find((x) => x.id === selected);
    if (!it) return;
    snapshot();
    fn(it);
    drawAll();
  }
  function removeSelected() {
    if (!selected) return;
    snapshot();
    items = items.filter((x) => x.id !== selected);
    selected = null;
    drawAll();
  }
  function select(id) {
    selected = id;
    delBtn.disabled = !id;
    const it = items.find((x) => x.id === id);
    if (it) {
      if (it.type === "text") {
        colorIn.value = it.color;
        fontIn.value = it.font;
        sizeIn.value = String(nearest([8, 10, 12, 14, 18, 24, 32, 48], it.size * pages[it.page].hPt));
      } else if (it.stroke) colorIn.value = it.stroke;
    }
    pages.forEach((p) => p.layer.querySelectorAll(".ed-item").forEach((el) => el.classList.toggle("selected", el.dataset.id === String(id))));
    pages.forEach((p) => p.svg.querySelectorAll("polyline").forEach((el) => el.classList.toggle("selected", el.dataset.id === String(id))));
  }

  // ---------------------------------------------------------------- rendering items
  function drawAll() {
    pages.forEach((p) => { p.layer.innerHTML = ""; p.svg.innerHTML = ""; });
    items.forEach(drawItem);
    select(selected);
  }

  function drawItem(it) {
    const p = pages[it.page];
    if (it.type === "ink") {
      const pl = document.createElementNS("http://www.w3.org/2000/svg", "polyline");
      pl.setAttribute("points", it.points.map(([x, y]) => `${x},${y}`).join(" "));
      pl.setAttribute("stroke", it.stroke);
      pl.style.strokeWidth = `${it.lw * p.el.clientWidth}px`;
      pl.dataset.id = it.id;
      p.svg.appendChild(pl);
      pl.addEventListener("pointerdown", (e) => startMove(e, it));
      return;
    }
    const el = document.createElement("div");
    el.className = `ed-item ed-${it.type}`;
    el.dataset.id = it.id;
    el.style.left = `${it.x * 100}%`;
    el.style.top = `${it.y * 100}%`;
    if (it.type === "text") {
      el.textContent = it.text;
      el.style.fontSize = `calc(var(--ph) * ${it.size})`;
      el.style.color = it.color;
      el.style.fontFamily = FONTS[it.font];
      el.style.fontWeight = it.font.endsWith("bold") ? "700" : "400";
      el.addEventListener("dblclick", () => editText(el, it));
    } else {
      el.style.width = `${it.w * 100}%`;
      el.style.height = `${it.h * 100}%`;
      if (it.type === "image") {
        el.innerHTML = `<img alt="" draggable="false" src="${it.src}">`;
      } else if (it.type === "rect" || it.type === "ellipse") {
        el.style.borderColor = it.stroke;
        el.style.borderWidth = `${Math.max(1, it.lw * p.el.clientWidth)}px`;
      } else if (it.type === "highlight") {
        el.style.background = it.fill;
      }
      const handle = document.createElement("span");
      handle.className = "ed-handle";
      handle.addEventListener("pointerdown", (e) => startResize(e, it));
      el.appendChild(handle);
    }
    el.addEventListener("pointerdown", (e) => {
      if (e.target.classList.contains("ed-handle") || el.isContentEditable) return;
      startMove(e, it);
    });
    p.layer.appendChild(el);
    return el;
  }

  function editText(el, it, isNew = false) {
    el.contentEditable = "plaintext-only";
    if (el.contentEditable !== "plaintext-only") el.contentEditable = "true";
    el.classList.add("editing");
    el.focus();
    const range = document.createRange();
    range.selectNodeContents(el);
    if (!isNew) {
      const s = window.getSelection();
      s.removeAllRanges();
      s.addRange(range);
    }
    el.addEventListener("blur", () => {
      el.contentEditable = "false";
      el.classList.remove("editing");
      const text = el.innerText.replace(/\n$/, "");
      if (!text.trim()) {
        items = items.filter((x) => x.id !== it.id);
        if (selected === it.id) selected = null;
      } else if (text !== it.text) {
        if (!isNew) snapshot();
        it.text = text;
      }
      drawAll();
    }, { once: true });
  }

  // ---------------------------------------------------------------- pointer interactions
  const frac = (p, e) => {
    const r = p.el.getBoundingClientRect();
    return [clamp((e.clientX - r.left) / r.width), clamp((e.clientY - r.top) / r.height)];
  };

  function startMove(e, it) {
    if (tool !== "select" && tool !== it.type) setTool("select");
    e.preventDefault();
    e.stopPropagation();
    select(it.id);
    const p = pages[it.page];
    const [sx, sy] = frac(p, e);
    const orig = JSON.parse(JSON.stringify(it));
    let moved = false;
    const move = (ev) => {
      const [x, y] = frac(p, ev);
      const dx = x - sx, dy = y - sy;
      if (!moved && Math.abs(dx) + Math.abs(dy) < 0.002) return;
      if (!moved) { snapshot(); moved = true; }
      if (it.type === "ink") it.points = orig.points.map(([px, py]) => [px + dx, py + dy]);
      else { it.x = orig.x + dx; it.y = orig.y + dy; }
      drawAll();
    };
    const up = () => { window.removeEventListener("pointermove", move); window.removeEventListener("pointerup", up); };
    window.addEventListener("pointermove", move);
    window.addEventListener("pointerup", up);
  }

  function startResize(e, it) {
    e.preventDefault();
    e.stopPropagation();
    select(it.id);
    snapshot();
    const p = pages[it.page];
    const ratio = it.w / it.h;
    const move = (ev) => {
      const [x, y] = frac(p, ev);
      it.w = Math.max(0.01, x - it.x);
      it.h = it.type === "image" ? it.w / ratio * (p.el.clientWidth / p.el.clientHeight) : Math.max(0.005, y - it.y);
      drawAll();
    };
    const up = () => { window.removeEventListener("pointermove", move); window.removeEventListener("pointerup", up); };
    window.addEventListener("pointermove", move);
    window.addEventListener("pointerup", up);
  }

  pages.forEach((p, pageIdx) => {
    p.el.addEventListener("pointerdown", (e) => {
      if (e.target.closest(".ed-item") || e.target.tagName === "polyline") return;
      if (document.activeElement && document.activeElement.isContentEditable) {
        document.activeElement.blur();
        return;
      }
      const [x, y] = frac(p, e);
      const aspect = p.el.clientWidth / p.el.clientHeight;
      if (tool === "select") return select(null);
      e.preventDefault();
      if (tool === "text") {
        snapshot();
        const it = { id: seq++, page: pageIdx, type: "text", x, y: Math.max(0, y - 0.01), text: "", size: Number(sizeIn.value) / p.hPt, color: colorIn.value, font: fontIn.value };
        items.push(it);
        selected = it.id;
        const el = drawItem(it);
        select(it.id);
        setTool("select");
        // Start typing once the press is over, so the release can't steal focus.
        window.addEventListener("pointerup", () => setTimeout(() => editText(el, it, true), 0), { once: true });
        return;
      }
      if ((tool === "image" || tool === "sign") && pending) {
        snapshot();
        const w = tool === "sign" ? 0.28 : 0.4;
        const h = (w / pending.ratio) * aspect;
        const it = { id: seq++, page: pageIdx, type: "image", x: clamp(x - w / 2, 0, 1 - w), y: clamp(y - h / 2, 0, 1 - h), w, h, src: pending.src };
        items.push(it);
        if (tool === "image") pending = null;
        drawAll();
        select(it.id);
        setTool("select");
        return;
      }
      if (tool === "ink") {
        snapshot();
        const it = { id: seq++, page: pageIdx, type: "ink", points: [[x, y]], stroke: colorIn.value, lw: 0.003 };
        items.push(it);
        const move = (ev) => { it.points.push(frac(p, ev)); drawAll(); };
        const up = () => {
          window.removeEventListener("pointermove", move);
          window.removeEventListener("pointerup", up);
          if (it.points.length < 2) it.points.push([x + 0.002, y + 0.002]);
          drawAll();
        };
        window.addEventListener("pointermove", move);
        window.addEventListener("pointerup", up);
        return;
      }
      if (["rect", "ellipse", "highlight", "whiteout"].includes(tool)) {
        snapshot();
        const it = { id: seq++, page: pageIdx, type: tool, x, y, w: 0.001, h: 0.001 };
        if (tool === "rect" || tool === "ellipse") Object.assign(it, { stroke: colorIn.value, lw: 0.002 });
        if (tool === "highlight") it.fill = "#ffeb3b";
        items.push(it);
        const move = (ev) => {
          const [mx, my] = frac(p, ev);
          it.x = Math.min(x, mx); it.y = Math.min(y, my);
          it.w = Math.abs(mx - x); it.h = Math.abs(my - y);
          drawAll();
        };
        const up = () => {
          window.removeEventListener("pointermove", move);
          window.removeEventListener("pointerup", up);
          if (it.w < 0.01 || it.h < 0.005) { it.w = 0.2; it.h = tool === "highlight" ? 0.02 : 0.08; }
          drawAll();
          select(it.id);
        };
        window.addEventListener("pointermove", move);
        window.addEventListener("pointerup", up);
      }
    });
  });

  // ---------------------------------------------------------------- save
  host.querySelector(".save").onclick = () => {
    if (document.activeElement && document.activeElement.isContentEditable) document.activeElement.blur();
    if (!items.length) return ctx.error(signMode ? "Place your signature on the page first." : "Add at least one edit first.");
    const edits = items.map((it) => {
      const out = { ...it };
      delete out.id;
      if (out.type === "text") out.size = it.size; // fraction of page height
      return out;
    });
    ctx.submit({ edits: JSON.stringify(edits) });
  };

  setTool("select");
  if (signMode) {
    host.querySelector('[data-tool="sign"]').click();
  }

  return { setFiles: () => {}, destroy: () => { document.removeEventListener("keydown", onKey); pdf.destroy(); } };
}

// ---------------------------------------------------------------- signature dialog
function signatureDialog(previous) {
  return new Promise((resolve) => {
    const dlg = document.createElement("dialog");
    dlg.className = "sig-dialog";
    dlg.innerHTML = `
      <form method="dialog">
        <h2>Your signature</h2>
        <div class="sig-tabs" role="tablist">
          <button type="button" data-tab="draw" class="active">Draw</button>
          <button type="button" data-tab="type">Type</button>
          <button type="button" data-tab="upload">Upload</button>
        </div>
        <div class="sig-pane" data-pane="draw">
          <canvas class="sig-pad" width="1000" height="320"></canvas>
          <div class="sig-row">
            <label>Ink <input type="color" class="sig-color" value="#1a237e"></label>
            <button type="button" class="link sig-clear">Clear</button>
          </div>
        </div>
        <div class="sig-pane" data-pane="type" hidden>
          <input type="text" class="sig-name" placeholder="Type your name" maxlength="60">
          <div class="sig-styles"></div>
        </div>
        <div class="sig-pane" data-pane="upload" hidden>
          <input type="file" class="sig-file" accept="image/png,image/jpeg,image/webp">
          <label class="sig-row"><input type="checkbox" class="sig-clean" checked> Remove white background</label>
          <img class="sig-preview" alt="" hidden>
        </div>
        <div class="sig-actions">
          ${previous ? '<button type="button" class="link sig-reuse">Use previous signature</button>' : "<span></span>"}
          <div><button type="button" class="btn sig-cancel">Cancel</button>
          <button type="button" class="btn primary sig-ok">Use signature</button></div>
        </div>
      </form>`;
    document.body.appendChild(dlg);
    const q = (s) => dlg.querySelector(s);
    let tab = "draw";
    dlg.querySelectorAll(".sig-tabs button").forEach((b) => b.addEventListener("click", () => {
      tab = b.dataset.tab;
      dlg.querySelectorAll(".sig-tabs button").forEach((x) => x.classList.toggle("active", x === b));
      dlg.querySelectorAll(".sig-pane").forEach((p) => (p.hidden = p.dataset.pane !== tab));
    }));

    // draw
    const pad = q(".sig-pad");
    const pctx = pad.getContext("2d");
    pctx.lineCap = pctx.lineJoin = "round";
    pctx.lineWidth = 6;
    let drawing = false, drawn = false;
    const pos = (e) => { const r = pad.getBoundingClientRect(); return [(e.clientX - r.left) * pad.width / r.width, (e.clientY - r.top) * pad.height / r.height]; };
    pad.addEventListener("pointerdown", (e) => { drawing = true; drawn = true; pad.setPointerCapture(e.pointerId); pctx.strokeStyle = q(".sig-color").value; pctx.beginPath(); pctx.moveTo(...pos(e)); });
    pad.addEventListener("pointermove", (e) => { if (!drawing) return; pctx.lineTo(...pos(e)); pctx.stroke(); });
    pad.addEventListener("pointerup", () => (drawing = false));
    q(".sig-clear").onclick = () => { pctx.clearRect(0, 0, pad.width, pad.height); drawn = false; };

    // type
    const styles = [
      ['"Segoe Script", "Brush Script MT", "Snell Roundhand", cursive', "italic 400"],
      ['"Lucida Handwriting", "Apple Chancery", cursive', "400"],
      ['Georgia, "Times New Roman", serif', "italic 400"],
    ];
    let style = 0;
    const nameIn = q(".sig-name");
    const drawStyles = () => {
      q(".sig-styles").innerHTML = styles.map(([f, w], i) => `<button type="button" class="sig-style ${i === style ? "active" : ""}" data-i="${i}" style="font-family:${f.replace(/"/g, "'")};font-style:${w.includes("italic") ? "italic" : "normal"}">${escapeHtml(nameIn.value || "Your name")}</button>`).join("");
    };
    nameIn.addEventListener("input", drawStyles);
    q(".sig-styles").addEventListener("click", (e) => { const b = e.target.closest(".sig-style"); if (b) { style = Number(b.dataset.i); drawStyles(); } });
    drawStyles();

    // upload
    let uploaded = null;
    q(".sig-file").addEventListener("change", async () => {
      const f = q(".sig-file").files[0];
      if (!f) return;
      uploaded = await fileToImage(f);
      q(".sig-preview").src = uploaded.src;
      q(".sig-preview").hidden = false;
    });

    const finish = (val) => { dlg.close(); dlg.remove(); resolve(val); };
    q(".sig-cancel").onclick = () => finish(null);
    dlg.addEventListener("cancel", () => finish(null));
    if (previous) q(".sig-reuse").onclick = () => finish(previous);
    q(".sig-ok").onclick = async () => {
      let canvas;
      if (tab === "draw") {
        if (!drawn) return;
        canvas = pad;
      } else if (tab === "type") {
        const name = nameIn.value.trim();
        if (!name) return nameIn.focus();
        canvas = document.createElement("canvas");
        canvas.width = 1200; canvas.height = 300;
        const c = canvas.getContext("2d");
        const [f, w] = styles[style];
        c.font = `${w} 150px ${f}`;
        c.fillStyle = "#1a237e";
        c.textBaseline = "middle";
        c.fillText(name, 30, 150, 1140);
      } else {
        if (!uploaded) return;
        canvas = await imageToCanvas(uploaded.src);
        if (q(".sig-clean").checked) removeWhite(canvas);
      }
      const trimmed = trimCanvas(canvas);
      if (!trimmed) return;
      finish({ src: trimmed.toDataURL("image/png"), ratio: trimmed.width / trimmed.height });
    };
    dlg.showModal();
  });
}

// ---------------------------------------------------------------- image helpers
async function fileToImage(file) {
  const url = await new Promise((res, rej) => { const r = new FileReader(); r.onload = () => res(r.result); r.onerror = rej; r.readAsDataURL(file); });
  const canvas = await imageToCanvas(url, 2000);
  const png = file.type === "image/png" || file.type === "image/webp";
  const src = canvas.toDataURL(png ? "image/png" : "image/jpeg", 0.9);
  return { src, ratio: canvas.width / canvas.height };
}

function imageToCanvas(src, max = 2000) {
  return new Promise((resolve, reject) => {
    const img = new Image();
    img.onload = () => {
      const s = Math.min(1, max / Math.max(img.width, img.height));
      const c = document.createElement("canvas");
      c.width = Math.max(1, Math.round(img.width * s));
      c.height = Math.max(1, Math.round(img.height * s));
      c.getContext("2d").drawImage(img, 0, 0, c.width, c.height);
      resolve(c);
    };
    img.onerror = reject;
    img.src = src;
  });
}

function removeWhite(canvas) {
  const c = canvas.getContext("2d");
  const d = c.getImageData(0, 0, canvas.width, canvas.height);
  for (let i = 0; i < d.data.length; i += 4) {
    const v = Math.min(d.data[i], d.data[i + 1], d.data[i + 2]);
    if (v > 225) d.data[i + 3] = 0;
    else if (v > 180) d.data[i + 3] = Math.round(((225 - v) / 45) * d.data[i + 3]);
  }
  c.putImageData(d, 0, 0);
}

function trimCanvas(canvas) {
  const c = canvas.getContext("2d");
  const { width: w, height: h } = canvas;
  const d = c.getImageData(0, 0, w, h).data;
  let x0 = w, y0 = h, x1 = -1, y1 = -1;
  for (let y = 0; y < h; y++) for (let x = 0; x < w; x++) {
    if (d[(y * w + x) * 4 + 3] > 10) { if (x < x0) x0 = x; if (x > x1) x1 = x; if (y < y0) y0 = y; if (y > y1) y1 = y; }
  }
  if (x1 < 0) return null;
  const pad = 8;
  x0 = Math.max(0, x0 - pad); y0 = Math.max(0, y0 - pad); x1 = Math.min(w - 1, x1 + pad); y1 = Math.min(h - 1, y1 + pad);
  const out = document.createElement("canvas");
  out.width = x1 - x0 + 1; out.height = y1 - y0 + 1;
  out.getContext("2d").drawImage(canvas, x0, y0, out.width, out.height, 0, 0, out.width, out.height);
  return out;
}

const clamp = (v, lo = 0, hi = 1) => Math.min(hi, Math.max(lo, v));
const nearest = (arr, v) => arr.reduce((a, b) => (Math.abs(b - v) < Math.abs(a - v) ? b : a));
function escapeHtml(s) {
  return String(s).replace(/[&<>"']/g, (c) => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" }[c]));
}
