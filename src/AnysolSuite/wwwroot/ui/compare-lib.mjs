// Building blocks for the compare tool, all in the browser: a Myers diff, a small ZIP
// reader (uses the browser's own inflate), CRC-32, and text extraction from PDF, Word,
// Excel and PowerPoint files. Nothing is uploaded.

// ------------------------------------------------------------------ diff
/** Myers O(ND) diff of two integer arrays. Returns ops "e" (equal), "d" (only in a), "i" (only in b),
 * or null when there are more than `limit` differences (the caller then falls back). */
function myers(a, b, limit) {
  const n = a.length, m = b.length, max = n + m, off = max + 1;
  if (!n) return Array(m).fill("i");
  if (!m) return Array(n).fill("d");
  const v = new Int32Array(2 * max + 3);
  const trace = [];
  for (let d = 0; d <= max; d++) {
    if (d > limit) return null;
    trace.push(v.slice(off - d - 1, off + d + 2));
    for (let k = -d; k <= d; k += 2) {
      let x = k === -d || (k !== d && v[off + k - 1] < v[off + k + 1]) ? v[off + k + 1] : v[off + k - 1] + 1;
      let y = x - k;
      while (x < n && y < m && a[x] === b[y]) { x++; y++; }
      v[off + k] = x;
      if (x >= n && y >= m) return backtrack(trace, n, m);
    }
  }
  return null;
}

function backtrack(trace, n, m) {
  const ops = [];
  let x = n, y = m;
  for (let d = trace.length - 1; d >= 0; d--) {
    const t = trace[d];
    const at = (k) => t[k + d + 1];
    const k = x - y;
    const prevK = k === -d || (k !== d && at(k - 1) < at(k + 1)) ? k + 1 : k - 1;
    const prevX = d === 0 ? 0 : at(prevK);
    const prevY = prevX - prevK;
    while (x > prevX && y > prevY) { ops.push("e"); x--; y--; }
    if (d > 0) { if (x === prevX) { ops.push("i"); y--; } else { ops.push("d"); x--; } }
    x = prevX; y = prevY;
  }
  while (x > 0 && y > 0) { ops.push("e"); x--; y--; }
  return ops.reverse();
}

/** Diff two arrays of strings (compared by key). Returns ops "e" | "d" | "i". */
export function diffKeys(aKeys, bKeys, limit = 3000) {
  const ids = new Map();
  const id = (s) => { let v = ids.get(s); if (v === undefined) { v = ids.size; ids.set(s, v); } return v; };
  const a = Int32Array.from(aKeys, id), b = Int32Array.from(bKeys, id);
  let s = 0;
  while (s < a.length && s < b.length && a[s] === b[s]) s++;
  let ea = a.length, eb = b.length;
  while (ea > s && eb > s && a[ea - 1] === b[eb - 1]) { ea--; eb--; }
  const mid = myers(a.subarray(s, ea), b.subarray(s, eb), limit)
    ?? [...Array(ea - s).fill("d"), ...Array(eb - s).fill("i")];
  return [...Array(s).fill("e"), ...mid, ...Array(a.length - ea).fill("e")];
}

/** Word-level highlight of two changed lines: [leftHtml, rightHtml]. */
export function inlineDiff(left, right, esc) {
  const tok = (s) => s.match(/\s+|[\p{L}\p{N}_]+|[^\s\p{L}\p{N}_]/gu) || [];
  const ta = tok(left), tb = tok(right);
  if (ta.length * tb.length > 250000) return [esc(left), esc(right)];
  const ops = diffKeys(ta, tb, 400);
  let i = 0, j = 0, l = "", r = "";
  for (const op of ops) {
    if (op === "e") { l += esc(ta[i++]); r += esc(tb[j++]); }
    else if (op === "d") l += `<mark>${esc(ta[i++])}</mark>`;
    else r += `<mark>${esc(tb[j++])}</mark>`;
  }
  return [l.replace(/<\/mark><mark>/g, ""), r.replace(/<\/mark><mark>/g, "")];
}

// ------------------------------------------------------------------ crc32
const CRC_TABLE = (() => {
  const t = new Uint32Array(256);
  for (let n = 0; n < 256; n++) { let c = n; for (let k = 0; k < 8; k++) c = c & 1 ? 0xedb88320 ^ (c >>> 1) : c >>> 1; t[n] = c >>> 0; }
  return t;
})();

export async function crc32(blob) {
  let c = 0xffffffff;
  const reader = blob.stream().getReader();
  for (;;) {
    const { done, value } = await reader.read();
    if (done) break;
    for (let i = 0; i < value.length; i++) c = CRC_TABLE[(c ^ value[i]) & 0xff] ^ (c >>> 8);
  }
  return (c ^ 0xffffffff) >>> 0;
}

// ------------------------------------------------------------------ zip
/** Lists a ZIP file's entries; each has name, size, crc, date and bytes() to read it. */
export async function readZip(blob) {
  const tailLen = Math.min(blob.size, 65557);
  const tail = new DataView(await blob.slice(blob.size - tailLen).arrayBuffer());
  let eocd = -1;
  for (let i = tailLen - 22; i >= 0; i--) if (tail.getUint32(i, true) === 0x06054b50) { eocd = i; break; }
  if (eocd < 0) throw new Error("This isn't a ZIP file.");
  const count = tail.getUint16(eocd + 10, true);
  const cdSize = tail.getUint32(eocd + 12, true), cdOff = tail.getUint32(eocd + 16, true);
  if (cdOff === 0xffffffff || count === 0xffff) throw new Error("ZIP64 archives aren't supported yet.");
  const cd = new DataView(await blob.slice(cdOff, cdOff + cdSize).arrayBuffer());
  const dec = new TextDecoder();
  const out = [];
  for (let p = 0, i = 0; i < count && p + 46 <= cd.byteLength; i++) {
    if (cd.getUint32(p, true) !== 0x02014b50) break;
    const flags = cd.getUint16(p + 8, true), method = cd.getUint16(p + 10, true);
    const time = cd.getUint16(p + 12, true), date = cd.getUint16(p + 14, true);
    const crc = cd.getUint32(p + 16, true), csize = cd.getUint32(p + 20, true), size = cd.getUint32(p + 24, true);
    const nlen = cd.getUint16(p + 28, true), xlen = cd.getUint16(p + 30, true), clen = cd.getUint16(p + 32, true);
    const lho = cd.getUint32(p + 42, true);
    const name = dec.decode(new Uint8Array(cd.buffer, cd.byteOffset + p + 46, nlen));
    p += 46 + nlen + xlen + clen;
    if (name.endsWith("/")) continue;
    const when = new Date(1980 + (date >> 9), ((date >> 5) & 15) - 1, date & 31, time >> 11, (time >> 5) & 63, (time & 31) * 2);
    out.push({
      name, size, crc, date: when,
      async bytes() {
        if (flags & 1) throw new Error(`${name} is encrypted.`);
        const lh = new DataView(await blob.slice(lho, lho + 30).arrayBuffer());
        const start = lho + 30 + lh.getUint16(26, true) + lh.getUint16(28, true);
        const raw = blob.slice(start, start + csize);
        if (method === 0) return new Uint8Array(await raw.arrayBuffer());
        if (method !== 8) throw new Error(`${name} uses an unsupported compression method.`);
        return new Uint8Array(await new Response(raw.stream().pipeThrough(new DecompressionStream("deflate-raw"))).arrayBuffer());
      },
    });
  }
  return out;
}

// ------------------------------------------------------------------ text extraction
const xmlDoc = (bytes) => new DOMParser().parseFromString(new TextDecoder().decode(bytes), "application/xml");
const byTag = (node, tag) => [...node.getElementsByTagName(tag)];
const natural = (a, b) => a.localeCompare(b, undefined, { numeric: true });

export const TEXT_EXT = /\.(txt|csv|tsv|json|xml|html?|css|js|mjs|ts|tsx|jsx|md|yml|yaml|ini|cfg|conf|log|sql|py|cs|java|c|h|cpp|hpp|go|rs|rb|php|sh|bat|ps1|toml|properties|env|svg|vue|kt|swift|dart|r|lua|pl|scss|less|tex|srt|vtt)$/i;
export const DOC_EXT = /\.(pdf|docx|xlsx|pptx)$/i;
export const IMG_EXT = /\.(png|jpe?g|gif|webp|bmp|svg|avif)$/i;

/** Turns a file into lines of text for comparing. Documents are reduced to their text;
 * binary files become a hex dump. Returns { text, kind }. */
export async function fileToText(blob, name) {
  const lower = (name || "").toLowerCase();
  if (lower.endsWith(".pdf")) return { text: await pdfText(blob), kind: "PDF text" };
  if (lower.endsWith(".docx")) return { text: await docxText(blob), kind: "Word text" };
  if (lower.endsWith(".xlsx")) return { text: await xlsxText(blob), kind: "Excel cells" };
  if (lower.endsWith(".pptx")) return { text: await pptxText(blob), kind: "PowerPoint text" };
  const bytes = new Uint8Array(await blob.arrayBuffer());
  const head = bytes.subarray(0, 8192);
  if (!TEXT_EXT.test(lower) && head.includes(0)) {
    if (bytes.length > 4 * 1048576) throw new Error("Binary files over 4 MB can't be shown as hex.");
    return { text: hexDump(bytes), kind: "hex" };
  }
  let text;
  try { text = new TextDecoder("utf-8", { fatal: true }).decode(bytes); }
  catch { text = new TextDecoder("windows-1252").decode(bytes); }
  return { text: text.replace(/^﻿/, ""), kind: "text" };
}

function hexDump(bytes) {
  const lines = [];
  for (let o = 0; o < bytes.length; o += 16) {
    const row = bytes.subarray(o, o + 16);
    const hex = [...row].map((b) => b.toString(16).padStart(2, "0")).join(" ").padEnd(47);
    const asc = [...row].map((b) => (b >= 32 && b < 127 ? String.fromCharCode(b) : ".")).join("");
    lines.push(`${o.toString(16).padStart(8, "0")}  ${hex}  ${asc}`);
  }
  return lines.join("\n");
}

async function pdfText(blob) {
  const { openPdf, closePdf } = await import("./pdf.mjs");
  const pdf = await openPdf(blob);
  try {
    const parts = [];
    for (let i = 1; i <= pdf.numPages; i++) {
      const tc = await (await pdf.getPage(i)).getTextContent();
      let line = "";
      const lines = [];
      for (const it of tc.items) {
        line += it.str;
        if (it.hasEOL) { lines.push(line); line = ""; }
      }
      if (line) lines.push(line);
      parts.push(`--- Page ${i} ---`, ...lines);
    }
    return parts.join("\n");
  } finally { closePdf(pdf); }
}

async function zipXml(blob, test) {
  const entries = (await readZip(blob)).filter((e) => test(e.name)).sort((a, b) => natural(a.name, b.name));
  return Promise.all(entries.map(async (e) => ({ name: e.name, doc: xmlDoc(await e.bytes()) })));
}

async function docxText(blob) {
  const [main] = await zipXml(blob, (n) => n === "word/document.xml");
  if (!main) throw new Error("This Word file has no document body.");
  return byTag(main.doc, "w:p").map((p) => {
    let s = "";
    p.querySelectorAll("*").forEach((n) => {
      if (n.tagName === "w:t") s += n.textContent;
      else if (n.tagName === "w:tab") s += "\t";
      else if (n.tagName === "w:br") s += "\n";
    });
    return s;
  }).join("\n");
}

async function xlsxText(blob) {
  const files = await zipXml(blob, (n) => n === "xl/sharedStrings.xml" || /^xl\/worksheets\/sheet\d+\.xml$/.test(n));
  const ss = files.find((f) => f.name === "xl/sharedStrings.xml");
  const shared = ss ? byTag(ss.doc, "si").map((si) => byTag(si, "t").map((t) => t.textContent).join("")) : [];
  const col = (ref) => [...ref.replace(/\d+/g, "")].reduce((n, ch) => n * 26 + ch.charCodeAt(0) - 64, 0) - 1;
  const out = [];
  files.filter((f) => f !== ss).forEach((f) => {
    out.push(`--- ${f.name.replace(/^xl\/worksheets\//, "").replace(".xml", "")} ---`);
    byTag(f.doc, "row").forEach((row) => {
      const cells = [];
      byTag(row, "c").forEach((c) => {
        const t = c.getAttribute("t");
        const v = byTag(c, "v")[0]?.textContent ?? "";
        const val = t === "s" ? shared[Number(v)] ?? "" : t === "inlineStr" ? byTag(c, "t").map((x) => x.textContent).join("") : v;
        cells[col(c.getAttribute("r") || "A")] = val;
      });
      out.push(`${row.getAttribute("r") || ""}\t${Array.from(cells, (x) => x ?? "").join("\t")}`);
    });
  });
  return out.join("\n");
}

async function pptxText(blob) {
  const slides = await zipXml(blob, (n) => /^ppt\/slides\/slide\d+\.xml$/.test(n));
  return slides.flatMap((s, i) => [`--- Slide ${i + 1} ---`, ...byTag(s.doc, "a:p").map((p) => byTag(p, "a:t").map((t) => t.textContent).join(""))]).join("\n");
}
