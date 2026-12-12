"""File-processing functions. Each takes input paths plus options and writes into
an output directory, returning the path of the single file to send back.

Nothing here touches a database or anything outside the per-request work dir.
"""
from __future__ import annotations

import io
import os
import re
import shutil
import subprocess
import zipfile
from pathlib import Path

import pikepdf
import pypdfium2 as pdfium
from PIL import Image, ImageOps
from pypdf import PdfReader, PdfWriter
from reportlab.lib.colors import HexColor
from reportlab.pdfgen import canvas


class ToolError(ValueError):
    """An error caused by the user's input; its message is shown to them."""


MAX_RENDER_PAGES = int(os.getenv("MAX_RENDER_PAGES", "300"))
OFFICE_TIMEOUT = int(os.getenv("OFFICE_TIMEOUT_SECONDS", "120"))


# ---------------------------------------------------------------- helpers

def open_pdf(path: Path, password: str | None = None) -> PdfReader:
    try:
        reader = PdfReader(str(path))
    except Exception as exc:  # noqa: BLE001
        raise ToolError(f"'{path.name}' is not a readable PDF.") from exc
    if reader.is_encrypted:
        if not password or not reader.decrypt(password):
            raise ToolError(
                f"'{path.name}' is password protected. Unlock it first with the Unlock PDF tool."
            )
    return reader


def parse_ranges(spec: str, total: int) -> list[list[int]]:
    """'1-3,5,8-' -> [[0,1,2],[4],[7..total-1]] (zero-based, groups kept)."""
    spec = (spec or "").replace(" ", "")
    if not spec:
        raise ToolError("Enter the pages, for example 1-3,5.")
    groups: list[list[int]] = []
    for part in spec.split(","):
        if not part:
            continue
        m = re.fullmatch(r"(\d*)-(\d*)|(\d+)", part)
        if not m:
            raise ToolError(f"'{part}' is not a valid page or range.")
        if m.group(3):
            a = b = int(m.group(3))
        else:
            a = int(m.group(1)) if m.group(1) else 1
            b = int(m.group(2)) if m.group(2) else total
        if a < 1 or b > total or a > b:
            raise ToolError(f"Range '{part}' is outside pages 1-{total}.")
        groups.append(list(range(a - 1, b)))
    if not groups:
        raise ToolError("No pages selected.")
    return groups


def flat_pages(spec: str, total: int) -> list[int]:
    if not spec or spec.strip().lower() in {"all", "*"}:
        return list(range(total))
    seen: list[int] = []
    for g in parse_ranges(spec, total):
        for p in g:
            if p not in seen:
                seen.append(p)
    return seen


def zip_files(paths: list[Path], out: Path) -> Path:
    with zipfile.ZipFile(out, "w", zipfile.ZIP_DEFLATED) as zf:
        for p in paths:
            zf.write(p, p.name)
    return out


def stem(path: Path) -> str:
    return path.stem[:80] or "file"


def write_pdf(writer: PdfWriter, out: Path) -> Path:
    with open(out, "wb") as fh:
        writer.write(fh)
    return out


# ---------------------------------------------------------------- PDF tools

def merge(files: list[Path], out_dir: Path, **_) -> Path:
    if len(files) < 2:
        raise ToolError("Add at least two PDFs to merge.")
    writer = PdfWriter()
    for f in files:
        writer.append(open_pdf(f))
    return write_pdf(writer, out_dir / "merged.pdf")


def split(files: list[Path], out_dir: Path, mode: str = "ranges", ranges: str = "",
          max_mb: str = "5", every_n: str = "2", **_) -> Path:
    src = files[0]
    reader = open_pdf(src)
    total = len(reader.pages)
    if mode in ("bookmarks", "size"):
        from .extra import split_bookmarks, split_size
        try:
            mb = float(max_mb or 5)
        except ValueError:
            raise ToolError("Enter a size in MB, for example 5.") from None
        outputs = (split_bookmarks(reader, src, out_dir) if mode == "bookmarks"
                   else split_size(reader, src, out_dir, mb))
        if len(outputs) == 1:
            return outputs[0]
        return zip_files(outputs, out_dir / f"{stem(src)}_split.zip")
    if mode == "every_n":
        try:
            n = max(1, int(every_n or 2))
        except ValueError:
            raise ToolError("Enter a whole number of pages.") from None
        groups = [list(range(i, min(i + n, total))) for i in range(0, total, n)]
    elif mode == "every":
        groups = [[i] for i in range(total)]
    elif mode == "extract":
        groups = [flat_pages(ranges, total)]
    else:
        groups = parse_ranges(ranges, total)
    outputs = []
    for g in groups:
        w = PdfWriter()
        for p in g:
            w.add_page(reader.pages[p])
        label = f"{g[0] + 1}" if len(g) == 1 else f"{g[0] + 1}-{g[-1] + 1}"
        outputs.append(write_pdf(w, out_dir / f"{stem(src)}_pages_{label}.pdf"))
    if len(outputs) == 1:
        return outputs[0]
    return zip_files(outputs, out_dir / f"{stem(src)}_split.zip")


def rotate(files: list[Path], out_dir: Path, angle: str = "90", pages: str = "all", **_) -> Path:
    src = files[0]
    reader = open_pdf(src)
    deg = int(angle)
    if deg not in (90, 180, 270):
        raise ToolError("Angle must be 90, 180 or 270.")
    targets = set(flat_pages(pages, len(reader.pages)))
    w = PdfWriter(clone_from=reader)
    for i, page in enumerate(w.pages):
        if i in targets:
            page.rotate(deg)
    return write_pdf(w, out_dir / f"{stem(src)}_rotated.pdf")


def reorder(files: list[Path], out_dir: Path, order: str = "", **_) -> Path:
    src = files[0]
    reader = open_pdf(src)
    total = len(reader.pages)
    seq = [p for g in parse_ranges(order, total) for p in g]
    w = PdfWriter()
    for p in seq:
        w.add_page(reader.pages[p])
    return write_pdf(w, out_dir / f"{stem(src)}_reordered.pdf")


def remove_pages(files: list[Path], out_dir: Path, pages: str = "", **_) -> Path:
    src = files[0]
    reader = open_pdf(src)
    total = len(reader.pages)
    drop = set(flat_pages(pages, total)) if pages.strip() else set()
    if not drop:
        raise ToolError("Enter the pages to remove.")
    if len(drop) >= total:
        raise ToolError("You can't remove every page.")
    w = PdfWriter()
    for i in range(total):
        if i not in drop:
            w.add_page(reader.pages[i])
    return write_pdf(w, out_dir / f"{stem(src)}_trimmed.pdf")


def _overlay(width: float, height: float, draw) -> "PdfReader":
    buf = io.BytesIO()
    c = canvas.Canvas(buf, pagesize=(width, height))
    draw(c, width, height)
    c.save()
    buf.seek(0)
    return PdfReader(buf).pages[0]


def page_numbers(
    files: list[Path], out_dir: Path, position: str = "bottom-center", start: str = "1",
    template: str = "Page {n} of {total}", font_size: str = "11", **_,
) -> Path:
    src = files[0]
    reader = open_pdf(src)
    total = len(reader.pages)
    first = int(start or 1)
    size = max(6, min(48, int(font_size or 11)))
    template = (template or "{n}")[:60]
    w = PdfWriter(clone_from=reader)
    for i, page in enumerate(w.pages):
        box = page.mediabox
        pw, ph = float(box.width), float(box.height)
        text = template.replace("{n}", str(first + i)).replace("{total}", str(total + first - 1))
        vert, horiz = (position.split("-") + ["center"])[:2]

        def draw(c, W, H, text=text, vert=vert, horiz=horiz):
            c.setFont("Helvetica", size)
            c.setFillColor(HexColor("#333333"))
            y = H - 24 - size if vert == "top" else 24
            if horiz == "left":
                c.drawString(36, y, text)
            elif horiz == "right":
                c.drawRightString(W - 36, y, text)
            else:
                c.drawCentredString(W / 2, y, text)

        ov = _overlay(pw, ph, draw)
        # Account for pages whose mediabox doesn't start at 0,0
        page.merge_translated_page(ov, float(box.left), float(box.bottom))
    return write_pdf(w, out_dir / f"{stem(src)}_numbered.pdf")


def watermark(
    files: list[Path], out_dir: Path, text: str = "CONFIDENTIAL", opacity: str = "0.15",
    font_size: str = "60", color: str = "#d32f2f", angle: str = "45", **_,
) -> Path:
    src = files[0]
    reader = open_pdf(src)
    text = (text or "").strip()[:80]
    if not text:
        raise ToolError("Enter watermark text.")
    alpha = max(0.02, min(1.0, float(opacity or 0.15)))
    size = max(8, min(200, int(font_size or 60)))
    rot = float(angle or 45)
    if not re.fullmatch(r"#[0-9a-fA-F]{6}", color or ""):
        color = "#d32f2f"
    w = PdfWriter(clone_from=reader)
    cache: dict[tuple[float, float], object] = {}
    for page in w.pages:
        box = page.mediabox
        key = (float(box.width), float(box.height))
        if key not in cache:
            def draw(c, W, H):
                c.saveState()
                c.setFillColor(HexColor(color), alpha=alpha)
                c.setFont("Helvetica-Bold", size)
                c.translate(W / 2, H / 2)
                c.rotate(rot)
                c.drawCentredString(0, -size / 3, text)
                c.restoreState()
            cache[key] = _overlay(*key, draw)
        page.merge_translated_page(cache[key], float(box.left), float(box.bottom))
    return write_pdf(w, out_dir / f"{stem(src)}_watermarked.pdf")


def compress(files: list[Path], out_dir: Path, level: str = "recommended", **_) -> Path:
    src = files[0]
    settings = {
        "low": (85, 2400),          # light: keep quality
        "recommended": (70, 1600),
        "extreme": (45, 1000),
    }.get(level, (70, 1600))
    quality, max_dim = settings
    out = out_dir / f"{stem(src)}_compressed.pdf"
    try:
        pdf = pikepdf.open(src)
    except pikepdf.PasswordError as exc:
        raise ToolError("This PDF is password protected. Unlock it first.") from exc
    except Exception as exc:  # noqa: BLE001
        raise ToolError(f"'{src.name}' is not a readable PDF.") from exc
    with pdf:
        seen: set[tuple[int, int]] = set()
        for page in pdf.pages:
            for _name, raw in page.get_images().items():
                if raw.objgen in seen:
                    continue
                seen.add(raw.objgen)
                _recompress_image(raw, quality, max_dim)
        pdf.remove_unreferenced_resources()
        pdf.save(
            out, compress_streams=True, recompress_flate=True,
            object_stream_mode=pikepdf.ObjectStreamMode.generate,
        )
    # Never hand back something bigger than what came in.
    if out.stat().st_size >= src.stat().st_size:
        shutil.copyfile(src, out)
    return out


def _recompress_image(raw: pikepdf.Object, quality: int, max_dim: int) -> None:
    try:
        if raw.get("/ImageMask") or raw.get("/SMask") is not None or raw.get("/Mask") is not None:
            return  # transparency: leave untouched to avoid visual damage
        pimg = pikepdf.PdfImage(raw)
        if pimg.bits_per_component != 8:
            return
        img = pimg.as_pil_image()
        if img.mode not in ("RGB", "L"):
            img = img.convert("RGB")
        if max(img.size) > max_dim:
            img.thumbnail((max_dim, max_dim), Image.LANCZOS)
        buf = io.BytesIO()
        img.save(buf, "JPEG", quality=quality, optimize=True)
        data = buf.getvalue()
        if len(data) >= len(raw.read_raw_bytes()):
            return
        raw.write(data, filter=pikepdf.Name.DCTDecode)
        raw.Width, raw.Height = img.size
        raw.ColorSpace = pikepdf.Name.DeviceGray if img.mode == "L" else pikepdf.Name.DeviceRGB
        raw.BitsPerComponent = 8
        for k in ("/DecodeParms", "/Decode"):
            if k in raw:
                del raw[k]
    except Exception:  # noqa: BLE001 - unsupported image types are skipped
        return


def protect(files: list[Path], out_dir: Path, password: str = "", **_) -> Path:
    src = files[0]
    if len(password or "") < 4:
        raise ToolError("Use a password of at least 4 characters.")
    try:
        pdf = pikepdf.open(src)
    except pikepdf.PasswordError as exc:
        raise ToolError("This PDF already has a password.") from exc
    except Exception as exc:  # noqa: BLE001
        raise ToolError(f"'{src.name}' is not a readable PDF.") from exc
    out = out_dir / f"{stem(src)}_protected.pdf"
    with pdf:
        pdf.save(out, encryption=pikepdf.Encryption(owner=password, user=password, R=6))
    return out


def unlock(files: list[Path], out_dir: Path, password: str = "", **_) -> Path:
    src = files[0]
    try:
        pdf = pikepdf.open(src, password=password or "")
    except pikepdf.PasswordError as exc:
        raise ToolError("That password is not correct.") from exc
    except Exception as exc:  # noqa: BLE001
        raise ToolError(f"'{src.name}' is not a readable PDF.") from exc
    out = out_dir / f"{stem(src)}_unlocked.pdf"
    with pdf:
        pdf.save(out)
    return out


def pdf_to_text(files: list[Path], out_dir: Path, **_) -> Path:
    src = files[0]
    reader = open_pdf(src)
    out = out_dir / f"{stem(src)}.txt"
    with open(out, "w", encoding="utf-8") as fh:
        for i, page in enumerate(reader.pages, 1):
            fh.write(f"----- Page {i} -----\n")
            fh.write((page.extract_text() or "").strip() + "\n\n")
    return out


# ---------------------------------------------------------------- image tools

def pdf_to_image(files: list[Path], out_dir: Path, fmt: str = "jpg", dpi: str = "150", **_) -> Path:
    src = files[0]
    open_pdf(src)  # friendly error for encrypted / broken files
    scale = max(36, min(300, int(dpi or 150))) / 72
    ext = "png" if fmt == "png" else "jpg"
    doc = pdfium.PdfDocument(str(src))
    try:
        n = len(doc)
        if n > MAX_RENDER_PAGES:
            raise ToolError(f"This PDF has {n} pages; the limit is {MAX_RENDER_PAGES}.")
        outputs = []
        for i in range(n):
            img = doc[i].render(scale=scale).to_pil()
            p = out_dir / f"{stem(src)}_page_{i + 1:03d}.{ext}"
            if ext == "jpg":
                img.convert("RGB").save(p, "JPEG", quality=88)
            else:
                img.save(p, "PNG", optimize=True)
            outputs.append(p)
    finally:
        doc.close()
    if len(outputs) == 1:
        return outputs[0]
    return zip_files(outputs, out_dir / f"{stem(src)}_images.zip")


PAGE_SIZES = {"a4": (595.28, 841.89), "letter": (612, 792)}


def image_to_pdf(
    files: list[Path], out_dir: Path, page_size: str = "fit", orientation: str = "auto",
    margin: str = "none", **_,
) -> Path:
    if not files:
        raise ToolError("Add at least one image.")
    margin_pt = {"none": 0, "small": 18, "large": 48}.get(margin, 0)
    out = out_dir / ("images.pdf" if len(files) > 1 else f"{stem(files[0])}.pdf")
    c = None
    for f in files:
        img = _open_image(f)
        img = ImageOps.exif_transpose(img)
        if img.mode not in ("RGB", "L"):
            bg = Image.new("RGB", img.size, "white")
            bg.paste(img, mask=img.convert("RGBA").split()[-1])
            img = bg
        iw, ih = img.size
        if page_size in PAGE_SIZES:
            pw, ph = PAGE_SIZES[page_size]
            landscape = orientation == "landscape" or (orientation == "auto" and iw > ih)
            if landscape:
                pw, ph = ph, pw
        else:
            # 'fit': page is the image at 96 dpi plus margins
            pw, ph = iw * 72 / 96 + 2 * margin_pt, ih * 72 / 96 + 2 * margin_pt
        if c is None:
            c = canvas.Canvas(str(out), pagesize=(pw, ph))
        else:
            c.setPageSize((pw, ph))
        aw, ah = pw - 2 * margin_pt, ph - 2 * margin_pt
        s = min(aw / iw, ah / ih)
        dw, dh = iw * s, ih * s
        buf = io.BytesIO()
        img.save(buf, "JPEG", quality=92)
        buf.seek(0)
        from reportlab.lib.utils import ImageReader
        c.drawImage(ImageReader(buf), (pw - dw) / 2, (ph - dh) / 2, dw, dh)
        c.showPage()
    c.save()
    return out


def _open_image(path: Path) -> Image.Image:
    try:
        img = Image.open(path)
        img.load()
        return img
    except Image.DecompressionBombError as exc:
        raise ToolError(f"'{path.name}' is too large to process.") from exc
    except Exception as exc:  # noqa: BLE001
        raise ToolError(f"'{path.name}' is not a supported image.") from exc


def _save_image(img: Image.Image, path: Path, fmt: str, quality: int) -> None:
    if fmt == "jpg":
        if img.mode not in ("RGB", "L"):
            bg = Image.new("RGB", img.size, "white")
            rgba = img.convert("RGBA")
            bg.paste(rgba, mask=rgba.split()[-1])
            img = bg
        img.save(path, "JPEG", quality=quality, optimize=True, progressive=True)
    elif fmt == "webp":
        img.save(path, "WEBP", quality=quality, method=6)
    else:
        if img.mode == "CMYK":
            img = img.convert("RGB")
        img.save(path, "PNG", optimize=True)


def _image_batch(files: list[Path], out_dir: Path, suffix: str, fn) -> Path:
    outputs = []
    for f in files:
        img = ImageOps.exif_transpose(_open_image(f))
        outputs.append(fn(img, f))
    if len(outputs) == 1:
        return outputs[0]
    return zip_files(outputs, out_dir / f"images_{suffix}.zip")


def _src_fmt(f: Path) -> str:
    e = f.suffix.lower().lstrip(".")
    return {"jpeg": "jpg"}.get(e, e) if e in {"jpg", "jpeg", "png", "webp"} else "jpg"


def compress_image(files: list[Path], out_dir: Path, quality: str = "70", **_) -> Path:
    q = max(10, min(95, int(quality or 70)))

    def fn(img, f):
        fmt = _src_fmt(f)
        p = out_dir / f"{stem(f)}_compressed.{fmt}"
        if fmt == "png":
            # Lossy palette reduction is what actually shrinks PNGs.
            img = img.convert("RGBA").quantize(colors=max(16, int(256 * q / 95)), method=Image.FASTOCTREE)
        _save_image(img, p, fmt, q)
        if p.stat().st_size >= f.stat().st_size:
            shutil.copyfile(f, p)
        return p

    return _image_batch(files, out_dir, "compressed", fn)


def resize_image(
    files: list[Path], out_dir: Path, width: str = "", height: str = "", percent: str = "",
    by: str = "percent", **_,
) -> Path:
    if by == "pixels":
        percent = ""
    else:
        width = height = ""
    w = int(width) if str(width).strip() else None
    h = int(height) if str(height).strip() else None
    pct = float(percent) if str(percent).strip() else None
    if not (w or h or pct):
        raise ToolError("Enter a width, a height or a percentage.")
    for v in (w, h):
        if v is not None and not 1 <= v <= 20000:
            raise ToolError("Width and height must be between 1 and 20000 pixels.")

    def fn(img, f):
        iw, ih = img.size
        if pct:
            nw, nh = round(iw * pct / 100), round(ih * pct / 100)
        elif w and h:
            nw, nh = w, h
        elif w:
            nw, nh = w, round(ih * w / iw)
        else:
            nw, nh = round(iw * h / ih), h
        nw, nh = max(1, nw), max(1, nh)
        if nw * nh > 100_000_000:
            raise ToolError("The resized image would be too large.")
        fmt = _src_fmt(f)
        p = out_dir / f"{stem(f)}_{nw}x{nh}.{fmt}"
        _save_image(img.resize((nw, nh), Image.LANCZOS), p, fmt, 90)
        return p

    return _image_batch(files, out_dir, "resized", fn)


def convert_image(files: list[Path], out_dir: Path, to: str = "jpg", **_) -> Path:
    fmt = to if to in {"jpg", "png", "webp"} else "jpg"

    def fn(img, f):
        p = out_dir / f"{stem(f)}.{fmt}"
        if p.exists():
            p = out_dir / f"{stem(f)}_converted.{fmt}"
        _save_image(img, p, fmt, 90)
        return p

    return _image_batch(files, out_dir, fmt, fn)


# ---------------------------------------------------------------- office

def office_available() -> bool:
    return shutil.which("soffice") is not None


def office_to_pdf(files: list[Path], out_dir: Path, **_) -> Path:
    if not office_available():
        raise ToolError("Office conversion is not installed on this server.")
    outputs = []
    for f in files:
        profile = out_dir / "lo_profile"
        conv_dir = out_dir / "converted"
        conv_dir.mkdir(exist_ok=True)
        cmd = [
            "soffice", f"-env:UserInstallation=file://{profile}",
            "--headless", "--norestore", "--nolockcheck",
            "--convert-to", "pdf", "--outdir", str(conv_dir), str(f),
        ]
        try:
            subprocess.run(cmd, check=True, timeout=OFFICE_TIMEOUT,
                           stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
        except subprocess.TimeoutExpired as exc:
            raise ToolError(f"'{f.name}' took too long to convert.") from exc
        except subprocess.CalledProcessError as exc:
            raise ToolError(f"'{f.name}' could not be converted.") from exc
        pdf = conv_dir / f"{f.stem}.pdf"
        if not pdf.exists():
            raise ToolError(f"'{f.name}' could not be converted.")
        outputs.append(pdf)
    if len(outputs) == 1:
        return outputs[0]
    return zip_files(outputs, out_dir / "converted_pdfs.zip")
