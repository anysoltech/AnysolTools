# Anysol PDF Suite

PDF and image tools in the browser, built by **Anysol Technologies**. Stateless: no
database, no accounts, no stored files. Each upload is processed in its own
temporary folder that is deleted as soon as the result has been sent back.

## Tools (37)

| Group | Tools |
|---|---|
| Edit & Sign | Edit PDF (text, images, rectangles, ellipses, highlight, whiteout, freehand), Sign PDF (draw / type / upload), Fill PDF Form, Header & Footer (with Bates numbering), Add Page Numbers, Watermark |
| Organize | Merge, Split (ranges, every page, every N pages, bookmarks, file size), Organize Pages (visual thumbnails across several PDFs), Reorder Pages, Remove Pages, Rotate, Alternate & Mix |
| Optimize | Compress, OCR (searchable scans), Grayscale, Flatten, Repair |
| Page Layout | Crop (automatic or by margins), Resize Pages, Pages per Sheet (2/4/6/9-up), Split Pages in Half |
| Convert from PDF | PDF to Word, PDF to Excel, PDF to PowerPoint, PDF to JPG/PNG, PDF to Text, Extract Images |
| Convert to PDF | JPG (and PNG, WebP, BMP, GIF, TIFF) to PDF, Office to PDF, HTML to PDF |
| Security | Protect (AES-256), Unlock, Edit Metadata |
| Images | Compress Image, Resize Image, Convert Image (JPG / PNG / WebP) |

Office and HTML to PDF use LibreOffice; OCR uses Tesseract. Each of those tools only
appears when its program is installed, which the Docker image does by default.

Notes on behaviour:

- **Whiteout** covers content visually; the text underneath is still in the file. It is
  not redaction.
- **PDF to Word** rebuilds the document as flowing, editable text (headings, paragraphs,
  tables and pictures). Complex magazine-style layouts won't be pixel-identical.
- **PDF to PowerPoint** puts each page on a slide as an image.
- **OCR** keeps the original page and adds an invisible text layer, so the file looks the
  same but becomes searchable and selectable.

## Stack

- **Python 3.13 + FastAPI**, served by Uvicorn.
- **pypdf** (merge/split/rotate/layout/overlays/forms), **pikepdf** (compression,
  encryption, grayscale, flatten, repair, image extraction), **pypdfium2** (rendering),
  **Pillow** (images), **reportlab** (drawing text, shapes and signatures),
  **pdfplumber** (text and table extraction), **python-docx**, **openpyxl**,
  **python-pptx** (Office output), **LibreOffice** headless (Office/HTML to PDF),
  **Tesseract** (OCR).
- Front end: plain HTML, CSS and JavaScript in `app/static/` (no build step). It draws
  itself from `/api/config`, so a simple tool only needs an entry in `app/tools.py`.
  The editor, signer and page organizer (`app/static/ui/`) use **pdf.js** (Apache-2.0,
  vendored in `app/static/vendor/pdfjs/`) to show pages in the browser; the edits are
  applied to the real PDF on the server.

All libraries are permissively licensed (BSD / MIT / MPL / Apache), so the app can be
used commercially without AGPL obligations.

## Project layout

```
app/
  main.py        HTTP API, upload limits, temp-folder lifecycle, static site
  tools.py       Tool registry (names, descriptions, options shown in the UI)
  processing.py  Core PDF / image / Office processing
  extra.py       Layout, clean-up, Office output, OCR, forms, editor and organizer
  static/        index.html, styles.css, app.js, favicon.svg
  static/ui/     editor.mjs (edit & sign), organizer.mjs, pdf.mjs (pdf.js loader)
tests/           End-to-end tests for every tool (test_api.py, test_extra.py)
Dockerfile, startup.sh
```

## Run locally

```bash
python -m venv .venv && source .venv/bin/activate
pip install -r requirements.txt
./startup.sh            # http://localhost:8000
```

Tests: `pip install -r requirements-dev.txt && python -m pytest -q`
(Office, HTML and OCR tests are skipped when LibreOffice or Tesseract isn't installed.)

With Docker:

```bash
docker build -t anysol-pdf .
docker run -p 8000:8000 anysol-pdf
# smaller image without Office/HTML to PDF and OCR:
docker build --build-arg INSTALL_OFFICE=false --build-arg OCR_LANGS="" -t anysol-pdf:lite .
# choose OCR languages (Tesseract codes):
docker build --build-arg OCR_LANGS="eng hin tel" -t anysol-pdf .
```

## Configuration (environment variables / Azure App Settings)

| Variable | Default | Meaning |
|---|---|---|
| `APP_NAME` | `Anysol PDF Suite` | Name shown in page titles |
| `MAX_UPLOAD_MB` | `100` | Max total upload size per request |
| `MAX_FILES` | `30` | Max files per request |
| `MAX_RENDER_PAGES` | `300` | Max pages for PDF to JPG |
| `MAX_CONCURRENT_JOBS` | `4` | Jobs processed at once per worker; extra requests wait |
| `WEB_CONCURRENCY` | `2` | Uvicorn worker processes (roughly one per vCPU) |
| `OFFICE_TIMEOUT_SECONDS` | `120` | Per-file limit for Office conversion |
| `OCR_TIMEOUT_SECONDS` | `90` | Per-page limit for OCR |
| `TEMP_DIR` | system temp | Where per-request folders are created |
| `STALE_JOB_SECONDS` | `900` | Safety sweep removes leftover job folders older than this |

## How files are handled

1. Each request gets a fresh folder under `TEMP_DIR/anysol-jobs/`.
2. Uploads are streamed to disk with a size cap, file types are checked by extension
   and then by actually parsing the file.
3. The result is streamed back and the whole folder is deleted right after the
   response is sent, or immediately if processing fails.
4. A background sweep removes any folder older than 15 minutes, as a safety net if a
   worker is killed mid-request.

Nothing is written anywhere else, so the app scales out horizontally with no shared
storage and needs no sticky sessions.

## Deploy to Azure App Service

### Option A: container (recommended, includes Office/HTML to PDF and OCR)

```bash
RG=anysol-pdf-rg
LOC=centralindia
ACR=anysolpdfacr          # must be globally unique, lowercase
PLAN=anysol-pdf-plan
APP=anysol-pdf            # becomes https://anysol-pdf.azurewebsites.net

az group create -n $RG -l $LOC
az acr create -g $RG -n $ACR --sku Basic
az acr build -r $ACR -t anysol-pdf:latest .        # builds in Azure, no local Docker needed

az appservice plan create -g $RG -n $PLAN --is-linux --sku P1v3
az webapp create -g $RG -p $PLAN -n $APP \
  --container-image-name $ACR.azurecr.io/anysol-pdf:latest

# let the web app pull from ACR with its managed identity
az webapp identity assign -g $RG -n $APP
PRINCIPAL=$(az webapp identity show -g $RG -n $APP --query principalId -o tsv)
az role assignment create --assignee $PRINCIPAL --role AcrPull \
  --scope $(az acr show -n $ACR --query id -o tsv)
az webapp config set -g $RG -n $APP --generic-configurations '{"acrUseManagedIdentityCreds": true}'

az webapp config appsettings set -g $RG -n $APP --settings \
  WEBSITES_PORT=8000 MAX_UPLOAD_MB=100 WEB_CONCURRENCY=2
az webapp config set -g $RG -n $APP --always-on true
```

To ship a new version: `az acr build -r $ACR -t anysol-pdf:latest .` then
`az webapp restart -g $RG -n $APP`.

### Option B: Python code deploy (no Docker, no Office/HTML to PDF, no OCR)

```bash
az webapp up -g anysol-pdf-rg -n anysol-pdf --runtime "PYTHON:3.13" --sku P1v3
az webapp config set -g anysol-pdf-rg -n anysol-pdf --startup-file "./startup.sh"
```

Office to PDF, HTML to PDF and OCR hide themselves automatically because LibreOffice
and Tesseract aren't present.

### Azure notes

- **Plan size:** P1v3 (2 vCPU, 8 GB) is a good start. Rendering and Office conversion
  are CPU-heavy; scale out (more instances) rather than up as traffic grows. The app is
  stateless, so autoscale rules on CPU work without extra setup. Turn off ARR affinity
  (sticky sessions) since it isn't needed.
- **Request timeout:** Azure's front end ends requests that run longer than about 230
  seconds. Very large Office files or 300-page renders at 300 dpi can hit that; lower
  `MAX_UPLOAD_MB` / `MAX_RENDER_PAGES` if needed.
- **Temp storage:** files go to the container's local `/tmp`, not the shared `/home`
  storage, so they never persist. Keep `WEBSITES_ENABLE_APP_SERVICE_STORAGE` unset or
  `false`.
- **Custom domain and HTTPS:** add it under *Custom domains*, then bind a free App
  Service managed certificate. Set *HTTPS Only* to On.
- **Health check:** set *Health check path* to `/healthz`.
