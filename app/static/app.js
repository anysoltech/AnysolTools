(() => {
  "use strict";

  const ICONS = {
    merge: '<path d="M7 4v5a5 5 0 0 0 5 5 5 5 0 0 1 5 5v1M17 4v5a5 5 0 0 1-5 5M4 7l3-3 3 3M14 7l3-3 3 3"/>',
    split: '<path d="M12 20v-6a5 5 0 0 0-5-5H5M12 14a5 5 0 0 1 5-5h2M5 6 2 9l3 3M19 6l3 3-3 3"/>',
    reorder: '<path d="M4 7h11M4 12h8M4 17h11M18 5v14M15 16l3 3 3-3"/>',
    trash: '<path d="M4 7h16M9 7V4h6v3M6 7l1 13h10l1-13M10 11v6M14 11v6"/>',
    rotate: '<path d="M20 11a8 8 0 1 0-2.3 5.7M20 4v7h-7"/>',
    compress: '<path d="M8 3v5H3M16 3v5h5M8 21v-5H3M16 21v-5h5"/>',
    image: '<rect x="3" y="4" width="18" height="16" rx="2"/><circle cx="9" cy="10" r="2"/><path d="m21 16-5-5-9 9"/>',
    pdf: '<path d="M14 3H7a2 2 0 0 0-2 2v14a2 2 0 0 0 2 2h10a2 2 0 0 0 2-2V8z"/><path d="M14 3v5h5M9 13h1.5a1.5 1.5 0 0 1 0 3H9v-3zm0 3v2M14 13v5h1a2 2 0 0 0 0-5z"/>',
    doc: '<path d="M14 3H7a2 2 0 0 0-2 2v14a2 2 0 0 0 2 2h10a2 2 0 0 0 2-2V8z"/><path d="M14 3v5h5M8 13h8M8 17h5"/>',
    text: '<path d="M5 6V4h14v2M12 4v16M9 20h6"/>',
    numbers: '<path d="M4 20h16M7 4v10M5 6l2-2M12 6.5A2.5 2.5 0 1 1 16 8.5L12 14h5"/>',
    stamp: '<path d="M9 13V9a3 3 0 1 1 6 0v4M5 13h14v4H5zM5 21h14"/>',
    lock: '<rect x="4" y="10" width="16" height="11" rx="2"/><path d="M8 10V7a4 4 0 0 1 8 0v3M12 14v3"/>',
    unlock: '<rect x="4" y="10" width="16" height="11" rx="2"/><path d="M8 10V7a4 4 0 0 1 7.5-2M12 14v3"/>',
    resize: '<path d="M15 3h6v6M9 21H3v-6M21 3l-7 7M3 21l7-7"/>',
    convert: '<path d="M4 9h13l-3-3M20 15H7l3 3"/>',
  };
  const GROUP_COLOR = {
    Organize: "var(--g-organize)", Optimize: "var(--g-optimize)", Convert: "var(--g-convert)",
    Edit: "var(--g-edit)", Security: "var(--g-security)", Images: "var(--g-images)",
  };
  const icon = (t) => `<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round">${ICONS[t.icon] || ICONS.doc}</svg>`;
  const $ = (sel, root = document) => root.querySelector(sel);
  const esc = (s) => String(s).replace(/[&<>"']/g, (c) => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" }[c]));
  const fmtSize = (b) => b < 1024 ? `${b} B` : b < 1048576 ? `${(b / 1024).toFixed(0)} KB` : `${(b / 1048576).toFixed(1)} MB`;

  let CONFIG = null;
  let activeGroup = "All";
  const app = $("#app");
  $("#year").textContent = new Date().getFullYear();

  async function boot() {
    try {
      const res = await fetch("/api/config");
      CONFIG = await res.json();
    } catch {
      app.innerHTML = '<p class="error">Could not reach the server. Please refresh.</p>';
      return;
    }
    const groups = [...new Set(CONFIG.tools.map((t) => t.group))];
    $("#topnav").innerHTML = groups.map((g) => `<a href="#/?g=${encodeURIComponent(g)}">${esc(g)}</a>`).join("");
    window.addEventListener("hashchange", route);
    route();
  }

  function route() {
    const hash = location.hash.replace(/^#/, "") || "/";
    const [path, query] = hash.split("?");
    const m = path.match(/^\/tool\/([\w-]+)/);
    const tool = m && CONFIG.tools.find((t) => t.id === m[1]);
    if (tool) return renderTool(tool);
    const g = new URLSearchParams(query || "").get("g");
    if (g) activeGroup = g;
    renderHome();
  }

  // ---------------------------------------------------------------- home
  function renderHome() {
    document.title = `${CONFIG.app_name}: PDF and image tools by Anysol Technologies`;
    app.replaceChildren($("#tpl-home").content.cloneNode(true));
    const groups = ["All", ...new Set(CONFIG.tools.map((t) => t.group))];
    const filters = $(".filters", app);
    filters.innerHTML = groups.map((g) => `<button class="chip" role="tab" aria-selected="${g === activeGroup}" data-g="${esc(g)}">${esc(g)}</button>`).join("");
    filters.addEventListener("click", (e) => {
      const b = e.target.closest(".chip");
      if (!b) return;
      activeGroup = b.dataset.g;
      filters.querySelectorAll(".chip").forEach((c) => c.setAttribute("aria-selected", c === b));
      drawGrid();
    });
    drawGrid();
    window.scrollTo(0, 0);
  }

  function drawGrid() {
    const list = CONFIG.tools.filter((t) => activeGroup === "All" || t.group === activeGroup);
    $(".grid", app).innerHTML = list.map((t) => `
      <a class="tile" href="#/tool/${t.id}">
        <span class="tool-icon" style="--c:${GROUP_COLOR[t.group] || "var(--brand)"}">${icon(t)}</span>
        <h3>${esc(t.name)}</h3>
        <p>${esc(t.desc)}</p>
      </a>`).join("");
  }

  // ---------------------------------------------------------------- tool page
  function renderTool(tool) {
    document.title = `${tool.name} | ${CONFIG.app_name}`;
    app.replaceChildren($("#tpl-tool").content.cloneNode(true));
    window.scrollTo(0, 0);
    const root = $(".tool", app);
    const ic = $(".tool-icon", root);
    ic.style.setProperty("--c", GROUP_COLOR[tool.group] || "var(--brand)");
    ic.innerHTML = icon(tool);
    $(".tool-title", root).textContent = tool.name;
    $(".tool-desc", root).textContent = tool.desc;

    const stages = ["pick", "config", "work", "done"];
    const show = (s) => stages.forEach((n) => ($(`.stage-${n}`, root).hidden = n !== s));

    let files = [];
    let resultUrl = null;
    const input = $(".file-input", root);
    input.accept = tool.accept.join(",");
    input.multiple = !!tool.multiple;
    $(".drop-title", root).textContent = tool.multiple ? "Choose files" : "Choose a file";
    $(".drop-sub", root).textContent = tool.multiple ? "or drop them here" : "or drop it here";
    $(".drop-accept", root).textContent = `${tool.accept.map((a) => a.slice(1).toUpperCase()).join(", ")} · up to ${CONFIG.max_upload_mb} MB`;
    $(".sort-hint", root).hidden = !tool.sortable;
    $(".add-more", root).hidden = !tool.multiple;
    $(".run", root).textContent = tool.cta || "Process";

    const okType = (f) => tool.accept.includes("." + f.name.split(".").pop().toLowerCase());

    function addFiles(list) {
      const incoming = [...list];
      const bad = incoming.filter((f) => !okType(f));
      const good = incoming.filter(okType);
      if (!good.length) {
        alertMsg(bad.length ? `That file type isn't supported here. Use ${tool.accept.join(", ")}.` : "");
        return;
      }
      files = tool.multiple ? files.concat(good).slice(0, CONFIG.max_files) : [good[0]];
      drawFiles();
      show("config");
      alertMsg(bad.length ? `${bad.length} file(s) were skipped because the type isn't supported.` : "");
    }

    function alertMsg(text) {
      const el = $(".error", root);
      el.textContent = text;
      el.hidden = !text;
    }

    // drop zone
    const drop = $(".drop", root);
    drop.addEventListener("keydown", (e) => { if (e.key === "Enter" || e.key === " ") { e.preventDefault(); input.click(); } });
    ["dragenter", "dragover"].forEach((ev) => drop.addEventListener(ev, (e) => { e.preventDefault(); drop.classList.add("over"); }));
    ["dragleave", "drop"].forEach((ev) => drop.addEventListener(ev, () => drop.classList.remove("over")));
    drop.addEventListener("drop", (e) => { e.preventDefault(); addFiles(e.dataTransfer.files); });
    input.addEventListener("change", () => { addFiles(input.files); input.value = ""; });
    $(".add-more", root).addEventListener("click", () => input.click());
    // dropping onto the config stage adds files too
    $(".stage-config", root).addEventListener("dragover", (e) => { if (e.dataTransfer.types.includes("Files")) e.preventDefault(); });
    $(".stage-config", root).addEventListener("drop", (e) => { if (e.dataTransfer.files.length) { e.preventDefault(); addFiles(e.dataTransfer.files); } });

    // file list
    const listEl = $(".file-list", root);
    let dragIdx = null;
    function drawFiles() {
      listEl.querySelectorAll("img").forEach((img) => URL.revokeObjectURL(img.src));
      listEl.innerHTML = "";
      files.forEach((f, i) => {
        const li = document.createElement("li");
        li.className = "file-item" + (tool.sortable ? " sortable" : "");
        li.draggable = !!tool.sortable;
        const ext = f.name.split(".").pop().toUpperCase().slice(0, 4);
        const isImg = /^image\//.test(f.type) && f.size < 15e6;
        li.innerHTML = `
          <span class="file-thumb">${isImg ? `<img alt="" src="${URL.createObjectURL(f)}">` : esc(ext)}</span>
          <span class="file-info"><div class="file-name" title="${esc(f.name)}">${esc(f.name)}</div><div class="file-size">${fmtSize(f.size)}</div></span>
          ${tool.sortable ? `<button type="button" class="icon-btn up" aria-label="Move up" ${i === 0 ? "disabled" : ""}>↑</button><button type="button" class="icon-btn down" aria-label="Move down" ${i === files.length - 1 ? "disabled" : ""}>↓</button>` : ""}
          <button type="button" class="icon-btn remove" aria-label="Remove ${esc(f.name)}">✕</button>`;
        li.querySelector(".remove").onclick = () => { files.splice(i, 1); files.length ? drawFiles() : show("pick"); };
        if (tool.sortable) {
          li.querySelector(".up").onclick = () => move(i, i - 1);
          li.querySelector(".down").onclick = () => move(i, i + 1);
          li.addEventListener("dragstart", (e) => { dragIdx = i; li.classList.add("dragging"); e.dataTransfer.effectAllowed = "move"; e.dataTransfer.setData("text/plain", String(i)); });
          li.addEventListener("dragend", () => { li.classList.remove("dragging"); dragIdx = null; });
          li.addEventListener("dragover", (e) => { if (dragIdx !== null) { e.preventDefault(); li.classList.add("drop-target"); } });
          li.addEventListener("dragleave", () => li.classList.remove("drop-target"));
          li.addEventListener("drop", (e) => { if (dragIdx !== null) { e.preventDefault(); e.stopPropagation(); move(dragIdx, i); } });
        }
        listEl.appendChild(li);
      });
    }
    function move(from, to) {
      if (to < 0 || to >= files.length || from === to) return;
      const [f] = files.splice(from, 1);
      files.splice(to, 0, f);
      drawFiles();
    }

    // options
    const optsEl = $(".options", root);
    optsEl.innerHTML = tool.options.map((o) => {
      const id = `opt-${o.name}`;
      let ctl;
      if (o.type === "select") {
        ctl = `<select id="${id}" name="${o.name}">${o.choices.map((c) => `<option value="${esc(c.value)}" ${c.value === o.default ? "selected" : ""}>${esc(c.label)}</option>`).join("")}</select>`;
      } else {
        const t = ["number", "password", "color"].includes(o.type) ? o.type : "text";
        ctl = `<input id="${id}" name="${o.name}" type="${t}" value="${esc(o.default)}" ${t === "password" ? 'autocomplete="new-password"' : ""}>`;
      }
      return `<div class="field" data-name="${o.name}"><label for="${id}">${esc(o.label)}</label>${ctl}${o.help ? `<span class="help">${esc(o.help)}</span>` : ""}</div>`;
    }).join("") || '<p class="muted">No options needed. Just press the button.</p>';
    const form = $(".options-panel", root);
    function applyShowIf() {
      tool.options.forEach((o) => {
        if (!o.show_if) return;
        const ok = Object.entries(o.show_if).every(([k, vals]) => vals.includes(form.elements[k]?.value));
        optsEl.querySelector(`[data-name="${o.name}"]`).hidden = !ok;
      });
    }
    form.addEventListener("change", applyShowIf);
    applyShowIf();

    // submit
    form.addEventListener("submit", (e) => {
      e.preventDefault();
      if (!files.length) return show("pick");
      alertMsg("");
      const total = files.reduce((a, f) => a + f.size, 0);
      if (total > CONFIG.max_upload_mb * 1048576) return alertMsg(`Files add up to ${fmtSize(total)}; the limit is ${CONFIG.max_upload_mb} MB.`);
      const fd = new FormData();
      files.forEach((f) => fd.append("files", f, f.name));
      tool.options.forEach((o) => {
        const field = optsEl.querySelector(`[data-name="${o.name}"]`);
        if (field && !field.hidden) fd.append(o.name, form.elements[o.name].value);
      });
      upload(fd);
    });

    function upload(fd) {
      show("work");
      const bar = $(".progress span", root);
      const title = $(".work-title", root);
      title.textContent = "Uploading…";
      bar.style.width = "0";
      const xhr = new XMLHttpRequest();
      xhr.open("POST", `/api/tools/${tool.id}`);
      xhr.responseType = "blob";
      xhr.upload.onprogress = (e) => { if (e.lengthComputable) bar.style.width = `${(e.loaded / e.total) * 100}%`; };
      xhr.upload.onload = () => { title.textContent = "Processing…"; bar.style.width = "100%"; };
      xhr.onerror = () => { show("config"); alertMsg("Network error. Check your connection and try again."); };
      xhr.onload = async () => {
        if (xhr.status !== 200) {
          let msg = "Something went wrong.";
          try { const j = JSON.parse(await xhr.response.text()); msg = j.error || j.detail || msg; } catch { /* keep default */ }
          show("config");
          return alertMsg(msg);
        }
        const cd = xhr.getResponseHeader("Content-Disposition") || "";
        const m = cd.match(/filename\*=UTF-8''([^;]+)/i) || cd.match(/filename="?([^";]+)"?/i);
        const name = m ? decodeURIComponent(m[1]) : "result";
        if (resultUrl) URL.revokeObjectURL(resultUrl);
        resultUrl = URL.createObjectURL(xhr.response);
        const a = $(".download", root);
        a.href = resultUrl;
        a.download = name;
        a.textContent = `Download ${name.split(".").pop().toUpperCase()}`;
        const before = files.reduce((s, f) => s + f.size, 0);
        let meta = `${name} · ${fmtSize(xhr.response.size)}`;
        if (/compress/.test(tool.id)) {
          const saved = before > 0 ? Math.round((1 - xhr.response.size / before) * 100) : 0;
          meta += saved > 0 ? ` · ${saved}% smaller` : " · already well optimized";
        }
        $(".done-meta", root).textContent = meta;
        show("done");
        a.click();
      };
      xhr.send(fd);
    }

    $(".again", root).addEventListener("click", () => {
      files = [];
      if (resultUrl) URL.revokeObjectURL(resultUrl);
      resultUrl = null;
      show("pick");
    });

    show("pick");
  }

  boot();
})();
