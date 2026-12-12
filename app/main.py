"""Anysol PDF Suite: stateless PDF and image tools.

Every request gets its own temporary directory. Uploads are streamed into it,
processed, and the result is streamed back; the directory is deleted as soon as
the response has been sent (or on error). No database, no persistent storage.
"""
from __future__ import annotations

import logging
import mimetypes
import os
import re
import shutil
import tempfile
import threading
import time
from contextlib import asynccontextmanager
from pathlib import Path

from fastapi import FastAPI, HTTPException, Request
from fastapi.responses import FileResponse, JSONResponse
from fastapi.staticfiles import StaticFiles
from starlette.background import BackgroundTask
from starlette.datastructures import UploadFile

from .extra import read_form_fields, read_metadata
from .processing import ToolError
from .tools import BY_ID, available, public_list

mimetypes.add_type("text/javascript", ".mjs")
mimetypes.add_type("application/wasm", ".wasm")

APP_NAME = os.getenv("APP_NAME", "Anysol PDF Suite")
MAX_UPLOAD_MB = int(os.getenv("MAX_UPLOAD_MB", "100"))
MAX_FILES = int(os.getenv("MAX_FILES", "30"))
MAX_CONCURRENT_JOBS = int(os.getenv("MAX_CONCURRENT_JOBS", "4"))
TEMP_ROOT = Path(os.getenv("TEMP_DIR", tempfile.gettempdir())) / "anysol-jobs"
STALE_AFTER_SECONDS = int(os.getenv("STALE_JOB_SECONDS", "900"))

TEMP_ROOT.mkdir(parents=True, exist_ok=True)
log = logging.getLogger("anysol")
logging.basicConfig(level=os.getenv("LOG_LEVEL", "INFO"))

@asynccontextmanager
async def lifespan(_app):
    sweep_stale()
    threading.Thread(target=_sweeper, daemon=True).start()
    yield


app = FastAPI(title=APP_NAME, docs_url=None, redoc_url=None, lifespan=lifespan)
_jobs = threading.BoundedSemaphore(MAX_CONCURRENT_JOBS)
STATIC = Path(__file__).parent / "static"


def safe_name(name: str) -> str:
    name = os.path.basename(name or "file").replace("\x00", "")
    name = re.sub(r"[^\w.\- ()]+", "_", name).strip(" .")
    return name[:120] or "file"


def cleanup(path: Path) -> None:
    shutil.rmtree(path, ignore_errors=True)


def sweep_stale() -> None:
    """Safety net: remove job dirs left behind by a crash or killed worker."""
    now = time.time()
    for d in TEMP_ROOT.iterdir():
        try:
            if now - d.stat().st_mtime > STALE_AFTER_SECONDS:
                cleanup(d)
        except FileNotFoundError:
            pass


def _sweeper() -> None:
    while True:
        try:
            sweep_stale()
        except Exception:  # noqa: BLE001
            log.exception("temp sweep failed")
        time.sleep(300)


@app.middleware("http")
async def security_headers(request: Request, call_next):
    resp = await call_next(request)
    resp.headers.setdefault("X-Content-Type-Options", "nosniff")
    resp.headers.setdefault("Referrer-Policy", "same-origin")
    resp.headers.setdefault("X-Frame-Options", "DENY")
    return resp


@app.get("/healthz")
def health():
    return {"status": "ok"}


@app.get("/api/config")
def config():
    return {"app_name": APP_NAME, "max_upload_mb": MAX_UPLOAD_MB, "max_files": MAX_FILES,
            "tools": public_list()}


async def _save_upload(up: UploadFile, dest: Path, budget: list[int]) -> None:
    with open(dest, "wb") as fh:
        while chunk := await up.read(1024 * 1024):
            budget[0] -= len(chunk)
            if budget[0] < 0:
                raise HTTPException(413, f"Upload is larger than {MAX_UPLOAD_MB} MB.")
            fh.write(chunk)


INSPECTORS = {"form-fields": lambda p: {"fields": read_form_fields(p)},
              "metadata": read_metadata}


@app.post("/api/inspect/{what}")
async def inspect(what: str, request: Request):
    """Read-only look at a PDF (form fields, metadata) so the UI can prefill
    its options. Same lifecycle as a tool run: temp folder, deleted at once."""
    fn = INSPECTORS.get(what)
    if not fn:
        raise HTTPException(404, "Unknown inspector.")
    work = Path(tempfile.mkdtemp(prefix="inspect-", dir=TEMP_ROOT))
    try:
        form = await request.form(max_files=1, max_fields=5)
        up = form.get("file")
        if not isinstance(up, UploadFile):
            raise HTTPException(400, "Please add a file.")
        dest = work / "in.pdf"
        await _save_upload(up, dest, [MAX_UPLOAD_MB * 1024 * 1024])
        await form.close()
        from starlette.concurrency import run_in_threadpool
        return await run_in_threadpool(fn, dest)
    except ToolError as exc:
        return JSONResponse({"error": str(exc)}, status_code=400)
    finally:
        cleanup(work)


@app.post("/api/tools/{tool_id}")
async def run_tool(tool_id: str, request: Request):
    tool = BY_ID.get(tool_id)
    if not tool or not available(tool):
        raise HTTPException(404, "Unknown tool.")

    clen = request.headers.get("content-length")
    if clen and clen.isdigit() and int(clen) > (MAX_UPLOAD_MB + 1) * 1024 * 1024:
        raise HTTPException(413, f"Upload is larger than {MAX_UPLOAD_MB} MB.")

    work = Path(tempfile.mkdtemp(prefix="job-", dir=TEMP_ROOT))
    try:
        form = await request.form(max_files=MAX_FILES + 1, max_fields=50,
                                  max_part_size=25 * 1024 * 1024)
        uploads = [v for v in form.getlist("files") if isinstance(v, UploadFile)]
        if not uploads:
            raise HTTPException(400, "Please add a file.")
        if len(uploads) > MAX_FILES:
            raise HTTPException(400, f"You can upload at most {MAX_FILES} files at once.")
        if not tool.get("multiple") and len(uploads) > 1:
            uploads = uploads[:1]

        in_dir, out_dir = work / "in", work / "out"
        in_dir.mkdir()
        out_dir.mkdir()
        budget = [MAX_UPLOAD_MB * 1024 * 1024]
        paths: list[Path] = []
        for i, up in enumerate(uploads):
            name = safe_name(up.filename)
            ext = Path(name).suffix.lower()
            if ext not in tool["accept"]:
                raise HTTPException(400, f"'{name}' isn't a supported file type for {tool['name']}.")
            dest = in_dir / f"{i:03d}_{name}"
            await _save_upload(up, dest, budget)
            # Keep the original name (minus our ordering prefix) for output naming.
            final = in_dir / f"{i:03d}" / name
            final.parent.mkdir()
            dest.rename(final)
            paths.append(final)

        opts = {k: v for k, v in form.items() if k != "files" and isinstance(v, str)}
        for o in tool["options"]:
            opts.setdefault(o["name"], o["default"])
        await form.close()

        from starlette.concurrency import run_in_threadpool

        def job():
            with _jobs:
                return tool["fn"](paths, out_dir, **opts)

        result: Path = await run_in_threadpool(job)
    except ToolError as exc:
        cleanup(work)
        return JSONResponse({"error": str(exc)}, status_code=400)
    except HTTPException:
        cleanup(work)
        raise
    except Exception:  # noqa: BLE001
        cleanup(work)
        log.exception("tool %s failed", tool_id)
        return JSONResponse({"error": "Something went wrong while processing your file."},
                            status_code=500)

    media = mimetypes.guess_type(result.name)[0] or "application/octet-stream"
    return FileResponse(result, media_type=media, filename=result.name,
                        background=BackgroundTask(cleanup, work),
                        headers={"Cache-Control": "no-store"})


app.mount("/", StaticFiles(directory=STATIC, html=True), name="static")
