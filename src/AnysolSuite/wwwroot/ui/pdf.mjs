// Shared pdf.js loader (pdf.js is Apache-2.0, vendored under /vendor/pdfjs).
const BASE = "/vendor/pdfjs/";
// Same build version as the page, so the browser caches pdf.js for good and gets the pre-compressed copy.
const V = document.querySelector('meta[name="asset-version"]')?.content || "";
let lib = null;

export async function pdfjs() {
  if (!lib) {
    lib = await import(`${BASE}pdf.min.mjs?v=${V}`);
    lib.GlobalWorkerOptions.workerSrc = `${BASE}pdf.worker.min.mjs?v=${V}`;
  }
  return lib;
}

export async function openPdf(file, { fontNames = false } = {}) {
  const p = await pdfjs();
  const data = new Uint8Array(await file.arrayBuffer());
  return p.getDocument({
    data,
    cMapUrl: `${BASE}cmaps/`,
    cMapPacked: true,
    standardFontDataUrl: `${BASE}standard_fonts/`,
    wasmUrl: `${BASE}wasm/`,
    iccUrl: `${BASE}iccs/`,
    isEvalSupported: false,
    enableXfa: false,
    fontExtraProperties: fontNames, // the editor needs real font names to match bold/serif
  }).promise;
}

// Render a page to a canvas whose CSS width is `cssWidth` px.
export async function renderPage(page, canvas, cssWidth, extraRotation = 0) {
  const base = page.getViewport({ scale: 1, rotation: (page.rotate + extraRotation) % 360 });
  const dpr = Math.min(window.devicePixelRatio || 1, 2);
  const scale = cssWidth / base.width;
  const vp = page.getViewport({ scale: scale * dpr, rotation: (page.rotate + extraRotation) % 360 });
  canvas.width = Math.floor(vp.width);
  canvas.height = Math.floor(vp.height);
  canvas.style.width = `${cssWidth}px`;
  canvas.style.height = `${(cssWidth * base.height) / base.width}px`;
  const task = page.render({ canvas, canvasContext: canvas.getContext("2d"), viewport: vp });
  await task.promise;
  return { width: cssWidth, height: (cssWidth * base.height) / base.width };
}

// Release a document and its worker memory (works across pdf.js versions).
export function closePdf(pdf) {
  try {
    if (pdf?.loadingTask?.destroy) return void pdf.loadingTask.destroy();
    pdf?.destroy?.();
  } catch { /* already closed */ }
}
