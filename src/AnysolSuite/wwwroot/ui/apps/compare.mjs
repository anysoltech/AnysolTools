// Compare Files & Folders: a side-by-side comparer in the spirit of desktop diff tools.
// Text, code and documents (PDF, Word, Excel, PowerPoint), whole folders or ZIP files,
// and images. Everything runs in the browser; files never leave the device.
import { diffKeys, inlineDiff, crc32, readZip, fileToText, TEXT_EXT, DOC_EXT, IMG_EXT } from "../compare-lib.mjs";

const esc = (s) => String(s).replace(/[&<>"']/g, (c) => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" }[c]));
const fmtSize = (b) => (b == null ? "" : b < 1024 ? `${b} B` : b < 1048576 ? `${(b / 1024).toFixed(1)} KB` : `${(b / 1048576).toFixed(1)} MB`);
const fmtDate = (d) => (d ? new Date(d).toLocaleString() : "");

export function mount({ host }) {
  host.innerHTML = `
    <div class="cmp">
      <div class="cmp-tabs" role="tablist">
        <button type="button" role="tab" data-mode="text" class="active">Text &amp; documents</button>
        <button type="button" role="tab" data-mode="folder">Folders &amp; ZIPs</button>
        <button type="button" role="tab" data-mode="image">Images</button>
        <span class="cmp-private">🔒 Runs in your browser. Files are not uploaded.</span>
      </div>
      <section class="cmp-pane" data-pane="text"></section>
      <section class="cmp-pane" data-pane="folder" hidden></section>
      <section class="cmp-pane" data-pane="image" hidden></section>
    </div>`;
  const panes = Object.fromEntries([...host.querySelectorAll(".cmp-pane")].map((p) => [p.dataset.pane, p]));
  const setMode = (m) => {
    host.querySelectorAll(".cmp-tabs button").forEach((b) => b.classList.toggle("active", b.dataset.mode === m));
    Object.entries(panes).forEach(([k, p]) => (p.hidden = k !== m));
  };
  host.querySelector(".cmp-tabs").addEventListener("click", (e) => { const b = e.target.closest("button[data-mode]"); if (b) setMode(b.dataset.mode); });

  const text = textCompare(panes.text);
  const images = imageCompare(panes.image);
  folderCompare(panes.folder, {
    openText: async (l, r) => { setMode("text"); await text.load(l, r, () => setMode("folder")); },
    openImage: (l, r) => { setMode("image"); images.load(l, r, () => setMode("folder")); },
  });
  return { setFiles() {}, destroy() { host.innerHTML = ""; } };
}

// ================================================================== text
function textCompare(root) {
  root.innerHTML = `
    <div class="cmp-input">
      ${["left", "right"].map((side) => `
        <div class="cmp-side" data-side="${side}">
          <div class="cmp-side-head">
            <strong>${side === "left" ? "Left" : "Right"}</strong>
            <span class="cmp-name muted"></span>
            <label class="btn small cmp-open">Open file<input type="file" hidden></label>
          </div>
          <textarea spellcheck="false" placeholder="Paste text here, or open or drop a file: text, code, CSV, JSON, PDF, Word, Excel, PowerPoint or any binary file"></textarea>
        </div>`).join("")}
    </div>
    <div class="cmp-actions">
      <label><input type="checkbox" class="o-ws"> Ignore whitespace</label>
      <label><input type="checkbox" class="o-case"> Ignore case</label>
      <label><input type="checkbox" class="o-blank"> Ignore blank lines</label>
      <button type="button" class="btn primary cmp-go">Compare</button>
    </div>
    <div class="cmp-result" hidden>
      <div class="cmp-bar sticky">
        <button type="button" class="btn small cmp-back" hidden>← Folder results</button>
        <button type="button" class="btn small cmp-edit">Edit</button>
        <button type="button" class="btn small cmp-prev" title="Previous difference (Shift+F7)">↑ Prev</button>
        <button type="button" class="btn small cmp-next" title="Next difference (F7)">↓ Next</button>
        <label class="cmp-check"><input type="checkbox" class="o-only"> Only differences</label>
        <label class="cmp-check"><input type="checkbox" class="o-wrap"> Wrap lines</label>
        <span class="cmp-stats"></span>
        <span class="cmp-spacer"></span>
        <button type="button" class="btn small cmp-swap" title="Swap sides">⇄ Swap</button>
        <button type="button" class="btn small cmp-dl-l">Save left</button>
        <button type="button" class="btn small cmp-dl-r">Save right</button>
      </div>
      <div class="cmp-heads"><div class="cmp-hl"></div><div></div><div class="cmp-hr"></div></div>
      <div class="cmp-table-wrap"><table class="cmp-table"><colgroup><col class="c-n"><col><col class="c-g"><col class="c-n"><col></colgroup><tbody></tbody></table></div>
    </div>`;
  const q = (s) => root.querySelector(s);
  const sides = { left: { name: "", text: "" }, right: { name: "", text: "" } };
  const area = (side) => root.querySelector(`[data-side="${side}"] textarea`);
  let onBack = null;

  async function loadFile(side, file) {
    const el = root.querySelector(`[data-side="${side}"]`);
    el.querySelector(".cmp-name").textContent = `Reading ${file.name}…`;
    try {
      const { text, kind } = await fileToText(file, file.name);
      sides[side].name = file.name;
      area(side).value = text;
      el.querySelector(".cmp-name").textContent = `${file.name} · ${fmtSize(file.size)}${kind !== "text" ? ` · compared as ${kind}` : ""}`;
    } catch (err) {
      el.querySelector(".cmp-name").textContent = err.message || "This file couldn't be read.";
    }
  }
  ["left", "right"].forEach((side) => {
    const el = root.querySelector(`[data-side="${side}"]`);
    el.querySelector("input[type=file]").addEventListener("change", (e) => { if (e.target.files[0]) loadFile(side, e.target.files[0]); e.target.value = ""; });
    el.addEventListener("dragover", (e) => { e.preventDefault(); el.classList.add("over"); });
    el.addEventListener("dragleave", () => el.classList.remove("over"));
    el.addEventListener("drop", (e) => {
      e.preventDefault(); el.classList.remove("over");
      const files = [...e.dataTransfer.files];
      if (files.length >= 2) { loadFile("left", files[0]); loadFile("right", files[1]); }
      else if (files[0]) loadFile(side, files[0]);
    });
    area(side).addEventListener("input", () => { sides[side].name = sides[side].name || ""; });
  });

  let left = [], right = [], rows = [], hunks = [], cur = -1;
  const opts = () => ({ ws: q(".o-ws").checked, cs: q(".o-case").checked, blank: q(".o-blank").checked });
  const key = (line, o) => {
    let k = o.ws ? line.replace(/\s+/g, " ").trim() : line;
    return o.cs ? k.toLowerCase() : k;
  };
  const split = (s) => (s.length ? s.replace(/\r\n?/g, "\n").split("\n") : []);

  function compute() {
    const o = opts();
    // Lines that are ignored (blank lines) are matched separately so they never count as differences.
    const keep = (arr) => arr.map((l, i) => [l, i]).filter(([l]) => !(o.blank && !l.trim()));
    const ka = keep(left), kb = keep(right);
    const ops = diffKeys(ka.map(([l]) => key(l, o)), kb.map(([l]) => key(l, o)));
    rows = []; hunks = [];
    let i = 0, j = 0, pa = 0, pb = 0;
    const flushSkipped = (ta, tb) => {
      while (pa < ta || pb < tb) {
        rows.push({ t: "eq", a: pa < ta ? pa : null, b: pb < tb ? pb : null, skip: true });
        if (pa < ta) pa++; if (pb < tb) pb++;
      }
    };
    for (let p = 0; p < ops.length;) {
      if (ops[p] === "e") {
        flushSkipped(ka[i][1], kb[j][1]);
        rows.push({ t: "eq", a: ka[i][1], b: kb[j][1] });
        pa = ka[i][1] + 1; pb = kb[j][1] + 1; i++; j++; p++;
        continue;
      }
      const dels = [], ins = [];
      while (p < ops.length && ops[p] !== "e") { if (ops[p] === "d") dels.push(ka[i++][1]); else ins.push(kb[j++][1]); p++; }
      const h = { start: rows.length, aFrom: dels.length ? dels[0] : (i < ka.length ? ka[i][1] : left.length), aTo: dels.length ? dels[dels.length - 1] + 1 : null,
        bFrom: ins.length ? ins[0] : (j < kb.length ? kb[j][1] : right.length), bTo: ins.length ? ins[ins.length - 1] + 1 : null };
      h.aTo ??= h.aFrom; h.bTo ??= h.bFrom;
      for (let r = 0; r < Math.max(dels.length, ins.length); r++) {
        const a = dels[r] ?? null, b = ins[r] ?? null;
        rows.push({ t: a !== null && b !== null ? "chg" : a !== null ? "del" : "ins", a, b, h: hunks.length });
      }
      pa = h.aTo; pb = h.bTo;
      h.end = rows.length;
      hunks.push(h);
    }
    flushSkipped(left.length, right.length);
  }

  function render() {
    const only = q(".o-only").checked;
    const ctx = 3;
    const tb = q(".cmp-table tbody");
    const out = [];
    const near = new Uint8Array(rows.length);
    if (only) rows.forEach((r, i) => { if (r.t !== "eq") for (let k = Math.max(0, i - ctx); k <= Math.min(rows.length - 1, i + ctx); k++) near[k] = 1; });
    let hidden = 0;
    const flushHidden = (i) => { if (hidden) { out.push(`<tr class="cmp-fold" data-at="${i}"><td colspan="5">⋯ ${hidden} identical line${hidden === 1 ? "" : "s"} hidden. Click to show</td></tr>`); hidden = 0; } };
    rows.forEach((r, i) => {
      if (only && r.t === "eq" && !near[i]) { hidden++; return; }
      flushHidden(i);
      let lh = r.a !== null ? esc(left[r.a]) : "", rh = r.b !== null ? esc(right[r.b]) : "";
      if (r.t === "chg") [lh, rh] = inlineDiff(left[r.a], right[r.b], esc);
      const first = r.h !== undefined && hunks[r.h].start === i;
      const gutter = first ? `<button type="button" class="cmp-copy" data-h="${r.h}" data-dir="r" title="Copy this change to the right">→</button><button type="button" class="cmp-copy" data-h="${r.h}" data-dir="l" title="Copy this change to the left">←</button>` : "";
      out.push(`<tr class="r-${r.t}${r.skip ? " r-skip" : ""}"${first ? ` id="cmp-h${r.h}"` : ""}><td class="n">${r.a !== null ? r.a + 1 : ""}</td><td class="t l">${lh || (r.a !== null ? "" : "")}</td><td class="g">${gutter}</td><td class="n">${r.b !== null ? r.b + 1 : ""}</td><td class="t r">${rh}</td></tr>`);
    });
    flushHidden(rows.length);
    tb.innerHTML = out.join("");
    const changed = rows.filter((r) => r.t !== "eq");
    const del = rows.filter((r) => r.a !== null && r.t !== "eq").length, ins = rows.filter((r) => r.b !== null && r.t !== "eq").length;
    q(".cmp-stats").innerHTML = hunks.length
      ? `<b>${hunks.length}</b> difference${hunks.length === 1 ? "" : "s"} · <span class="s-del">−${del}</span> <span class="s-ins">+${ins}</span>`
      : changed.length ? "" : `<span class="s-same">✓ The two sides are identical${opts().ws || opts().cs || opts().blank ? " (with the ignore options)" : ""}</span>`;
    q(".cmp-hl").textContent = sides.left.name || "Left";
    q(".cmp-hr").textContent = sides.right.name || "Right";
    q(".cmp-table").classList.toggle("wrap", q(".o-wrap").checked);
  }

  function run() {
    left = split(area("left").value);
    right = split(area("right").value);
    compute();
    if (left.length + right.length > 4000 && !q(".o-only").dataset.touched) q(".o-only").checked = true;
    q(".cmp-input").hidden = q(".cmp-actions").hidden = true;
    q(".cmp-result").hidden = false;
    cur = -1;
    render();
  }

  function go(dir) {
    if (!hunks.length) return;
    cur = (cur + dir + hunks.length) % hunks.length;
    const el = root.querySelector(`#cmp-h${cur}`);
    if (!el) return;
    root.querySelectorAll(".cur").forEach((x) => x.classList.remove("cur"));
    el.classList.add("cur");
    el.scrollIntoView({ block: "center", behavior: "smooth" });
  }

  q(".cmp-go").onclick = run;
  q(".cmp-edit").onclick = () => {
    area("left").value = left.join("\n"); area("right").value = right.join("\n");
    q(".cmp-result").hidden = true; q(".cmp-input").hidden = q(".cmp-actions").hidden = false;
  };
  q(".cmp-prev").onclick = () => go(-1);
  q(".cmp-next").onclick = () => go(1);
  q(".o-only").addEventListener("change", (e) => { e.target.dataset.touched = "1"; render(); });
  q(".o-wrap").addEventListener("change", render);
  ["ws", "case", "blank"].forEach((k) => q(`.o-${k}`).addEventListener("change", () => { if (!q(".cmp-result").hidden) { compute(); render(); } }));
  q(".cmp-swap").onclick = () => { [left, right] = [right, left]; [sides.left, sides.right] = [sides.right, sides.left]; compute(); render(); };
  q(".cmp-table").addEventListener("click", (e) => {
    const fold = e.target.closest(".cmp-fold");
    if (fold) { q(".o-only").checked = false; q(".o-only").dataset.touched = "1"; render(); return; }
    const b = e.target.closest(".cmp-copy");
    if (!b) return;
    const h = hunks[Number(b.dataset.h)];
    if (b.dataset.dir === "r") right.splice(h.bFrom, h.bTo - h.bFrom, ...left.slice(h.aFrom, h.aTo));
    else left.splice(h.aFrom, h.aTo - h.aFrom, ...right.slice(h.bFrom, h.bTo));
    compute(); render();
  });
  const save = (lines, name) => {
    const a = document.createElement("a");
    a.href = URL.createObjectURL(new Blob([lines.join("\n")], { type: "text/plain;charset=utf-8" }));
    a.download = name && !DOC_EXT.test(name) ? name : `${(name || "compared").replace(/\.[^.]+$/, "")}.txt`;
    a.click();
    setTimeout(() => URL.revokeObjectURL(a.href), 2000);
  };
  q(".cmp-dl-l").onclick = () => save(left, sides.left.name || "left.txt");
  q(".cmp-dl-r").onclick = () => save(right, sides.right.name || "right.txt");
  q(".cmp-back").onclick = () => onBack && onBack();
  const onKey = (e) => {
    if (!root.isConnected) return document.removeEventListener("keydown", onKey);
    if (root.hidden || q(".cmp-result").hidden) return;
    if (e.key === "F7") { e.preventDefault(); go(e.shiftKey ? -1 : 1); }
  };
  document.addEventListener("keydown", onKey);

  return {
    async load(l, r, back) {
      onBack = back;
      q(".cmp-back").hidden = !back;
      await Promise.all([loadFile("left", l), loadFile("right", r)]);
      run();
    },
  };
}

// ================================================================== folders
function folderCompare(root, { openText, openImage }) {
  root.innerHTML = `
    <div class="cmp-input">
      ${["left", "right"].map((side) => `
        <div class="cmp-side cmp-src" data-side="${side}">
          <div class="cmp-side-head"><strong>${side === "left" ? "Left" : "Right"}</strong></div>
          <div class="cmp-src-btns">
            <label class="btn small">Choose folder<input type="file" class="in-dir" webkitdirectory multiple hidden></label>
            <label class="btn small">Choose ZIP<input type="file" class="in-zip" accept=".zip,.jar,.docx,.xlsx,.pptx,.apk,.epub" hidden></label>
          </div>
          <p class="cmp-src-info muted">No folder chosen.</p>
        </div>`).join("")}
    </div>
    <div class="cmp-actions"><button type="button" class="btn primary cmp-go" disabled>Compare folders</button></div>
    <div class="cmp-result" hidden>
      <div class="cmp-bar sticky">
        <button type="button" class="btn small cmp-edit">Change folders</button>
        <div class="seg" role="group">
          <button type="button" data-f="all" class="active">All</button>
          <button type="button" data-f="diff">Differences</button>
          <button type="button" data-f="same">Same</button>
        </div>
        <input type="search" class="cmp-filter" placeholder="Filter by name">
        <span class="cmp-stats"></span>
        <span class="cmp-spacer"></span>
        <button type="button" class="btn small cmp-report">Save report (CSV)</button>
      </div>
      <p class="muted cmp-progress" hidden></p>
      <div class="cmp-table-wrap"><table class="cmp-files"><thead><tr><th></th><th>Name</th><th>Left size</th><th>Left modified</th><th>Right size</th><th>Right modified</th></tr></thead><tbody></tbody></table></div>
    </div>`;
  const q = (s) => root.querySelector(s);
  const src = { left: null, right: null };
  let results = [], filter = "all";

  const info = (side, text) => (root.querySelector(`[data-side="${side}"] .cmp-src-info`).textContent = text);
  const ready = () => (q(".cmp-go").disabled = !(src.left && src.right));

  ["left", "right"].forEach((side) => {
    const el = root.querySelector(`[data-side="${side}"]`);
    el.querySelector(".in-dir").addEventListener("change", (e) => {
      const files = [...e.target.files];
      if (!files.length) return;
      const top = (files[0].webkitRelativePath || "").split("/")[0];
      const map = new Map();
      files.forEach((f) => map.set((f.webkitRelativePath || f.name).split("/").slice(1).join("/") || f.name, { size: f.size, date: f.lastModified, blob: f, name: f.name }));
      src[side] = { label: top || "folder", map };
      info(side, `📁 ${top} · ${map.size} files`);
      ready();
    });
    el.querySelector(".in-zip").addEventListener("change", async (e) => {
      const f = e.target.files[0];
      if (!f) return;
      try {
        const entries = await readZip(f);
        const map = new Map(entries.map((x) => [x.name, { size: x.size, date: x.date, crc: x.crc, zip: x, name: x.name.split("/").pop() }]));
        src[side] = { label: f.name, map };
        info(side, `🗜 ${f.name} · ${map.size} files`);
      } catch (err) { src[side] = null; info(side, err.message); }
      ready();
    });
  });

  const blobOf = async (x) => x.blob || new Blob([await x.zip.bytes()]);
  const crcOf = async (x) => (x.crc !== undefined ? x.crc : (x.crc = await crc32(x.blob)));

  async function compare() {
    q(".cmp-input").hidden = q(".cmp-actions").hidden = true;
    q(".cmp-result").hidden = false;
    const names = [...new Set([...src.left.map.keys(), ...src.right.map.keys()])].sort((a, b) => a.localeCompare(b, undefined, { numeric: true }));
    results = names.map((name) => ({ name, l: src.left.map.get(name), r: src.right.map.get(name), status: "…" }));
    const prog = q(".cmp-progress");
    prog.hidden = false;
    draw();
    let done = 0;
    for (const res of results) {
      if (!res.l) res.status = "right";
      else if (!res.r) res.status = "left";
      else if (res.l.size !== res.r.size) res.status = "diff";
      else {
        try { res.status = (await crcOf(res.l)) === (await crcOf(res.r)) ? "same" : "diff"; }
        catch { res.status = "error"; }
      }
      if (++done % 25 === 0) { prog.textContent = `Comparing… ${done} of ${results.length}`; draw(); await new Promise((r) => setTimeout(r)); }
    }
    prog.hidden = true;
    draw();
  }

  const LABEL = { same: ["=", "Same"], diff: ["≠", "Different"], left: ["◀", "Only in left"], right: ["▶", "Only in right"], error: ["!", "Couldn't read"], "…": ["…", "Checking"] };
  function draw() {
    const term = q(".cmp-filter").value.trim().toLowerCase();
    const shown = results.filter((r) => (filter === "all" || (filter === "same" ? r.status === "same" : r.status !== "same")) && (!term || r.name.toLowerCase().includes(term)));
    q(".cmp-files tbody").innerHTML = shown.slice(0, 5000).map((r) => {
      const [ic, label] = LABEL[r.status];
      const canOpen = r.status === "diff" || (r.status === "same" && r.l && r.r);
      return `<tr class="f-${r.status}${canOpen ? " openable" : ""}" data-name="${esc(r.name)}" title="${label}${canOpen ? ". Click to compare" : ""}">
        <td class="ic">${ic}</td><td class="nm">${esc(r.name)}</td>
        <td>${r.l ? fmtSize(r.l.size) : ""}</td><td class="dt">${r.l ? fmtDate(r.l.date) : ""}</td>
        <td>${r.r ? fmtSize(r.r.size) : ""}</td><td class="dt">${r.r ? fmtDate(r.r.date) : ""}</td></tr>`;
    }).join("") + (shown.length > 5000 ? `<tr><td colspan="6" class="muted">Showing 5000 of ${shown.length}. Use the filter to narrow down.</td></tr>` : "");
    const c = (s) => results.filter((r) => r.status === s).length;
    q(".cmp-stats").innerHTML = `<span class="s-same">${c("same")} same</span> · <span class="s-del">${c("diff")} different</span> · ${c("left")} only left · ${c("right")} only right`;
  }

  q(".cmp-go").onclick = compare;
  q(".cmp-edit").onclick = () => { q(".cmp-result").hidden = true; q(".cmp-input").hidden = q(".cmp-actions").hidden = false; };
  q(".seg").addEventListener("click", (e) => {
    const b = e.target.closest("button[data-f]"); if (!b) return;
    filter = b.dataset.f;
    root.querySelectorAll(".seg button").forEach((x) => x.classList.toggle("active", x === b));
    draw();
  });
  q(".cmp-filter").addEventListener("input", draw);
  q(".cmp-files").addEventListener("click", async (e) => {
    const tr = e.target.closest("tr.openable");
    if (!tr) return;
    const r = results.find((x) => x.name === tr.dataset.name);
    const [lb, rb] = await Promise.all([blobOf(r.l), blobOf(r.r)]);
    const lf = new File([lb], r.l.name), rf = new File([rb], r.r.name);
    if (IMG_EXT.test(r.name) && !/\.svg$/i.test(r.name)) openImage(lf, rf);
    else openText(lf, rf);
  });
  q(".cmp-report").onclick = () => {
    const cell = (v) => `"${String(v ?? "").replace(/"/g, '""')}"`;
    const lines = [["Status", "Name", "Left size", "Left modified", "Right size", "Right modified"].map(cell).join(",")];
    results.forEach((r) => lines.push([LABEL[r.status][1], r.name, r.l?.size, r.l ? fmtDate(r.l.date) : "", r.r?.size, r.r ? fmtDate(r.r.date) : ""].map(cell).join(",")));
    const a = document.createElement("a");
    a.href = URL.createObjectURL(new Blob(["﻿" + lines.join("\r\n")], { type: "text/csv" }));
    a.download = "folder-comparison.csv";
    a.click();
  };
}

// ================================================================== images
function imageCompare(root) {
  root.innerHTML = `
    <div class="cmp-input">
      ${["left", "right"].map((side) => `
        <div class="cmp-side cmp-src" data-side="${side}">
          <div class="cmp-side-head"><strong>${side === "left" ? "Left" : "Right"}</strong><span class="cmp-name muted"></span></div>
          <label class="btn small">Choose image<input type="file" accept="image/*" hidden></label>
          <div class="cmp-thumb"></div>
        </div>`).join("")}
    </div>
    <div class="cmp-result" hidden>
      <div class="cmp-bar sticky">
        <button type="button" class="btn small cmp-back" hidden>← Folder results</button>
        <div class="seg" role="group">
          <button type="button" data-v="side" class="active">Side by side</button>
          <button type="button" data-v="slider">Slider</button>
          <button type="button" data-v="diff">Differences</button>
          <button type="button" data-v="blink">Blink</button>
        </div>
        <label class="cmp-check">Tolerance <input type="range" class="tol" min="0" max="80" value="16"></label>
        <span class="cmp-stats"></span>
      </div>
      <div class="cmp-stage"></div>
    </div>`;
  const q = (s) => root.querySelector(s);
  const imgs = { left: null, right: null };
  let view = "side", blinkTimer = null, onBack = null;

  const load = (file) => new Promise((res, rej) => { const i = new Image(); i.onload = () => res(i); i.onerror = () => rej(new Error("This image couldn't be opened.")); i.src = URL.createObjectURL(file); });
  async function setSide(side, file) {
    const el = root.querySelector(`[data-side="${side}"]`);
    try {
      imgs[side] = await load(file);
      el.querySelector(".cmp-name").textContent = `${file.name} · ${imgs[side].naturalWidth}×${imgs[side].naturalHeight}`;
      el.querySelector(".cmp-thumb").innerHTML = `<img alt="" src="${imgs[side].src}">`;
    } catch (err) { el.querySelector(".cmp-name").textContent = err.message; }
    if (imgs.left && imgs.right) show();
  }
  ["left", "right"].forEach((side) => root.querySelector(`[data-side="${side}"] input`).addEventListener("change", (e) => { if (e.target.files[0]) setSide(side, e.target.files[0]); }));

  function show() {
    q(".cmp-result").hidden = false;
    clearInterval(blinkTimer);
    const stage = q(".cmp-stage");
    const L = imgs.left, R = imgs.right;
    const w = Math.max(L.naturalWidth, R.naturalWidth), h = Math.max(L.naturalHeight, R.naturalHeight);
    const sizeNote = L.naturalWidth !== R.naturalWidth || L.naturalHeight !== R.naturalHeight ? ` · sizes differ (${L.naturalWidth}×${L.naturalHeight} vs ${R.naturalWidth}×${R.naturalHeight})` : "";
    if (view === "side") {
      stage.innerHTML = `<div class="cmp-two"><img alt="Left" src="${L.src}"><img alt="Right" src="${R.src}"></div>`;
      q(".cmp-stats").textContent = sizeNote.replace(/^ · /, "");
    } else if (view === "slider") {
      stage.innerHTML = `<div class="cmp-slider" style="aspect-ratio:${w}/${h}"><img alt="" src="${R.src}"><div class="cmp-clip"><img alt="" src="${L.src}"></div><input type="range" min="0" max="100" value="50" aria-label="Slider"></div>`;
      const clip = stage.querySelector(".cmp-clip"), range = stage.querySelector("input");
      const upd = () => { clip.style.clipPath = `inset(0 ${100 - range.value}% 0 0)`; };
      range.addEventListener("input", upd); upd();
      q(".cmp-stats").textContent = "Drag the slider: left image on the left side" + sizeNote;
    } else if (view === "blink") {
      stage.innerHTML = `<div class="cmp-blink"><img alt="" src="${L.src}"></div>`;
      const im = stage.querySelector("img");
      let on = false;
      blinkTimer = setInterval(() => { on = !on; im.src = on ? R.src : L.src; }, 600);
      q(".cmp-stats").textContent = "Switching between the two images" + sizeNote;
    } else {
      const scale = Math.min(1, 1600 / Math.max(w, h));
      const cw = Math.round(w * scale), ch = Math.round(h * scale);
      const px = (img) => { const c = document.createElement("canvas"); c.width = cw; c.height = ch; const g = c.getContext("2d", { willReadFrequently: true }); g.drawImage(img, 0, 0, img.naturalWidth * scale, img.naturalHeight * scale); return g.getImageData(0, 0, cw, ch); };
      const a = px(L), b = px(R);
      const out = new ImageData(cw, ch);
      const tol = Number(q(".tol").value) * 3;
      let changed = 0;
      for (let i = 0; i < a.data.length; i += 4) {
        const d = Math.abs(a.data[i] - b.data[i]) + Math.abs(a.data[i + 1] - b.data[i + 1]) + Math.abs(a.data[i + 2] - b.data[i + 2]) + Math.abs(a.data[i + 3] - b.data[i + 3]);
        const grey = (a.data[i] * 0.3 + a.data[i + 1] * 0.59 + a.data[i + 2] * 0.11) * 0.35 + 165;
        if (d > tol) { changed++; out.data.set([230, 30, 60, 255], i); } else out.data.set([grey, grey, grey, 255], i);
      }
      const c = document.createElement("canvas"); c.width = cw; c.height = ch; c.getContext("2d").putImageData(out, 0, 0);
      stage.innerHTML = ""; stage.appendChild(c); c.className = "cmp-diffimg";
      const pct = (changed / (cw * ch)) * 100;
      q(".cmp-stats").innerHTML = changed ? `<span class="s-del">${pct < 0.01 ? "<0.01" : pct.toFixed(2)}% of pixels differ</span>${sizeNote}` : `<span class="s-same">✓ No visible differences</span>${sizeNote}`;
    }
  }
  q(".seg").addEventListener("click", (e) => {
    const b = e.target.closest("button[data-v]"); if (!b) return;
    view = b.dataset.v;
    root.querySelectorAll(".seg button").forEach((x) => x.classList.toggle("active", x === b));
    show();
  });
  q(".tol").addEventListener("change", () => view === "diff" && show());
  q(".cmp-back").onclick = () => { clearInterval(blinkTimer); onBack && onBack(); };
  return {
    async load(l, r, back) { onBack = back; q(".cmp-back").hidden = !back; await Promise.all([setSide("left", l), setSide("right", r)]); },
  };
}
