// Color Converter: HEX, RGB, HSL and CMYK, tints and shades, and a WCAG contrast checker.
const clamp = (v, a, b) => Math.min(b, Math.max(a, v));
const hex2rgb = (h) => { h = h.replace("#", "").trim(); if (h.length === 3) h = [...h].map((c) => c + c).join(""); if (!/^[0-9a-f]{6}$/i.test(h)) return null; const n = parseInt(h, 16); return [n >> 16, (n >> 8) & 255, n & 255]; };
const rgb2hex = ([r, g, b]) => "#" + [r, g, b].map((v) => Math.round(clamp(v, 0, 255)).toString(16).padStart(2, "0")).join("");
function rgb2hsl([r, g, b]) { r /= 255; g /= 255; b /= 255; const mx = Math.max(r, g, b), mn = Math.min(r, g, b); let h = 0, s = 0; const l = (mx + mn) / 2; if (mx !== mn) { const d = mx - mn; s = l > 0.5 ? d / (2 - mx - mn) : d / (mx + mn); h = mx === r ? (g - b) / d + (g < b ? 6 : 0) : mx === g ? (b - r) / d + 2 : (r - g) / d + 4; h *= 60; } return [Math.round(h), Math.round(s * 100), Math.round(l * 100)]; }
function hsl2rgb([h, s, l]) { s /= 100; l /= 100; const k = (n) => (n + h / 30) % 12, a = s * Math.min(l, 1 - l); const f = (n) => l - a * Math.max(-1, Math.min(k(n) - 3, 9 - k(n), 1)); return [f(0) * 255, f(8) * 255, f(4) * 255].map(Math.round); }
function rgb2cmyk([r, g, b]) { const k = 1 - Math.max(r, g, b) / 255; if (k === 1) return [0, 0, 0, 100]; return [r, g, b].map((v) => Math.round(((1 - v / 255 - k) / (1 - k)) * 100)).concat(Math.round(k * 100)); }
const lum = (rgb) => { const [r, g, b] = rgb.map((v) => { v /= 255; return v <= 0.03928 ? v / 12.92 : ((v + 0.055) / 1.055) ** 2.4; }); return 0.2126 * r + 0.7152 * g + 0.0722 * b; };
const ratio = (a, b) => { const [x, y] = [lum(a), lum(b)].sort((p, q) => q - p); return (x + 0.05) / (y + 0.05); };

export function mount({ host }) {
  host.innerHTML = `
    <div class="app">
      <div class="app-cols">
        <div class="app-out">
          <div class="col-pick"><input type="color" class="c-pick" value="#1f6feb" aria-label="Pick a colour"><div class="col-swatch"></div></div>
          ${[["hex", "HEX"], ["rgb", "RGB"], ["hsl", "HSL"], ["cmyk", "CMYK"]].map(([k, l]) => `<div class="field col-f"><label for="c-${k}">${l}</label><div class="col-in"><input id="c-${k}" spellcheck="false"><button type="button" class="btn small c-copy" data-k="${k}">Copy</button></div></div>`).join("")}
        </div>
        <div class="app-out">
          <strong>Contrast checker</strong>
          <div class="app-row"><div class="field"><label>Text</label><input type="color" class="ct-fg" value="#ffffff"></div><div class="field"><label>Background</label><input type="color" class="ct-bg" value="#1f6feb"></div></div>
          <div class="ct-demo"><span class="big">Large text 24px</span><span>Normal text sample, 16px. The quick brown fox.</span></div>
          <div class="ct-res"></div>
        </div>
      </div>
      <div class="app-out"><strong>Tints and shades</strong> <span class="muted">Click one to use it.</span><div class="col-scale"></div></div>
    </div>`;
  const q = (s) => host.querySelector(s);
  let rgb = [31, 111, 235];
  function show(from) {
    const hsl = rgb2hsl(rgb), cmyk = rgb2cmyk(rgb), hex = rgb2hex(rgb);
    if (from !== "hex") q("#c-hex").value = hex;
    if (from !== "rgb") q("#c-rgb").value = `rgb(${rgb.join(", ")})`;
    if (from !== "hsl") q("#c-hsl").value = `hsl(${hsl[0]}, ${hsl[1]}%, ${hsl[2]}%)`;
    if (from !== "cmyk") q("#c-cmyk").value = `cmyk(${cmyk.map((v) => v + "%").join(", ")})`;
    if (from !== "pick") q(".c-pick").value = hex;
    q(".col-swatch").style.background = hex;
    q(".col-swatch").textContent = hex.toUpperCase();
    q(".col-swatch").style.color = ratio(rgb, [255, 255, 255]) > 3 ? "#fff" : "#111";
    q(".col-scale").innerHTML = [95, 85, 75, 65, 55, 45, 35, 25, 15, 8].map((l) => { const h = rgb2hex(hsl2rgb([hsl[0], hsl[1], l])); return `<button type="button" style="background:${h};color:${l > 55 ? "#111" : "#fff"}" data-hex="${h}">${h}</button>`; }).join("");
    q(".ct-bg").value = hex;
    contrast();
  }
  function contrast() {
    const fg = hex2rgb(q(".ct-fg").value), bg = hex2rgb(q(".ct-bg").value);
    const r = ratio(fg, bg);
    q(".ct-demo").style.cssText = `color:${q(".ct-fg").value};background:${q(".ct-bg").value}`;
    const ok = (min) => (r >= min ? '<b class="ok">Pass</b>' : '<b class="bad">Fail</b>');
    q(".ct-res").innerHTML = `<div class="ct-ratio">${r.toFixed(2)} : 1</div><table><tr><th></th><th>AA</th><th>AAA</th></tr><tr><td>Normal text</td><td>${ok(4.5)}</td><td>${ok(7)}</td></tr><tr><td>Large text</td><td>${ok(3)}</td><td>${ok(4.5)}</td></tr></table>`;
  }
  const parseNums = (s) => (s.match(/-?[\d.]+/g) || []).map(Number);
  host.addEventListener("input", (e) => {
    const t = e.target;
    if (t.classList.contains("c-pick")) { rgb = hex2rgb(t.value); show("pick"); }
    else if (t.id === "c-hex") { const v = hex2rgb(t.value); if (v) { rgb = v; show("hex"); } }
    else if (t.id === "c-rgb") { const n = parseNums(t.value); if (n.length >= 3) { rgb = n.slice(0, 3).map((v) => clamp(Math.round(v), 0, 255)); show("rgb"); } }
    else if (t.id === "c-hsl") { const n = parseNums(t.value); if (n.length >= 3) { rgb = hsl2rgb([n[0], clamp(n[1], 0, 100), clamp(n[2], 0, 100)]); show("hsl"); } }
    else if (t.id === "c-cmyk") { const n = parseNums(t.value); if (n.length >= 4) { const [c, m, y, k] = n.map((v) => clamp(v, 0, 100) / 100); rgb = [c, m, y].map((v) => Math.round(255 * (1 - v) * (1 - k))); show("cmyk"); } }
    else if (t.classList.contains("ct-fg") || t.classList.contains("ct-bg")) contrast();
  });
  host.addEventListener("click", async (e) => {
    const s = e.target.closest(".col-scale button");
    if (s) { rgb = hex2rgb(s.dataset.hex); show(); return; }
    const c = e.target.closest(".c-copy");
    if (c) { try { await navigator.clipboard.writeText(q(`#c-${c.dataset.k}`).value); c.textContent = "Copied"; } catch { c.textContent = "Select it"; } setTimeout(() => (c.textContent = "Copy"), 1200); }
  });
  show();
  return { setFiles() {}, destroy() {} };
}
