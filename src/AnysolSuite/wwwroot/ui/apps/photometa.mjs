// Photo Privacy: shows the hidden data in photos (camera, date, GPS location) and removes it.
// JPEG and PNG are cleaned losslessly by dropping metadata blocks; other formats are re-encoded.
const V = new URL(import.meta.url).searchParams.get("v") || "";
const K = await import(`/ui/kit.mjs?v=${V}`);

// ------------------------------------------------------------------ EXIF (TIFF structure) reader
const TAGS = { 0x010f: "Camera make", 0x0110: "Camera model", 0x0131: "Software", 0x0132: "Modified", 0x013b: "Artist", 0x8298: "Copyright",
  0x9003: "Taken", 0xa434: "Lens", 0x0112: "Orientation", 0xa420: "Image ID", 0xa431: "Camera serial number", 0x9010: "Time zone" };
function readTiff(b, base) {
  const out = {}, gps = {};
  if (b.length < base + 8) return { out, gps };
  const le = b[base] === 0x49;
  const dv = new DataView(b.buffer, b.byteOffset);
  const u16 = (o) => dv.getUint16(base + o, le), u32 = (o) => dv.getUint32(base + o, le);
  const SIZE = { 1: 1, 2: 1, 3: 2, 4: 4, 5: 8, 7: 1, 9: 4, 10: 8 };
  function value(e) {
    const type = u16(e + 2), count = u32(e + 4), size = (SIZE[type] || 1) * count;
    const at = size <= 4 ? e + 8 : u32(e + 8);
    if (base + at + size > b.length) return null;
    if (type === 2) return new TextDecoder().decode(b.subarray(base + at, base + at + count)).replace(/\0+$/, "").trim();
    if (type === 3) return u16(at);
    if (type === 4) return u32(at);
    if (type === 5) return Array.from({ length: count }, (_, i) => u32(at + i * 8) / (u32(at + i * 8 + 4) || 1));
    return null;
  }
  function ifd(off, into, depth = 0) {
    if (depth > 3 || base + off + 2 > b.length) return;
    const n = u16(off);
    for (let i = 0; i < n && i < 400; i++) {
      const e = off + 2 + i * 12;
      if (base + e + 12 > b.length) break;
      const tag = u16(e);
      if (into === gps) { gps[tag] = value(e); continue; }
      if (tag === 0x8769) ifd(u32(e + 8), out, depth + 1);
      else if (tag === 0x8825) ifd(u32(e + 8), gps, depth + 1);
      else if (TAGS[tag]) { const v = value(e); if (v !== null && v !== "") out[TAGS[tag]] = v; }
    }
  }
  try { ifd(u32(4), out); } catch { /* damaged metadata: show what was read */ }
  return { out, gps };
}
function location(gps) {
  const dms = (a) => Array.isArray(a) && a.length === 3 ? a[0] + a[1] / 60 + a[2] / 3600 : null;
  const lat = dms(gps[2]), lon = dms(gps[4]);
  if (lat === null || lon === null || (lat === 0 && lon === 0)) return null;
  return { lat: gps[1] === "S" ? -lat : lat, lon: gps[3] === "W" ? -lon : lon };
}

// ------------------------------------------------------------------ format-specific scan and clean
function scanJpeg(b) {
  const found = new Set(); let exif = null;
  for (let i = 2; i + 4 < b.length;) {
    if (b[i] !== 0xff) break;
    const m = b[i + 1], len = (b[i + 2] << 8) | b[i + 3];
    if (m === 0xda || m === 0xd9) break;
    const seg = b.subarray(i + 4, i + 2 + len);
    const head = new TextDecoder("latin1").decode(seg.subarray(0, 30));
    if (m === 0xe1 && head.startsWith("Exif")) { found.add("EXIF"); exif ??= readTiff(b, i + 10); }
    else if (m === 0xe1 && head.includes("ns.adobe.com/xap")) found.add("XMP");
    else if (m === 0xed) found.add("IPTC / Photoshop");
    else if (m === 0xfe) found.add("Comment");
    else if (m >= 0xe3 && m <= 0xef) found.add("Maker data");
    i += 2 + len;
  }
  return { found, exif };
}
function cleanJpeg(b) {
  const keep = [b.subarray(0, 2)];
  let i = 2;
  while (i + 4 < b.length && b[i] === 0xff) {
    const m = b[i + 1];
    if (m === 0xda) break;
    const len = (b[i + 2] << 8) | b[i + 3];
    // keep JFIF (E0), the colour profile (E2) and everything that isn't metadata
    const drop = m === 0xe1 || m === 0xed || m === 0xfe || (m >= 0xe3 && m <= 0xef);
    if (!drop) keep.push(b.subarray(i, i + 2 + len));
    i += 2 + len;
  }
  keep.push(b.subarray(i));
  return new Blob(keep, { type: "image/jpeg" });
}
const PNG_META = new Set(["tEXt", "zTXt", "iTXt", "eXIf", "tIME"]);
function walkPng(b, fn) {
  const dv = new DataView(b.buffer, b.byteOffset);
  for (let i = 8; i + 12 <= b.length;) {
    const len = dv.getUint32(i), type = String.fromCharCode(...b.subarray(i + 4, i + 8));
    fn(type, i, len);
    i += 12 + len;
    if (type === "IEND") break;
  }
}
function scanPng(b) {
  const found = new Set(); let exif = null;
  walkPng(b, (type, i) => {
    if (type === "eXIf") { found.add("EXIF"); exif = readTiff(b, i + 8); }
    else if (PNG_META.has(type)) found.add(type === "tIME" ? "Modified time" : "Text notes");
  });
  return { found, exif };
}
function cleanPng(b) {
  const keep = [b.subarray(0, 8)];
  walkPng(b, (type, i, len) => { if (!PNG_META.has(type)) keep.push(b.subarray(i, i + 12 + len)); });
  return new Blob(keep, { type: "image/png" });
}
async function reencode(file) {
  const bmp = await createImageBitmap(file); // applies the photo's orientation
  const c = Object.assign(document.createElement("canvas"), { width: bmp.width, height: bmp.height });
  c.getContext("2d").drawImage(bmp, 0, 0);
  bmp.close();
  const type = ["image/png", "image/webp"].includes(file.type) ? file.type : "image/jpeg";
  return new Promise((r) => c.toBlob(r, type, 0.92));
}

async function analyse(file) {
  const b = new Uint8Array(await file.arrayBuffer());
  const isJpeg = b[0] === 0xff && b[1] === 0xd8, isPng = b[0] === 0x89 && b[1] === 0x50;
  const { found, exif } = isJpeg ? scanJpeg(b) : isPng ? scanPng(b) : { found: new Set(["Unknown (will be re-saved)"]), exif: null };
  const orient = exif?.out?.Orientation;
  if (exif?.out) delete exif.out.Orientation;
  return { file, b, isJpeg, isPng, found, info: exif?.out || {}, gps: exif ? location(exif.gps) : null, rotate: orient && orient !== 1 };
}
async function clean(a) {
  // A rotated JPEG relies on its EXIF orientation, so it is redrawn upright instead of losing that.
  if (a.isJpeg && !a.rotate) return cleanJpeg(a.b);
  if (a.isPng) return cleanPng(a.b);
  return reencode(a.file);
}

export function mount({ host }) {
  host.innerHTML = `
    <div class="app">
      <label class="drop ci-drop"><input type="file" accept="image/*" multiple hidden><span class="drop-title">Choose photos</span><span class="drop-sub">or drop them here · they stay on your device</span></label>
      <p class="error pm-err" hidden></p>
      <div class="pm-list"></div>
      <div class="app-row pm-actions" hidden><button type="button" class="btn primary pm-go" style="width:auto">Remove hidden data and download</button><button type="button" class="btn small pm-new">Choose other photos</button></div>
      <p class="muted">Photos from phones often carry the exact place they were taken, the date and the phone's model. Remove it before you post or share. JPEG and PNG are cleaned without any loss of quality.</p>
    </div>`;
  const q = (s) => host.querySelector(s);
  const input = q("input");
  let items = [];

  async function load(files) {
    const list = [...files].filter((f) => f.type.startsWith("image/") || /\.(jpe?g|png|webp|heic|avif|gif)$/i.test(f.name)).slice(0, 50);
    if (!list.length) return K.say(q(".pm-err"), "Choose JPG, PNG or WebP photos.");
    K.say(q(".pm-err"), "");
    items = await Promise.all(list.map(analyse));
    q(".ci-drop").hidden = true;
    q(".pm-actions").hidden = false;
    q(".pm-list").innerHTML = items.map((a, i) => {
      const rows = Object.entries(a.info).map(([k, v]) => `<tr><td>${K.esc(k)}</td><td>${K.esc(Array.isArray(v) ? v.map((x) => +x.toFixed(4)).join(", ") : v)}</td></tr>`).join("");
      const gps = a.gps ? `<tr class="pm-gps"><td>Location</td><td>${a.gps.lat.toFixed(5)}, ${a.gps.lon.toFixed(5)} <span class="bad">· reveals where it was taken</span></td></tr>` : "";
      const none = !a.found.size;
      return `<div class="app-out pm-item"><div class="app-out-head"><strong>${K.esc(a.file.name)}</strong><small class="muted">${K.fmtSize(a.file.size)}</small>
        <span class="pm-tag ${none ? "ok" : a.gps ? "bad" : ""}">${none ? "✓ No hidden data" : a.gps ? "⚠ Location found" : `Contains ${[...a.found].join(", ")}`}</span></div>
        ${rows || gps ? `<table class="legal-table">${gps}${rows}</table>` : ""}</div>`;
    }).join("");
  }
  input.addEventListener("change", () => load(input.files));
  const drop = q(".ci-drop");
  drop.addEventListener("dragover", (e) => { e.preventDefault(); drop.classList.add("over"); });
  drop.addEventListener("dragleave", () => drop.classList.remove("over"));
  drop.addEventListener("drop", (e) => { e.preventDefault(); drop.classList.remove("over"); load(e.dataTransfer.files); });
  q(".pm-new").addEventListener("click", () => { items = []; q(".pm-list").innerHTML = ""; q(".pm-actions").hidden = true; q(".ci-drop").hidden = false; input.value = ""; });
  q(".pm-go").addEventListener("click", async (e) => {
    const btn = e.currentTarget; btn.disabled = true;
    try {
      const out = await Promise.all(items.map(async (a) => {
        const blob = await clean(a);
        const ext = blob.type === "image/png" ? "png" : blob.type === "image/webp" ? "webp" : "jpg";
        return { name: `${a.file.name.replace(/\.[^.]+$/, "")}-clean.${ext}`, blob };
      }));
      if (out.length === 1) K.download(out[0].blob, out[0].name);
      else K.download(K.makeZip(await Promise.all(out.map(async (o) => ({ name: o.name, data: new Uint8Array(await o.blob.arrayBuffer()) })))), "photos-clean.zip");
      q(".pm-list").querySelectorAll(".pm-tag").forEach((t) => { t.className = "pm-tag ok"; t.textContent = "✓ Cleaned"; });
    } catch (err) { console.error(err); K.say(q(".pm-err"), "One of the photos couldn't be cleaned."); }
    finally { btn.disabled = false; }
  });
  return { setFiles() {}, destroy() { items = []; } };
}

export const _test = { cleanJpeg, cleanPng, scanJpeg, scanPng, readTiff };
