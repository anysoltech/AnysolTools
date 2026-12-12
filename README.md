# Anysol PDF Suite

PDF and image tools in the browser, built by **Anysol Technologies**. Stateless: no
database, no accounts, no stored files. Each upload is processed in its own
temporary folder that is deleted as soon as the result has been sent back.

## Tools

| Group | Tools |
|---|---|
| Organize | Merge PDF, Split PDF, Reorder Pages, Remove Pages, Rotate PDF |
| Optimize | Compress PDF |
| Convert | PDF to JPG/PNG, JPG (and PNG, WebP, BMP, GIF, TIFF) to PDF, Office to PDF, PDF to Text |
| Edit | Add Page Numbers, Watermark PDF |
| Security | Protect PDF (AES-256), Unlock PDF |
| Images | Compress Image, Resize Image, Convert Image (JPG / PNG / WebP) |

Office to PDF (Word, Excel, PowerPoint, OpenDocument, RTF, CSV, TXT) uses LibreOffice.
It appears only when LibreOffice is installed, which the Docker image does by default.

## Stack

- **Python 3.13 + FastAPI**, served by Uvicorn.
- **pypdf** (merge/split/rotate/reorder/overlays), **pikepdf** (compression, encryption),
  **pypdfium2** (rendering pages to images), **Pillow** (images), **reportlab**
  (page numbers, watermarks, image-to-PDF), **LibreOffice** headless (Office to PDF).
- Front end: plain HTML, CSS and JavaScript in `app/static/` (no build step). It draws
  itself from `/api/config`, so a new tool only needs an entry in `app/tools.py`.

All libraries are permissively licensed (BSD / MIT / MPL / Apache), so the app can be
used commercially without AGPL obligations.

## Project layout

```
app/
  main.py        HTTP API, upload limits, temp-folder lifecycle, static site
  tools.py       Tool registry (names, descriptions, options shown in the UI)
  processing.py  The actual PDF / image / Office processing
  static/        index.html, styles.css, app.js, favicon.svg
tests/test_api.py  End-to-end tests for every tool
Dockerfile, startup.sh
```

## Run locally

```bash
python -m venv .venv && source .venv/bin/activate
pip install -r requirements.txt
./startup.sh            # http://localhost:8000
```

Tests: `pip install -r requirements-dev.txt && python -m pytest -q`

With Docker:

```bash
docker build -t anysol-pdf .
docker run -p 8000:8000 anysol-pdf
# smaller image without Office to PDF:
docker build --build-arg INSTALL_OFFICE=false -t anysol-pdf:lite .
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

### Option A: container (recommended, includes Office to PDF)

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

### Option B: Python code deploy (no Docker, no Office to PDF)

```bash
az webapp up -g anysol-pdf-rg -n anysol-pdf --runtime "PYTHON:3.13" --sku P1v3
az webapp config set -g anysol-pdf-rg -n anysol-pdf --startup-file "./startup.sh"
```

The Office to PDF tool hides itself automatically because LibreOffice isn't present.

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
