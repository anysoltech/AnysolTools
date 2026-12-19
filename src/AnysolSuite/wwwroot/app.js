(() => {
  "use strict";

  const ICONS = {
    diff2: '<rect x="3" y="3" width="7.5" height="18" rx="1.5"/><rect x="13.5" y="3" width="7.5" height="18" rx="1.5"/><path d="M5.5 8h2.5M5.5 12h2.5M16 8h2.5M16 16h2.5M10.5 12h3M12.5 10.5 14 12l-1.5 1.5"/>',
    regex: '<path d="M17 3v8M13.5 5l7 4M20.5 5l-7 4"/><rect x="3" y="15" width="6" height="6" rx="1"/><path d="M12 21h0"/>',
    palette: '<path d="M12 3a9 9 0 1 0 0 18c1.1 0 1.6-.8 1.6-1.6 0-.5-.2-.8-.4-1.1-.3-.3-.4-.7-.4-1.1 0-.9.7-1.6 1.6-1.6H16a5 5 0 0 0 5-5c0-4.1-4-7.6-9-7.6z"/><circle cx="7.5" cy="11" r="1"/><circle cx="10" cy="7" r="1"/><circle cx="15" cy="7.5" r="1"/>',
    words: '<path d="M4 6h10M4 10h7M4 14h10M4 18h6"/><path d="M17 8v10M15 10l2-2 2 2"/>',
    growth: '<path d="M3 20h18M5 16l4-4 3 3 7-7"/><path d="M15 8h4v4"/>',
    crop2: '<path d="M6 2v14a2 2 0 0 0 2 2h14M18 22V8a2 2 0 0 0-2-2H2"/>',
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
    edit: '<path d="M4 20h4L19 9l-4-4L4 16v4zM13.5 6.5l4 4"/>',
    sign: '<path d="M3 17c3-4 5-9 7-9s-1 9 2 9 3-4 5-4 2 3 4 3M3 21h18"/>',
    form: '<rect x="4" y="3" width="16" height="18" rx="2"/><path d="M8 8h8M8 12h8M8 16h4"/>',
    header: '<rect x="4" y="3" width="16" height="18" rx="2"/><path d="M4 7h16M4 17h16"/>',
    grid: '<rect x="4" y="4" width="7" height="7" rx="1"/><rect x="13" y="4" width="7" height="7" rx="1"/><rect x="4" y="13" width="7" height="7" rx="1"/><rect x="13" y="13" width="7" height="7" rx="1"/>',
    mix: '<path d="M4 6h5l6 12h5M4 18h5l2-4M15 6h5M18 3l3 3-3 3M18 15l3 3-3 3"/>',
    ocr: '<path d="M4 8V5a1 1 0 0 1 1-1h3M16 4h3a1 1 0 0 1 1 1v3M20 16v3a1 1 0 0 1-1 1h-3M8 20H5a1 1 0 0 1-1-1v-3M8 9h8M8 12h8M8 15h5"/>',
    contrast: '<circle cx="12" cy="12" r="8"/><path d="M12 4v16a8 8 0 0 0 0-16z" fill="currentColor"/>',
    layers: '<path d="m12 3 9 5-9 5-9-5 9-5zM3 13l9 5 9-5"/>',
    wrench: '<path d="M14.5 5.5a4 4 0 0 0 5 5L11 19a2.1 2.1 0 0 1-3-3z"/>',
    crop: '<path d="M6 2v14a2 2 0 0 0 2 2h14M2 6h14a2 2 0 0 1 2 2v14"/>',
    nup: '<rect x="3" y="4" width="18" height="16" rx="2"/><path d="M12 4v16"/>',
    half: '<path d="M14 3H7a2 2 0 0 0-2 2v14a2 2 0 0 0 2 2h10a2 2 0 0 0 2-2V8zM12 2v20" stroke-dasharray="0"/>',
    word: '<path d="M14 3H7a2 2 0 0 0-2 2v14a2 2 0 0 0 2 2h10a2 2 0 0 0 2-2V8z"/><path d="m8 11 1.5 6 2.5-5 2.5 5 1.5-6"/>',
    sheet: '<rect x="4" y="3" width="16" height="18" rx="2"/><path d="M4 9h16M4 15h16M10 3v18"/>',
    slides: '<rect x="3" y="4" width="18" height="12" rx="2"/><path d="M12 16v4M8 20h8"/>',
    images: '<rect x="6" y="3" width="15" height="13" rx="2"/><path d="M3 7v12a2 2 0 0 0 2 2h12M10 9.5a1.5 1.5 0 1 0 0-.01M21 13l-4-4-6 6"/>',
    code: '<path d="m8 8-4 4 4 4M16 8l4 4-4 4M14 5l-4 14"/>',
    scan: '<path d="M4 8V5a1 1 0 0 1 1-1h3M16 4h3a1 1 0 0 1 1 1v3M20 16v3a1 1 0 0 1-1 1h-3M8 20H5a1 1 0 0 1-1-1v-3M3 12h18"/>',
    tag: '<path d="M3 12V4a1 1 0 0 1 1-1h8l9 9-9 9z"/><circle cx="7.5" cy="7.5" r="1.5"/>',
    count: '<path d="M4 6h16M4 12h10M4 18h7"/><path d="M17 14v6M14 17h6"/>',
    case: '<path d="M3 18 7 6l4 12M4.5 14h5M15 11.5a2.5 2.5 0 1 1 0 5 2.5 2.5 0 0 1 0-5zM17.5 11v7"/>',
    search: '<circle cx="11" cy="11" r="6"/><path d="m20 20-4.5-4.5"/>',
    braces: '<path d="M8 4H7a2 2 0 0 0-2 2v3a2 2 0 0 1-2 2 2 2 0 0 1 2 2v3a2 2 0 0 0 2 2h1M16 4h1a2 2 0 0 1 2 2v3a2 2 0 0 0 2 2 2 2 0 0 0-2 2v3a2 2 0 0 1-2 2h-1"/>',
    binary: '<rect x="4" y="4" width="5" height="7" rx="2"/><path d="M15 4h2v7M15 11h4M7 13v7M5 20h4"/><rect x="15" y="13" width="5" height="7" rx="2"/>',
    link: '<path d="M10 14a4 4 0 0 0 5.7 0l3-3a4 4 0 0 0-5.7-5.7l-1 1M14 10a4 4 0 0 0-5.7 0l-3 3a4 4 0 0 0 5.7 5.7l1-1"/>',
    hash: '<path d="M5 9h14M5 15h14M10 4 8 20M16 4l-2 16"/>',
    key: '<circle cx="8" cy="15" r="4"/><path d="m11 12 9-9M17 6l3 3M15 8l2 2"/>',
    token: '<rect x="3" y="7" width="18" height="10" rx="2"/><path d="M7 12h.01M12 12h.01M17 12h.01"/>',
    clock: '<circle cx="12" cy="12" r="8.5"/><path d="M12 7v5l3 2"/>',
    qr: '<rect x="4" y="4" width="6" height="6" rx="1"/><rect x="14" y="4" width="6" height="6" rx="1"/><rect x="4" y="14" width="6" height="6" rx="1"/><path d="M14 14h2v2h-2zM18 14h2M14 18h2M18 18h2v2"/>',
    barcode: '<path d="M4 5v14M7 5v14M10 5v14M13 5v14M15 5v14M18 5v14M20 5v14"/>',
    zip: '<path d="M14 3H7a2 2 0 0 0-2 2v14a2 2 0 0 0 2 2h10a2 2 0 0 0 2-2V8z"/><path d="M11 3v2h2v2h-2v2h2v2h-2v3h2"/>',
    unzip: '<path d="M4 8h16v11a2 2 0 0 1-2 2H6a2 2 0 0 1-2-2zM3 4h18v4H3zM12 11v6M9 14l3 3 3-3"/>',
    list: '<path d="M9 6h11M9 12h11M9 18h11M4.5 6h.01M4.5 12h.01M4.5 18h.01"/>',
    rupee: '<path d="M7 4h10M7 8h10M9 4c4 0 6 1.5 6 4.5S13 13 9 13l7 7"/>',
    bank: '<path d="m3 9 9-5 9 5M5 10v8M9.5 10v8M14.5 10v8M19 10v8M3 20h18"/>',
    calendar: '<rect x="4" y="5" width="16" height="15" rx="2"/><path d="M4 10h16M9 3v4M15 3v4"/>',
    percent: '<path d="M19 5 5 19"/><circle cx="7" cy="7" r="2.5"/><circle cx="17" cy="17" r="2.5"/>',
    ruler: '<path d="m3 17 14-14 4 4L7 21zM7 13l2 2M10 10l2 2M13 7l2 2"/>',
    compare: '<rect x="3" y="4" width="8" height="16" rx="1.5"/><rect x="13" y="4" width="8" height="16" rx="1.5"/><path d="M6 9h2M6 13h2M16 9h2M16 13h2" />',
    redact: '<path d="M14 3H7a2 2 0 0 0-2 2v14a2 2 0 0 0 2 2h10a2 2 0 0 0 2-2V8z"/><path d="M14 3v5h5"/><rect x="8" y="11" width="8" height="3" fill="currentColor"/><path d="M8 17h5"/>',
    vault: '<rect x="3" y="10" width="18" height="11" rx="2"/><path d="M7 10V7a5 5 0 0 1 10 0v3"/><circle cx="12" cy="15" r="1.6"/><path d="M12 16.6V18.5"/>',
    seal: '<path d="M3 17c2-3 4-7 6-7s-1 7 2 7 2-3 4-3"/><path d="m14 6 2 2 4-4"/><path d="M3 21h18"/>',
    gauge: '<path d="M4 18a8 8 0 1 1 16 0"/><path d="m12 18 4-6"/><circle cx="12" cy="18" r="1"/>',
    otp: '<rect x="3" y="6" width="18" height="12" rx="2"/><path d="M7 12h.01M10.5 12h.01M14 12h.01M17.5 12h.01"/>',
    eyeoff: '<path d="M3 3l18 18M10.6 6.1A9.8 9.8 0 0 1 12 6c5 0 9 6 9 6a16 16 0 0 1-2.6 3.2M6.6 6.6C4.4 8.1 3 12 3 12s4 6 9 6c1.6 0 3-.4 4.3-1.1"/><path d="M9.9 9.9a3 3 0 0 0 4.2 4.2"/>',
    b64: '<rect x="3" y="4" width="18" height="16" rx="2"/><path d="m3 16 5-5 4 4 3-3 6 6"/><path d="M15 8h.01"/>',
    svg: '<path d="M4 20 20 4"/><circle cx="5" cy="19" r="2"/><circle cx="19" cy="5" r="2"/><path d="M5 17c0-7 4-12 12-12"/>',
    speaker: '<path d="M4 9v6h4l5 4V5L8 9z"/><path d="M16.5 8.5a5 5 0 0 1 0 7M19 6a8.5 8.5 0 0 1 0 12"/>',
    book: '<path d="M12 6c-2-1.5-5-2-8-1.5v14c3-.5 6 0 8 1.5 2-1.5 5-2 8-1.5v-14c-3-.5-6 0-8 1.5zM12 6v14"/>',
    blur: '<rect x="3" y="3" width="18" height="18" rx="2"/><path d="M8 8h2v2H8zM14 8h2v2h-2zM11 11h2v2h-2zM8 14h2v2H8zM14 14h2v2h-2z"/>',
    tax: '<path d="M6 3h12v18l-2-1.5L14 21l-2-1.5L10 21l-2-1.5L6 21z"/><path d="M9 8h6M9 11.5h6M10 15l4-4"/>',
    piggy: '<path d="M5 11a7 6 0 0 1 12-3l3-1-1 4a6 6 0 0 1-2 6v3h-3v-2h-4v2H7v-3a6 6 0 0 1-2-6z"/><path d="M10 8h3"/>',
    receipt: '<path d="M6 2h12v20l-3-2-3 2-3-2-3 2z"/><path d="M9 7h6M9 11h6M9 15h4"/>',
    collage: '<rect x="3" y="3" width="18" height="18" rx="2"/><path d="M12 3v18M3 12h9"/>',
    favicon: '<rect x="3" y="3" width="18" height="18" rx="4"/><path d="M12 7.5l1.3 2.8 3 .3-2.3 2 .7 3-2.7-1.6-2.7 1.6.7-3-2.3-2 3-.3z"/>',
    drops: '<circle cx="7" cy="8" r="3.5"/><circle cx="17" cy="8" r="3.5"/><circle cx="12" cy="16.5" r="3.5"/>',
    record: '<rect x="2" y="4" width="20" height="13" rx="2"/><circle cx="12" cy="10.5" r="2.5"/><path d="M8 21h8"/>',
    keyboard: '<rect x="2" y="6" width="20" height="12" rx="2"/><path d="M6 10h.01M10 10h.01M14 10h.01M18 10h.01M7 14h10"/>',
    star: '<path d="m12 3 2.7 5.6 6.1.9-4.4 4.3 1 6.1L12 17l-5.4 2.9 1-6.1-4.4-4.3 6.1-.9z"/>',
    shield: '<path d="M12 3 5 6v5c0 4.5 3 8.3 7 10 4-1.7 7-5.5 7-10V6z"/><path d="m9 12 2 2 4-4"/>',
    blank: '<path d="M14 3H7a2 2 0 0 0-2 2v14a2 2 0 0 0 2 2h10a2 2 0 0 0 2-2V8z"/><path d="M14 3v5h5M9.5 12.5l5 5M14.5 12.5l-5 5"/>',
    logo: '<path d="M14 3H7a2 2 0 0 0-2 2v14a2 2 0 0 0 2 2h10a2 2 0 0 0 2-2V8z"/><path d="M14 3v5h5M12 10.5l3.5 6h-7z"/>',
    tiff: '<rect x="5" y="3" width="14" height="18" rx="2"/><path d="M8 3v18M16 3v18M5 9h14M5 15h14" opacity=".55"/>',
  };
  const GROUP_COLOR = {
    "Edit & Sign": "var(--g-edit)", Organize: "var(--g-organize)", Optimize: "var(--g-optimize)",
    "Page Layout": "var(--g-layout)", "Convert to PDF": "var(--g-convert)",
    "Convert from PDF": "var(--g-convert2)", Security: "var(--g-security)", Images: "var(--g-images)",
    Text: "var(--g-text)", Developer: "var(--g-dev)", "QR & Barcode": "var(--g-qr)", Files: "var(--g-files)", Calculators: "var(--g-calc)", Encryption: "var(--g-crypto)",
  };
  // Top-level sections: the PDF groups are shown together under "PDF".
  const PDF_GROUPS = new Set(["Edit & Sign", "Organize", "Optimize", "Page Layout", "Convert from PDF", "Convert to PDF", "Security"]);
  const section = (g) => (PDF_GROUPS.has(g) ? "PDF" : g);
  const allGroups = () => [...new Set(CONFIG.tools.map((t) => t.group))];
  const sections = () => [...new Set(allGroups().map(section))];
  const icon = (t) => `<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round">${ICONS[t.icon] || ICONS.doc}</svg>`;
  const $ = (sel, root = document) => root.querySelector(sel);
  const esc = (s) => String(s).replace(/[&<>"']/g, (c) => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" }[c]));
  const fmtSize = (b) => b < 1024 ? `${b} B` : b < 1048576 ? `${(b / 1024).toFixed(0)} KB` : `${(b / 1048576).toFixed(1)} MB`;

  const V = document.querySelector('meta[name="asset-version"]')?.content || "";
  // Favourites and recently used tools live in this browser only.
  const store = {
    get(k) { try { return JSON.parse(localStorage.getItem(k) || "[]").filter((x) => typeof x === "string"); } catch { return []; } },
    set(k, v) { try { localStorage.setItem(k, JSON.stringify(v)); } catch { /* storage blocked */ } },
  };
  const isFav = (id) => store.get("fav").includes(id);
  function toggleFav(id) {
    const f = store.get("fav");
    store.set("fav", f.includes(id) ? f.filter((x) => x !== id) : [id, ...f].slice(0, 24));
    return !f.includes(id);
  }
  // Consent: "all" also keeps the recently used list; "essential" keeps only settings the visitor sets on purpose.
  const consent = () => { try { return localStorage.getItem("consent"); } catch { return null; } };
  function setConsent(v) {
    try {
      if (v === "clear") { localStorage.clear(); }
      else {
        localStorage.setItem("consent", v);
        if (v !== "all") localStorage.removeItem("recent");
      }
    } catch { /* storage blocked */ }
    $(".consent").hidden = true;
  }
  const addRecent = (id) => { if (consent() === "all") store.set("recent", [id, ...store.get("recent").filter((x) => x !== id)].slice(0, 8)); };
  const STAR = '<svg viewBox="0 0 24 24" width="18" height="18" stroke="currentColor" stroke-width="1.8" stroke-linejoin="round"><path d="m12 3 2.7 5.6 6.1.9-4.4 4.3 1 6.1L12 17l-5.4 2.9 1-6.1-4.4-4.3 6.1-.9z"/></svg>';
  let CONFIG = null;
  let activeGroup = "All";
  const app = $("#app");
  $("#year").textContent = new Date().getFullYear();

  async function boot() {
    try {
      const res = await fetch(`/api/config?v=${V}`);
      CONFIG = await res.json();
    } catch {
      app.innerHTML = '<p class="error">Could not reach the server. Please refresh.</p>';
      return;
    }
    $("#topnav").innerHTML = sections().map((g) => `<a href="#/?g=${encodeURIComponent(g)}" data-s="${esc(g)}">${esc(g)}</a>`).join("");
    const themeBtn = $(".theme-btn");
    const syncTheme = () => {
      const dark = document.documentElement.dataset.theme === "dark";
      themeBtn.setAttribute("aria-label", dark ? "Switch to light theme" : "Switch to dark theme");
      document.querySelector('meta[name="theme-color"]').content = dark ? "#0f141a" : "#0d3582";
    };
    themeBtn.addEventListener("click", () => {
      const next = document.documentElement.dataset.theme === "dark" ? "light" : "dark";
      document.documentElement.dataset.theme = next;
      try { localStorage.setItem("theme", next); } catch { /* ignore */ }
      syncTheme();
    });
    syncTheme();
    const menuBtn = $(".menu-btn");
    const nav = $("#topnav");
    menuBtn.addEventListener("click", () => {
      const open = nav.classList.toggle("open");
      menuBtn.setAttribute("aria-expanded", open);
    });
    nav.addEventListener("click", () => { nav.classList.remove("open"); menuBtn.setAttribute("aria-expanded", "false"); });
    document.addEventListener("keydown", (e) => {
      const s = $(".tool-search");
      if (e.key === "/" && s && document.activeElement !== s && !/^(INPUT|TEXTAREA|SELECT)$/.test(document.activeElement?.tagName)) {
        e.preventDefault();
        s.focus();
      }
    });
    const banner = $(".consent");
    banner.hidden = !!consent();
    banner.addEventListener("click", (e) => {
      const b = e.target.closest("[data-consent]");
      if (!b) return;
      setConsent(b.dataset.consent);
      if (location.hash.startsWith("#/cookies")) route();
      else if (!location.hash.startsWith("#/tool/") && !/^#\/(privacy|terms|licenses)/.test(location.hash)) drawGrid();
    });
    window.addEventListener("hashchange", route);
    route();
  }

  // Page previews hold a pdf.js document open; release it when the user leaves the tool.
  let previewStops = [];
  const stopPreviews = () => { previewStops.forEach((f) => { try { f(); } catch { /* ignore */ } }); previewStops = []; };
  let previewMod = null;
  const preview = () => (previewMod ||= import(`/ui/preview.mjs?v=${V}`));
  const isPdf = (f) => /\.pdf$/i.test(f.name || "") || f.type === "application/pdf";

  function route() {
    stopPreviews();
    const hash = location.hash.replace(/^#/, "") || "/";
    const [path, query] = hash.split("?");
    const m = path.match(/^\/tool\/([\w-]+)/);
    const tool = m && CONFIG.tools.find((t) => t.id === m[1]);
    if (tool) return renderTool(tool);
    const legal = path.match(/^\/(privacy|terms|cookies|licenses)$/);
    if (legal) return renderLegal(legal[1]);
    const g = new URLSearchParams(query || "").get("g");
    if (g) activeGroup = sections().includes(g) ? g : section(g);
    renderHome();
  }

  // ---------------------------------------------------------------- legal pages
  async function renderLegal(page) {
    const m = await import(`/ui/legal.mjs?v=${V}`);
    document.title = `${m.PAGES[page]} | ${CONFIG.app_name}`;
    m.render(page, CONFIG, app, (v) => { setConsent(v); if (v === "clear") $(".consent").hidden = false; });
    window.scrollTo(0, 0);
    app.focus({ preventScroll: true });
  }

  // ---------------------------------------------------------------- home
  function renderHome() {
    document.title = `${CONFIG.app_name}: PDF, image, text and everyday tools by Anysol Technologies`;
    app.replaceChildren($("#tpl-home").content.cloneNode(true));
    const groups = ["All", ...sections()];
    $(".tool-count", app).textContent = CONFIG.tools.length;
    const count = (g) => g === "All" ? CONFIG.tools.length : CONFIG.tools.filter((t) => section(t.group) === g).length;
    const search = $(".tool-search", app);
    search.placeholder = `Search ${CONFIG.tools.length} tools`;
    search.addEventListener("input", drawGrid);
    const filters = $(".filters", app);
    filters.innerHTML = groups.map((g) => `<button class="chip" role="tab" aria-selected="${g === activeGroup}" data-g="${esc(g)}">${esc(g)}<span class="chip-n">${count(g)}</span></button>`).join("");
    filters.addEventListener("click", (e) => {
      const b = e.target.closest(".chip");
      if (!b) return;
      activeGroup = b.dataset.g;
      filters.querySelectorAll(".chip").forEach((c) => c.setAttribute("aria-selected", c === b));
      markNav();
      drawGrid();
    });
    drawGrid();
    window.scrollTo(0, 0);
  }

  function markNav() {
    document.querySelectorAll("#topnav a").forEach((a) => a.classList.toggle("active", a.dataset.s === activeGroup));
  }

  function drawGrid() {
    markNav();
    const color = (t) => GROUP_COLOR[t.group] || "var(--brand)";
    const tile = (t) => `
      <div class="tile-wrap">
        <a class="tile" href="#/tool/${t.id}" style="--c:${color(t)}">
          <span class="tool-icon" style="--c:${color(t)}">${icon(t)}</span>
          <h3>${esc(t.name)}${t.ui === "app" ? ' <span class="tile-tag" title="Runs in your browser: files are not uploaded">In browser</span>' : ""}</h3>
          <p>${esc(t.desc)}</p>
        </a>
        <button type="button" class="fav-btn" data-id="${t.id}" aria-pressed="${isFav(t.id)}" aria-label="${isFav(t.id) ? "Remove from" : "Add to"} favourites: ${esc(t.name)}" title="${isFav(t.id) ? "Remove from favourites" : "Add to favourites"}">${STAR}</button>
      </div>`;
    const q = ($(".tool-search", app)?.value || "").trim().toLowerCase();
    const words = q.split(/\s+/).filter(Boolean);
    const match = (t) => !words.length || words.every((w) => `${t.name} ${t.desc} ${t.group} ${t.id.replace(/-/g, " ")}`.toLowerCase().includes(w));
    const groups = (activeGroup === "All" || q ? allGroups() : allGroups().filter((g) => section(g) === activeGroup))
      .filter((g) => CONFIG.tools.some((t) => t.group === g && match(t)));
    const titled = groups.length > 1 || activeGroup === "All";
    const byId = (ids) => ids.map((id) => CONFIG.tools.find((t) => t.id === id)).filter(Boolean);
    const personal = [];
    if (!q && activeGroup === "All") {
      const fav = byId(store.get("fav"));
      const recent = byId(store.get("recent")).filter((t) => !fav.includes(t)).slice(0, 4);
      if (fav.length) personal.push(["Favourites", "var(--accent)", fav]);
      if (recent.length) personal.push(["Recently used", "var(--ink-2)", recent]);
    }
    const section_ = (title, col, list) => `
      <section class="group${title === "Favourites" || title === "Recently used" ? " personal" : ""}">
        ${titled ? `<h2 class="group-title"><span style="background:${col}"></span>${esc(title)}<small>${list.length}</small></h2>` : ""}
        <div class="grid">${list.map(tile).join("")}</div>
      </section>`;
    $(".grid-host", app).innerHTML = groups.length
      ? personal.map(([t, c, l]) => section_(t, c, l)).join("") +
        groups.map((g) => section_(g, GROUP_COLOR[g] || "var(--brand)", CONFIG.tools.filter((t) => t.group === g && match(t)))).join("")
      : `<p class="no-results">No tools match "${esc(q)}". Try fewer words.</p>`;
  }

  // Star buttons on the tiles (one listener for the whole page).
  app.addEventListener("click", (e) => {
    const b = e.target.closest(".grid-host .fav-btn");
    if (!b) return;
    e.preventDefault();
    toggleFav(b.dataset.id);
    const y = window.scrollY;
    drawGrid();
    window.scrollTo(0, y);
    app.querySelector(`.fav-btn[data-id="${b.dataset.id}"]`)?.focus({ preventScroll: true });
  });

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
    addRecent(tool.id);
    const favBtn = $(".fav-btn", root);
    const syncFav = () => {
      const on = isFav(tool.id);
      favBtn.setAttribute("aria-pressed", on);
      favBtn.title = on ? "Remove from favourites" : "Add to favourites";
      favBtn.setAttribute("aria-label", favBtn.title);
    };
    favBtn.addEventListener("click", () => { toggleFav(tool.id); syncFav(); });
    syncFav();
    $(".tool-desc", root).textContent = tool.desc;

    const stages = ["pick", "config", "custom", "work", "done"];
    const isCustom = tool.ui === "editor" || tool.ui === "organizer";
    const backStage = isCustom ? "custom" : "config";
    let mod = null;
    const show = (s) => stages.forEach((n) => ($(`.stage-${n}`, root).hidden = n !== s));

    let files = [];
    let resultUrl = null;
    const noFiles = tool.accept.length === 0;
    const anyFile = tool.accept.includes("*");
    if (noFiles) $(".config", root).classList.add("nofile");
    // Browser apps draw their own page and never talk to the server.
    if (tool.ui === "app") {
      show("custom");
      import(`/ui/apps/${tool.mode}.mjs?v=${V}`).then((m) => {
        const inst = m.mount({ host: $(".custom-host", root), tool });
        previewStops.push(() => inst?.destroy?.());
      }).catch((err) => { console.error(err); $(".custom-error", root).textContent = "This tool couldn't load. Refresh the page and try again."; $(".custom-error", root).hidden = false; });
      return;
    }
    const input = $(".file-input", root);
    input.accept = anyFile ? "" : tool.accept.join(",");
    input.multiple = !!tool.multiple;
    $(".drop-title", root).textContent = tool.multiple ? "Choose files" : "Choose a file";
    $(".drop-sub", root).textContent = tool.multiple ? "or drop them here" : "or drop it here";
    $(".drop-accept", root).textContent = `${anyFile ? "Any file type" : tool.accept.map((a) => a.slice(1).toUpperCase()).join(", ")} · up to ${CONFIG.max_upload_mb} MB`;
    const help = $(".drop-help", root);
    help.textContent = tool.help || "";
    help.hidden = !tool.help;
    $(".sort-hint", root).hidden = !tool.sortable;
    $(".add-more", root).hidden = !tool.multiple;
    $(".run", root).textContent = tool.cta || "Process";

    const okType = (f) => anyFile || tool.accept.includes("." + f.name.split(".").pop().toLowerCase());

    function addFiles(list) {
      const incoming = [...list];
      const bad = incoming.filter((f) => !okType(f));
      const good = incoming.filter(okType);
      if (!good.length) {
        alertMsg(bad.length ? `That file type isn't supported here. Use ${tool.accept.join(", ")}.` : "");
        return;
      }
      files = tool.multiple ? files.concat(good).slice(0, CONFIG.max_files) : [good[0]];
      alertMsg(bad.length ? `${bad.length} file(s) were skipped because the type isn't supported.` : "");
      if (isCustom) {
        show("custom");
        return mountCustom();
      }
      drawFiles();
      $(".result-panel", root).hidden = true;
      show("config");
      if (tool.ui === "form") loadFormFields();
      if (tool.ui === "metadata") loadMetadata();
    }

    async function mountCustom() {
      const ctx = {
        tool, host: $(".custom-host", root),
        get files() { return files; },
        set files(v) { files = v; },
        pickMore: () => input.click(),
        submit: (extra) => submit(extra),
        error: alertMsg,
      };
      try {
        if (!mod) {
          const m = await import(`/ui/${tool.ui}.mjs?v=${V}`);
          mod = await m.mount(ctx);
        } else {
          mod.setFiles(files);
        }
      } catch (err) {
        console.error(err);
        alertMsg("This file couldn't be opened. It may be damaged or password protected.");
      }
    }

    async function inspect(what) {
      const fd = new FormData();
      fd.append("file", files[0], files[0].name);
      const res = await fetch(`/api/inspect/${what}`, { method: "POST", body: fd });
      const j = await res.json();
      if (!res.ok) throw new Error(j.error || "Couldn't read this file.");
      return j;
    }

    let formFields = [];
    async function loadFormFields() {
      const host = $(".fields-host", root);
      host.hidden = false;
      host.innerHTML = '<p class="muted">Reading form fields…</p>';
      try {
        formFields = (await inspect("form-fields")).fields;
      } catch (err) {
        formFields = [];
        host.innerHTML = "";
        return alertMsg(err.message);
      }
      if (!formFields.length) {
        host.innerHTML = '<p class="error">This PDF has no fillable fields. Use <a href="#/tool/edit">Edit PDF</a> to type on it instead.</p>';
        return;
      }
      host.innerHTML = `<h2>Form fields</h2><div class="form-fields">${formFields.map((f, i) => {
        const id = `ff-${i}`;
        const lab = `<label for="${id}">${esc(f.label)}</label>`;
        if (f.type === "checkbox") return `<div class="field check"><input type="checkbox" id="${id}" ${f.value && f.value !== "Off" ? "checked" : ""}>${lab}</div>`;
        if (f.type === "select" || f.type === "radio") return `<div class="field">${lab}<select id="${id}"><option value=""></option>${(f.options || []).map((o) => `<option ${o === f.value ? "selected" : ""}>${esc(o)}</option>`).join("")}</select></div>`;
        if (f.type === "textarea") return `<div class="field">${lab}<textarea id="${id}" rows="3">${esc(f.value)}</textarea></div>`;
        return `<div class="field">${lab}<input id="${id}" type="text" value="${esc(f.value)}"></div>`;
      }).join("")}</div>`;
    }
    function formValues() {
      const out = {};
      formFields.forEach((f, i) => {
        const el = root.querySelector(`#ff-${i}`);
        if (!el) return;
        out[f.name] = f.type === "checkbox" ? (el.checked ? f.on : "Off") : el.value;
      });
      return out;
    }

    async function loadMetadata() {
      try {
        const md = await inspect("metadata");
        tool.options.forEach((o) => { if (o.name in md && form.elements[o.name]) form.elements[o.name].value = md[o.name]; });
      } catch (err) {
        alertMsg(err.message);
      }
    }

    function alertMsg(text) {
      const el = $(isCustom ? ".custom-error" : ".options-panel .error", root);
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
        const pdfFile = isPdf(f);
        li.innerHTML = `
          <span class="file-thumb${pdfFile ? " pdf" : ""}">${isImg ? `<img alt="" src="${URL.createObjectURL(f)}">` : esc(ext)}</span>
          <span class="file-info"><div class="file-name" title="${esc(f.name)}">${esc(f.name)}</div><div class="file-size">${fmtSize(f.size)}</div></span>
          ${tool.sortable ? `<button type="button" class="icon-btn up" aria-label="Move up" ${i === 0 ? "disabled" : ""}>↑</button><button type="button" class="icon-btn down" aria-label="Move down" ${i === files.length - 1 ? "disabled" : ""}>↓</button>` : ""}
          <button type="button" class="icon-btn remove" aria-label="Remove ${esc(f.name)}">✕</button>`;
        li.querySelector(".remove").onclick = () => {
          files.splice(i, 1);
          if (files.length) return drawFiles();
          $(".fields-host", root).hidden = true;
          show("pick");
        };
        if (tool.sortable) {
          li.querySelector(".up").onclick = () => move(i, i - 1);
          li.querySelector(".down").onclick = () => move(i, i + 1);
          li.addEventListener("dragstart", (e) => { dragIdx = i; li.classList.add("dragging"); e.dataTransfer.effectAllowed = "move"; e.dataTransfer.setData("text/plain", String(i)); });
          li.addEventListener("dragend", () => { li.classList.remove("dragging"); dragIdx = null; });
          li.addEventListener("dragover", (e) => { if (dragIdx !== null) { e.preventDefault(); li.classList.add("drop-target"); } });
          li.addEventListener("dragleave", () => li.classList.remove("drop-target"));
          li.addEventListener("drop", (e) => { if (dragIdx !== null) { e.preventDefault(); e.stopPropagation(); move(dragIdx, i); } });
        }
        if (pdfFile && f.size < 150e6) {
          preview().then((m) => m.thumbnail(f)).then(({ url, pages }) => {
            if (!li.isConnected) return;
            if (url) li.querySelector(".file-thumb").innerHTML = `<img alt="" src="${url}">`;
            if (pages) li.querySelector(".file-size").textContent = `${fmtSize(f.size)} · ${pages} page${pages === 1 ? "" : "s"}`;
          }).catch(() => {});
          li.classList.add("previewable");
          li.title = "Click to preview pages";
          li.addEventListener("click", (e) => { if (!e.target.closest("button")) showPreview(f); });
        }
        listEl.appendChild(li);
      });
      const shown = files.includes(previewing) ? previewing : files.find((f) => isPdf(f) && f.size < 150e6);
      if (shown !== previewing || !shown) showPreview(shown || null);
    }

    // Page preview of the selected PDF, under the options.
    let previewing = null;
    let stopStrip = null;
    async function showPreview(f) {
      const panel = $(".preview-panel", root);
      if (stopStrip) { stopStrip(); stopStrip = null; }
      previewing = f;
      listEl.querySelectorAll(".file-item").forEach((li, i) => li.classList.toggle("previewing", files[i] === f && files.length > 1));
      panel.hidden = !f;
      if (!f) return;
      $(".preview-name", root).textContent = files.length > 1 ? f.name : "";
      const m = await preview();
      if (previewing !== f) return;
      const stop = await m.pageStrip(f, $(".preview-host", root));
      if (previewing !== f) return stop();
      stopStrip = stop;
      previewStops.push(stop);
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
      } else if (o.type === "textarea") {
        ctl = `<textarea id="${id}" name="${o.name}" rows="8" spellcheck="false">${esc(o.default)}</textarea>`;
      } else {
        const t = ["number", "password", "color", "date"].includes(o.type) ? o.type : "text";
        ctl = `<input id="${id}" name="${o.name}" type="${t}" value="${esc(o.default)}" ${t === "password" ? 'autocomplete="new-password"' : ""} ${t === "number" ? 'step="any"' : ""}>`;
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
      submit(tool.ui === "form" ? { fields: JSON.stringify(formValues()) } : {});
    });

    function submit(extra = {}) {
      if (!noFiles && !files.length) return show("pick");
      alertMsg("");
      const total = files.reduce((a, f) => a + f.size, 0);
      if (total > CONFIG.max_upload_mb * 1048576) return alertMsg(`Files add up to ${fmtSize(total)}; the limit is ${CONFIG.max_upload_mb} MB.`);
      const fd = new FormData();
      if (!noFiles) files.forEach((f) => fd.append("files", f, f.name));
      tool.options.forEach((o) => {
        const field = optsEl.querySelector(`[data-name="${o.name}"]`);
        if (field && !field.hidden) fd.append(o.name, form.elements[o.name].value);
      });
      Object.entries(extra).forEach(([k, v]) => fd.append(k, v));
      upload(fd);
    }

    function upload(fd) {
      if (tool.inline) return runInline(fd);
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
      xhr.onerror = () => { show(backStage); alertMsg("Network error. Check your connection and try again."); };
      xhr.onload = async () => {
        if (xhr.status !== 200) {
          let msg = "Something went wrong.";
          try { const j = JSON.parse(await xhr.response.text()); msg = j.error || j.detail || msg; } catch { /* keep default */ }
          show(backStage);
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
        showResultPreview(xhr.response, name);
        show("done");
        a.click();
      };
      xhr.send(fd);
    }

    // Tools whose result is shown on the page (text, diffs, QR codes): stay on the form so it can be tweaked and run again.
    const runBtn = $(".run", root);
    const panel = $(".result-panel", root);
    let resultText = "";
    async function runInline(fd) {
      runBtn.disabled = true;
      runBtn.textContent = "Working…";
      try {
        const res = await fetch(`/api/tools/${tool.id}`, { method: "POST", body: fd });
        const blob = await res.blob();
        if (!res.ok) {
          let msg = "Something went wrong.";
          try { msg = JSON.parse(await blob.text()).error || msg; } catch { /* keep default */ }
          panel.hidden = true;
          return alertMsg(msg);
        }
        const cd = res.headers.get("Content-Disposition") || "";
        const m = cd.match(/filename\*=UTF-8''([^;]+)/i) || cd.match(/filename="?([^";]+)"?/i);
        const name = m ? decodeURIComponent(m[1]) : "result";
        if (resultUrl) URL.revokeObjectURL(resultUrl);
        resultUrl = URL.createObjectURL(blob);
        const dl = $(".result-download", root);
        dl.href = resultUrl;
        dl.download = name;
        dl.textContent = `Download ${name.split(".").pop().toUpperCase()}`;
        const pre = $(".result-text", root);
        const media = $(".result-media", root);
        const type = blob.type || "";
        const isImage = type.startsWith("image/");
        const isText = !isImage && /^(text\/|application\/(json|xml))/.test(type);
        resultText = isText ? await blob.text() : "";
        pre.hidden = !isText;
        media.hidden = !isImage;
        $(".copy", root).hidden = !isText;
        if (isImage) $("img", media).src = resultUrl;
        if (isText) {
          const shown = resultText.length > 300000 ? resultText.slice(0, 300000) + "\n… (download for the full result)" : resultText;
          if (tool.inline === "diff") {
            pre.innerHTML = shown.split("\n").map((l) => l.startsWith("+ ") ? `<span class="add">${esc(l)}</span>` : l.startsWith("- ") ? `<span class="del">${esc(l)}</span>` : esc(l) + "\n").join("");
          } else pre.textContent = shown;
        }
        if (!isText && !isImage) dl.click();
        panel.hidden = false;
        panel.scrollIntoView({ behavior: "smooth", block: "nearest" });
      } catch {
        alertMsg("Network error. Check your connection and try again.");
      } finally {
        runBtn.disabled = false;
        runBtn.textContent = tool.cta || "Process";
      }
    }
    $(".copy", root).addEventListener("click", async (e) => {
      try {
        await navigator.clipboard.writeText(resultText);
        e.target.textContent = "Copied";
      } catch {
        e.target.textContent = "Select and copy";
      }
      setTimeout(() => { e.target.textContent = "Copy"; }, 1600);
    });

    let stopResult = null;
    async function showResultPreview(blob, name) {
      const host = $(".done-preview", root);
      if (stopResult) { stopResult(); stopResult = null; }
      host.innerHTML = "";
      host.hidden = true;
      if (/\.pdf$/i.test(name)) {
        host.hidden = false;
        const m = await preview();
        stopResult = await m.pageStrip(blob, host, { max: 60, width: 120 });
        previewStops.push(stopResult);
      } else if (/\.(png|jpe?g|webp|gif|svg)$/i.test(name) && blob.size < 30e6) {
        host.hidden = false;
        host.innerHTML = `<img class="done-img" alt="Result preview" src="${resultUrl}">`;
      }
    }

    $(".again", root).addEventListener("click", () => {
      stopPreviews();
      stopStrip = stopResult = null;
      previewing = null;
      $(".preview-panel", root).hidden = true;
      $(".done-preview", root).hidden = true;
      files = [];
      if (mod && mod.destroy) mod.destroy();
      mod = null;
      $(".custom-host", root).innerHTML = "";
      $(".fields-host", root).hidden = true;
      if (resultUrl) URL.revokeObjectURL(resultUrl);
      resultUrl = null;
      panel.hidden = true;
      show(noFiles ? "config" : "pick");
    });

    show(noFiles ? "config" : "pick");
  }

  boot();
})();
