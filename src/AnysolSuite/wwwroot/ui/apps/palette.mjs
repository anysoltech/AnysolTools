// Colour palette from an image: k-means on a downscaled copy, sorted by how much of the image each colour covers.
const V = new URL(import.meta.url).searchParams.get("v") || "";
const K = await import(`/ui/kit.mjs?v=${V}`);
const hex = (c) => "#" + c.map((v) => Math.round(v).toString(16).padStart(2, "0")).join("");

function kmeans(px, k) {
  // k-means++ style seeding: start far apart, so small accent colours aren't lost.
  const cents = [px[Math.floor(px.length / 2)]];
  while (cents.length < k) {
    let best = null, bestD = -1;
    for (let i = 0; i < px.length; i += 7) {
      const d = Math.min(...cents.map((c) => (c[0] - px[i][0]) ** 2 + (c[1] - px[i][1]) ** 2 + (c[2] - px[i][2]) ** 2));
      if (d > bestD) { bestD = d; best = px[i]; }
    }
    cents.push([...best]);
  }
  let counts = [];
  for (let it = 0; it < 12; it++) {
    const sum = cents.map(() => [0, 0, 0]); counts = cents.map(() => 0);
    for (const p of px) {
      let bi = 0, bd = Infinity;
      cents.forEach((c, j) => { const d = (c[0] - p[0]) ** 2 + (c[1] - p[1]) ** 2 + (c[2] - p[2]) ** 2; if (d < bd) { bd = d; bi = j; } });
      sum[bi][0] += p[0]; sum[bi][1] += p[1]; sum[bi][2] += p[2]; counts[bi]++;
    }
    cents.forEach((c, j) => { if (counts[j]) for (let a = 0; a < 3; a++) c[a] = sum[j][a] / counts[j]; });
  }
  return cents.map((c, j) => ({ c, n: counts[j] })).filter((x) => x.n).sort((a, b) => b.n - a.n);
}

export function mount({ host }) {
  host.innerHTML = `
    <div class="app">
      <div class="app-row">
        <div class="field grow"><label>Image</label><input type="file" class="pl-file" accept="image/*" aria-label="Image"></div>
        <div class="field"><label for="pl-n">Colours</label><select id="pl-n">${[3, 4, 5, 6, 8, 10].map((n) => `<option${n === 6 ? " selected" : ""}>${n}</option>`).join("")}</select></div>
      </div>
      <img class="pl-img" alt="Your image" style="max-width:100%;max-height:320px;border-radius:10px;align-self:flex-start" hidden>
      <div class="pl-sw" style="display:grid;grid-template-columns:repeat(auto-fill,minmax(120px,1fr));gap:10px"></div>
      <div class="field pl-cssf" hidden><label>CSS variables</label><textarea readonly rows="5" class="mono pl-css"></textarea><button type="button" class="btn small pl-copy" style="align-self:flex-start">Copy</button></div>
      <p class="error pl-err" hidden></p>
    </div>`;
  const q = (s) => host.querySelector(s);
  let px = null, url = null;
  function run() {
    if (!px) return;
    const cols = kmeans(px, +q("#pl-n").value), total = px.length;
    q(".pl-sw").innerHTML = cols.map(({ c, n }) => {
      const h = hex(c), light = c[0] * 0.299 + c[1] * 0.587 + c[2] * 0.114 > 150;
      return `<button type="button" class="pl-c" data-h="${h}" title="Copy ${h}" style="border:1px solid var(--line);border-radius:10px;overflow:hidden;padding:0;cursor:pointer;background:var(--card);text-align:left;font:inherit;color:inherit">
        <div style="background:${h};height:70px;color:${light ? "#000" : "#fff"};padding:6px;font-size:.8rem">${Math.round((n / total) * 100)}%</div>
        <div style="padding:6px 8px"><b class="mono">${h}</b><br><span class="muted small">rgb(${c.map(Math.round).join(", ")})</span></div></button>`;
    }).join("");
    q(".pl-css").value = `:root {\n${cols.map(({ c }, i) => `  --color-${i + 1}: ${hex(c)};`).join("\n")}\n}`;
    q(".pl-cssf").hidden = false;
  }
  q(".pl-file").addEventListener("change", async () => {
    const f = q(".pl-file").files[0]; if (!f) return;
    let bm;
    try { bm = await createImageBitmap(f); } catch { return K.say(q(".pl-err"), "That image couldn't be opened."); }
    K.say(q(".pl-err"), "");
    const s = Math.min(1, 120 / Math.max(bm.width, bm.height)), w = Math.max(1, Math.round(bm.width * s)), h = Math.max(1, Math.round(bm.height * s));
    const c = new OffscreenCanvas(w, h), x = c.getContext("2d"); x.drawImage(bm, 0, 0, w, h); bm.close();
    const d = x.getImageData(0, 0, w, h).data;
    px = [];
    for (let i = 0; i < d.length; i += 4) if (d[i + 3] > 128) px.push([d[i], d[i + 1], d[i + 2]]);
    if (!px.length) { px = null; return K.say(q(".pl-err"), "This image is fully transparent."); }
    if (url) URL.revokeObjectURL(url);
    q(".pl-img").src = url = URL.createObjectURL(f); q(".pl-img").hidden = false;
    run();
  });
  q("#pl-n").addEventListener("change", run);
  q(".pl-sw").addEventListener("click", (e) => { const b = e.target.closest(".pl-c"); if (b) navigator.clipboard?.writeText(b.dataset.h).catch(() => {}); });
  q(".pl-copy").addEventListener("click", (e) => K.copyText(e.target, q(".pl-css").value));
  return { setFiles() {}, destroy() { if (url) URL.revokeObjectURL(url); } };
}
