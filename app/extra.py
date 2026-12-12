"""Second set of tools: page layout, clean-up, conversions to Office formats,
OCR, forms and the visual editor / organizer back ends."""
from __future__ import annotations

import base64
import copy
import datetime as dt
import io
import json
import os
import re
import shutil
import subprocess
from pathlib import Path

import pikepdf
import pypdfium2 as pdfium
from PIL import Image
from pypdf import PdfReader, PdfWriter, Transformation
from pypdf.generic import NameObject, RectangleObject
from reportlab.lib.colors import HexColor
from reportlab.lib.utils import ImageReader
from reportlab.pdfgen import canvas

from .processing import (
    MAX_RENDER_PAGES, ToolError, _overlay, flat_pages, office_to_pdf, open_pdf, stem,
    write_pdf, zip_files,
)

MM = 72 / 25.4
SIZES = {
    "a3": (841.89, 1190.55), "a4": (595.28, 841.89), "a5": (419.53, 595.28),
    "letter": (612, 792), "legal": (612, 1008),
}
OCR_TIMEOUT = int(os.getenv("OCR_TIMEOUT_SECONDS", "90"))


def _num(v, default=0.0, lo=None, hi=None):
    try:
        x = float(v)
    except (TypeError, ValueError):
        x = default
    if lo is not None:
        x = max(lo, x)
    if hi is not None:
        x = min(hi, x)
    return x


def _pikeopen(src: Path, password: str = "") -> pikepdf.Pdf:
    try:
        return pikepdf.open(src, password=password)
    except pikepdf.PasswordError as exc:
        raise ToolError("This PDF is password protected. Unlock it first.") from exc
    except Exception as exc:  # noqa: BLE001
        raise ToolError(f"'{src.name}' is not a readable PDF.") from exc


def _normalized_writer(reader: PdfReader) -> PdfWriter:
    """Clone with page rotation baked into content, so that what a viewer shows
    is the page's own coordinate system."""
    w = PdfWriter(clone_from=reader)
    for page in w.pages:
        if page.rotation % 360:
            page.transfer_rotation_to_content()
    return w


# ---------------------------------------------------------------- organize

def alternate_mix(files, out_dir, reverse_second="no", **_):
    if len(files) < 2:
        raise ToolError("Add at least two PDFs to mix.")
    readers = [open_pdf(f) for f in files]
    seqs = [list(r.pages) for r in readers]
    if reverse_second == "yes":
        seqs[1] = seqs[1][::-1]
    w = PdfWriter()
    for i in range(max(len(s) for s in seqs)):
        for s in seqs:
            if i < len(s):
                w.add_page(s[i])
    return write_pdf(w, out_dir / "mixed.pdf")


def crop(files, out_dir, mode="auto", top="10", right="10", bottom="10", left="10",
         pages="all", **_):
    src = files[0]
    reader = open_pdf(src)
    w = _normalized_writer(reader)
    targets = set(flat_pages(pages, len(w.pages)))
    doc = pdfium.PdfDocument(str(src)) if mode == "auto" else None
    try:
        for i, page in enumerate(w.pages):
            if i not in targets:
                continue
            box = page.cropbox
            l, b, r, t = (float(box.left), float(box.bottom), float(box.right), float(box.top))
            if mode == "auto":
                bbox = _content_bbox(doc[i], reader.pages[i].rotation)
                if not bbox:
                    continue
                fx0, fy0, fx1, fy1 = bbox  # fractions of the displayed page, origin top-left
                pad = 6
                W, H = r - l, t - b
                nl, nr = l + fx0 * W - pad, l + fx1 * W + pad
                nt, nb = t - fy0 * H + pad, t - fy1 * H - pad
                l, r, b, t = max(l, nl), min(r, nr), max(b, nb), min(t, nt)
            else:
                l += _num(left, 0, 0) * MM
                r -= _num(right, 0, 0) * MM
                b += _num(bottom, 0, 0) * MM
                t -= _num(top, 0, 0) * MM
                if r - l < 20 or t - b < 20:
                    raise ToolError("Those margins would crop away the whole page.")
            rect = RectangleObject([l, b, r, t])
            page.cropbox = rect
            page.mediabox = rect
            if "/TrimBox" in page:
                del page["/TrimBox"]
            if "/BleedBox" in page:
                del page["/BleedBox"]
    finally:
        if doc:
            doc.close()
    return write_pdf(w, out_dir / f"{stem(src)}_cropped.pdf")


def _content_bbox(pdf_page, _rotation):
    # pdfium applies the page's /Rotate when rendering, so the bitmap is in the
    # same orientation as the normalized (rotation baked in) page.
    img = pdf_page.render(scale=0.5).to_pil().convert("L")
    mask = img.point(lambda v: 255 if v < 245 else 0)
    bb = mask.getbbox()
    if not bb:
        return None
    W, H = img.size
    return bb[0] / W, bb[1] / H, bb[2] / W, bb[3] / H


def _target_size(size, orientation, src_w, src_h):
    tw, th = SIZES.get(size, SIZES["a4"])
    landscape = orientation == "landscape" or (orientation == "auto" and src_w > src_h)
    return (th, tw) if landscape else (tw, th)


def resize_pages(files, out_dir, size="a4", orientation="auto", **_):
    src = files[0]
    reader = open_pdf(src)
    norm = _normalized_writer(reader)
    w = PdfWriter()
    for page in norm.pages:
        box = page.cropbox
        sw, sh = float(box.width), float(box.height)
        tw, th = _target_size(size, orientation, sw, sh)
        s = min(tw / sw, th / sh)
        tx = (tw - sw * s) / 2 - float(box.left) * s
        ty = (th - sh * s) / 2 - float(box.bottom) * s
        new = w.add_blank_page(tw, th)
        new.merge_transformed_page(page, Transformation().scale(s).translate(tx, ty))
    return write_pdf(w, out_dir / f"{stem(src)}_{size}.pdf")


def nup(files, out_dir, per_sheet="2", size="a4", orientation="auto", border="no", **_):
    src = files[0]
    reader = open_pdf(src)
    norm = _normalized_writer(reader)
    n = int(per_sheet) if per_sheet in {"2", "4", "6", "9"} else 2
    cols, rows = {2: (2, 1), 4: (2, 2), 6: (3, 2), 9: (3, 3)}[n]
    first = norm.pages[0].cropbox
    pw, ph = float(first.width), float(first.height)
    if orientation == "auto":
        # pick the sheet orientation that makes cells closest to page shape
        portrait = SIZES.get(size, SIZES["a4"])
        best = None
        for sw, sh in (portrait, portrait[::-1]):
            for c, r in ((cols, rows), (rows, cols)):
                cell = min((sw / c) / pw, (sh / r) / ph)
                if best is None or cell > best[0]:
                    best = (cell, sw, sh, c, r)
        _, SW, SH, cols, rows = best
    else:
        SW, SH = _target_size(size, orientation, 1, 0 if orientation == "landscape" else 2)
        if SW > SH and rows > cols:
            cols, rows = rows, cols
    margin, gap = 18, 10
    cw = (SW - 2 * margin - gap * (cols - 1)) / cols
    ch = (SH - 2 * margin - gap * (rows - 1)) / rows
    w = PdfWriter()
    pages = list(norm.pages)
    for start in range(0, len(pages), n):
        sheet = w.add_blank_page(SW, SH)
        for k, page in enumerate(pages[start:start + n]):
            c, r = k % cols, k // cols
            box = page.cropbox
            bw, bh = float(box.width), float(box.height)
            s = min(cw / bw, ch / bh)
            x0 = margin + c * (cw + gap) + (cw - bw * s) / 2
            y0 = SH - margin - (r + 1) * ch - r * gap + (ch - bh * s) / 2
            sheet.merge_transformed_page(
                page, Transformation().translate(-float(box.left), -float(box.bottom)).scale(s).translate(x0, y0))
            if border == "yes":
                def draw(cv, W, H, x0=x0, y0=y0, bw=bw * s, bh=bh * s):
                    cv.setStrokeColor(HexColor("#999999"))
                    cv.setLineWidth(0.5)
                    cv.rect(x0, y0, bw, bh)
                sheet.merge_page(_overlay(SW, SH, draw))
    return write_pdf(w, out_dir / f"{stem(src)}_{n}-up.pdf")


def split_half(files, out_dir, direction="vertical", **_):
    src = files[0]
    reader = open_pdf(src)
    norm = _normalized_writer(reader)
    buf = io.BytesIO()
    norm.write(buf)
    w = PdfWriter()
    for i in range(len(norm.pages)):
        for half in (0, 1):
            # Re-read for each half so the two halves are independent objects.
            buf.seek(0)
            page = PdfReader(buf).pages[i]
            box = page.cropbox
            l, b, r, t = float(box.left), float(box.bottom), float(box.right), float(box.top)
            if direction == "vertical":
                mid = (l + r) / 2
                rect = [l, b, mid, t] if half == 0 else [mid, b, r, t]
            else:
                mid = (b + t) / 2
                rect = [l, mid, r, t] if half == 0 else [l, b, r, mid]
            added = w.add_page(page)
            added.mediabox = RectangleObject(rect)
            added.cropbox = RectangleObject(rect)
    w.compress_identical_objects()
    return write_pdf(w, out_dir / f"{stem(src)}_halves.pdf")


def split_bookmarks(reader: PdfReader, src: Path, out_dir: Path) -> list[Path]:
    marks = []
    for item in reader.outline:
        if isinstance(item, list):
            continue
        try:
            marks.append((reader.get_destination_page_number(item), str(item.title)))
        except Exception:  # noqa: BLE001
            continue
    marks = sorted({p: t for p, t in marks}.items())
    if not marks:
        raise ToolError("This PDF has no bookmarks to split by.")
    if marks[0][0] != 0:
        marks.insert(0, (0, "Start"))
    total = len(reader.pages)
    outs = []
    for k, (p, title) in enumerate(marks):
        end = marks[k + 1][0] if k + 1 < len(marks) else total
        w = PdfWriter()
        for i in range(p, end):
            w.add_page(reader.pages[i])
        safe = re.sub(r"[^\w\- ]+", "_", title).strip()[:50] or f"part{k + 1}"
        outs.append(write_pdf(w, out_dir / f"{k + 1:02d}_{safe}.pdf"))
    return outs


def split_size(reader: PdfReader, src: Path, out_dir: Path, max_mb: float) -> list[Path]:
    limit = max(0.1, max_mb) * 1024 * 1024
    outs, cur, part = [], [], 1

    def size_of(idx):
        w = PdfWriter()
        for i in idx:
            w.add_page(reader.pages[i])
        b = io.BytesIO()
        w.write(b)
        return b.tell()

    for i in range(len(reader.pages)):
        if cur and size_of(cur + [i]) > limit:
            outs.append(cur)
            cur = []
        cur.append(i)
    if cur:
        outs.append(cur)
    paths = []
    for idx in outs:
        w = PdfWriter()
        for i in idx:
            w.add_page(reader.pages[i])
        paths.append(write_pdf(w, out_dir / f"{stem(src)}_part{part:02d}.pdf"))
        part += 1
    return paths


# ---------------------------------------------------------------- edit / clean up

def _fill_tokens(text, n, total, filename, bates):
    today = dt.date.today().isoformat()
    return (text.replace("{n}", str(n)).replace("{total}", str(total))
            .replace("{date}", today).replace("{filename}", filename).replace("{bates}", bates))


def header_footer(files, out_dir, header_left="", header_center="", header_right="",
                  footer_left="", footer_center="", footer_right="Page {n} of {total}",
                  font_size="10", color="#333333", start="1", bates_prefix="", bates_start="1",
                  bates_digits="6", pages="all", **_):
    src = files[0]
    reader = open_pdf(src)
    w = _normalized_writer(reader)
    total = len(w.pages)
    size = _num(font_size, 10, 6, 36)
    first = int(_num(start, 1, 0))
    b0, bd = int(_num(bates_start, 1, 0)), int(_num(bates_digits, 6, 1, 12))
    if not re.fullmatch(r"#[0-9a-fA-F]{6}", color or ""):
        color = "#333333"
    slots = {
        ("top", "left"): header_left, ("top", "center"): header_center, ("top", "right"): header_right,
        ("bottom", "left"): footer_left, ("bottom", "center"): footer_center,
        ("bottom", "right"): footer_right,
    }
    if not any((v or "").strip() for v in slots.values()):
        raise ToolError("Enter some header or footer text.")
    targets = set(flat_pages(pages, total))
    for i, page in enumerate(w.pages):
        if i not in targets:
            continue
        box = page.cropbox
        bates = f"{bates_prefix}{str(b0 + i).zfill(bd)}"
        texts = {k: _fill_tokens((v or "")[:120], first + i, total + first - 1, src.name, bates)
                 for k, v in slots.items() if (v or "").strip()}

        def draw(c, W, H, texts=texts):
            c.setFont("Helvetica", size)
            c.setFillColor(HexColor(color))
            for (vert, horiz), txt in texts.items():
                y = H - 22 - size if vert == "top" else 22
                if horiz == "left":
                    c.drawString(36, y, txt)
                elif horiz == "right":
                    c.drawRightString(W - 36, y, txt)
                else:
                    c.drawCentredString(W / 2, y, txt)

        page.merge_translated_page(_overlay(float(box.width), float(box.height), draw),
                                   float(box.left), float(box.bottom))
    return write_pdf(w, out_dir / f"{stem(src)}_header_footer.pdf")


_GRAY_OPS = {"rg": "g", "RG": "G", "k": "g", "K": "G"}


def _to_gray(ops):
    out = []
    for operands, op in ops:
        name = str(op)
        if name in ("rg", "RG") and len(operands) == 3:
            r, g, b = (float(x) for x in operands)
            out.append(([0.299 * r + 0.587 * g + 0.114 * b], pikepdf.Operator(_GRAY_OPS[name])))
        elif name in ("k", "K") and len(operands) == 4:
            c, m, y, k = (float(x) for x in operands)
            r, g, b = ((1 - c) * (1 - k), (1 - m) * (1 - k), (1 - y) * (1 - k))
            out.append(([0.299 * r + 0.587 * g + 0.114 * b], pikepdf.Operator(_GRAY_OPS[name])))
        elif name in ("sc", "scn", "SC", "SCN") and len(operands) in (3, 4) and all(
                isinstance(x, (int, float, pikepdf.Object)) and not isinstance(x, pikepdf.Name)
                for x in operands):
            vals = [float(x) for x in operands]
            if len(vals) == 3:
                lum = 0.299 * vals[0] + 0.587 * vals[1] + 0.114 * vals[2]
            else:
                c, m, y, k = vals
                lum = 0.299 * (1 - c) * (1 - k) + 0.587 * (1 - m) * (1 - k) + 0.114 * (1 - y) * (1 - k)
            gop = "G" if name.isupper() else "g"
            out.append(([lum], pikepdf.Operator(gop)))
        elif name in ("cs", "CS"):
            # switch to gray colour space unless it's a pattern
            if operands and str(operands[0]) == "/Pattern":
                out.append((operands, op))
            else:
                out.append(([pikepdf.Name.DeviceGray], op))
        else:
            out.append((operands, op))
    return out


def grayscale(files, out_dir, **_):
    src = files[0]
    pdf = _pikeopen(src)
    out = out_dir / f"{stem(src)}_grayscale.pdf"
    with pdf:
        seen = set()

        def fix_stream_owner(owner):
            try:
                ops = pikepdf.parse_content_stream(owner)
            except Exception:  # noqa: BLE001
                return
            data = pikepdf.unparse_content_stream(_to_gray(ops))
            if isinstance(owner, pikepdf.Page):
                owner.obj.Contents = pdf.make_stream(data)
            else:
                owner.write(data)

        def walk_resources(res):
            if res is None:
                return
            xobjs = res.get("/XObject")
            if xobjs is None:
                return
            for _, xo in xobjs.items():
                if xo.objgen in seen and xo.objgen != (0, 0):
                    continue
                seen.add(xo.objgen)
                sub = xo.get("/Subtype")
                if sub == "/Image":
                    _gray_image(xo)
                elif sub == "/Form":
                    fix_stream_owner(xo)
                    walk_resources(xo.get("/Resources"))

        for page in pdf.pages:
            fix_stream_owner(page)
            walk_resources(page.obj.get("/Resources"))
            annots = page.obj.get("/Annots")
            if annots is not None:
                for a in annots:
                    ap = a.get("/AP")
                    if ap is not None and isinstance(ap.get("/N"), pikepdf.Stream):
                        fix_stream_owner(ap.N)
                        walk_resources(ap.N.get("/Resources"))
        pdf.save(out, compress_streams=True)
    return out


def _gray_image(raw):
    try:
        if raw.get("/ImageMask"):
            return
        pimg = pikepdf.PdfImage(raw)
        if pimg.colorspace == "/DeviceGray" or pimg.bits_per_component != 8:
            return
        img = pimg.as_pil_image().convert("L")
        buf = io.BytesIO()
        if raw.get("/Filter") == "/DCTDecode":
            img.save(buf, "JPEG", quality=85)
            raw.write(buf.getvalue(), filter=pikepdf.Name.DCTDecode)
        else:
            import zlib
            raw.write(zlib.compress(img.tobytes()), filter=pikepdf.Name.FlateDecode)
        raw.ColorSpace = pikepdf.Name.DeviceGray
        raw.BitsPerComponent = 8
        for k in ("/DecodeParms", "/Decode"):
            if k in raw:
                del raw[k]
    except Exception:  # noqa: BLE001
        return


def flatten(files, out_dir, **_):
    src = files[0]
    pdf = _pikeopen(src)
    out = out_dir / f"{stem(src)}_flattened.pdf"
    with pdf:
        try:
            pdf.generate_appearance_streams()
        except Exception:  # noqa: BLE001
            pass
        pdf.flatten_annotations(mode="all")
        if "/AcroForm" in pdf.Root:
            del pdf.Root["/AcroForm"]
        pdf.save(out)
    return out


def repair(files, out_dir, **_):
    src = files[0]
    out = out_dir / f"{stem(src)}_repaired.pdf"
    try:
        with pikepdf.open(src, attempt_recovery=True) as pdf:
            pdf.save(out, fix_metadata_version=True)
            return out
    except pikepdf.PasswordError as exc:
        raise ToolError("This PDF is password protected. Unlock it first.") from exc
    except Exception:  # noqa: BLE001
        pass
    # Second attempt: rebuild page by page from whatever pdfium can still render.
    try:
        doc = pdfium.PdfDocument(str(src))
    except Exception as exc:  # noqa: BLE001
        raise ToolError("This file is too damaged to repair.") from exc
    c = None
    try:
        for i in range(min(len(doc), MAX_RENDER_PAGES)):
            p = doc[i]
            w, h = p.get_size()
            if c is None:
                c = canvas.Canvas(str(out), pagesize=(w, h))
            else:
                c.setPageSize((w, h))
            c.drawImage(ImageReader(p.render(scale=2).to_pil()), 0, 0, w, h)
            c.showPage()
    finally:
        doc.close()
    if c is None:
        raise ToolError("This file is too damaged to repair.")
    c.save()
    return out


META_KEYS = {"title": "/Title", "author": "/Author", "subject": "/Subject",
             "keywords": "/Keywords", "creator": "/Creator", "producer": "/Producer"}


def read_metadata(path: Path) -> dict:
    reader = open_pdf(path)
    meta = reader.metadata or {}
    return {k: str(meta.get(v, "") or "") for k, v in META_KEYS.items()} | {"pages": len(reader.pages)}


def edit_metadata(files, out_dir, **opts):
    src = files[0]
    reader = open_pdf(src)
    w = PdfWriter(clone_from=reader)
    md = {}
    for k, v in META_KEYS.items():
        if k in opts:
            md[v] = str(opts[k])[:500]
    w.add_metadata(md)
    # Blank fields are removed, not saved as empty strings.
    info = w._info.get_object() if w._info is not None else None  # noqa: SLF001
    if info is not None:
        for v in META_KEYS.values():
            if v in info and not str(info[v]).strip():
                del info[v]
    return write_pdf(w, out_dir / f"{stem(src)}.pdf")


def extract_images(files, out_dir, min_size="50", **_):
    src = files[0]
    pdf = _pikeopen(src)
    img_dir = out_dir / "images"
    img_dir.mkdir()
    outs, seen = [], set()
    floor = int(_num(min_size, 50, 0))
    with pdf:
        for pno, page in enumerate(pdf.pages, 1):
            for name, raw in page.get_images().items():
                if raw.objgen in seen:
                    continue
                seen.add(raw.objgen)
                try:
                    pimg = pikepdf.PdfImage(raw)
                    if pimg.width < floor or pimg.height < floor:
                        continue
                    base = img_dir / f"page{pno:03d}_{len(outs) + 1:03d}"
                    try:
                        outs.append(Path(pimg.extract_to(fileprefix=str(base))))
                    except Exception:  # noqa: BLE001
                        p = base.with_suffix(".png")
                        pimg.as_pil_image().save(p)
                        outs.append(p)
                except Exception:  # noqa: BLE001
                    continue
    if not outs:
        raise ToolError("No images were found in this PDF.")
    return zip_files(outs, out_dir / f"{stem(src)}_images.zip")


# ---------------------------------------------------------------- conversions

def pdf_to_word(files, out_dir, **_):
    import pdfplumber
    from docx import Document
    from docx.shared import Pt, Inches

    src = files[0]
    open_pdf(src)
    doc = Document()
    for s in doc.sections:
        s.left_margin = s.right_margin = s.top_margin = s.bottom_margin = Inches(0.8)
    pdfdoc = pdfium.PdfDocument(str(src))
    try:
        with pdfplumber.open(str(src)) as pdf:
            if len(pdf.pages) > MAX_RENDER_PAGES:
                raise ToolError(f"This PDF has more than {MAX_RENDER_PAGES} pages.")
            sizes = [c["size"] for p in pdf.pages[:20] for c in p.chars]
            body = sorted(sizes)[len(sizes) // 2] if sizes else 11
            for pno, page in enumerate(pdf.pages):
                if pno:
                    doc.add_page_break()
                blocks = _page_blocks(page, body)
                for kind, y, payload in sorted(blocks, key=lambda b: b[1]):
                    if kind == "table":
                        rows = [[(c or "").strip() for c in r] for r in payload if r]
                        if not rows:
                            continue
                        ncols = max(len(r) for r in rows)
                        t = doc.add_table(rows=len(rows), cols=ncols)
                        t.style = "Table Grid"
                        for ri, r in enumerate(rows):
                            for ci, val in enumerate(r):
                                t.cell(ri, ci).text = val
                    elif kind == "image":
                        x0, top, x1, bottom = payload
                        pw, ph = float(page.width), float(page.height)
                        scale = 2
                        bmp = pdfdoc[pno].render(
                            scale=scale, crop=(x0, ph - bottom, pw - x1, top)).to_pil()
                        b = io.BytesIO()
                        bmp.convert("RGB").save(b, "JPEG", quality=85)
                        b.seek(0)
                        width_in = min(6.5, (x1 - x0) / 72)
                        if width_in > 0.3:
                            doc.add_picture(b, width=Inches(width_in))
                    else:
                        text, size, bold = payload
                        if size >= body * 1.6:
                            p = doc.add_heading(text, level=1)
                        elif size >= body * 1.25:
                            p = doc.add_heading(text, level=2)
                        else:
                            p = doc.add_paragraph()
                            run = p.add_run(text)
                            run.bold = bold
                            run.font.size = Pt(max(8, min(14, round(size))))
    finally:
        pdfdoc.close()
    out = out_dir / f"{stem(src)}.docx"
    doc.save(out)
    return out


def _page_blocks(page, body):
    blocks = []
    tables = page.find_tables()
    tboxes = [t.bbox for t in tables]
    for t in tables:
        blocks.append(("table", t.bbox[1], t.extract()))
    for im in page.images:
        x0, top, x1, bottom = (max(0, im["x0"]), max(0, im["top"]),
                               min(page.width, im["x1"]), min(page.height, im["bottom"]))
        if (x1 - x0) > 20 and (bottom - top) > 20:
            blocks.append(("image", top, (x0, top, x1, bottom)))

    def in_table(w):
        return any(b[0] - 1 <= w["x0"] and w["x1"] <= b[2] + 1 and b[1] - 1 <= w["top"] and w["bottom"] <= b[3] + 1
                   for b in tboxes)

    words = [w for w in page.extract_words(extra_attrs=["size", "fontname"], keep_blank_chars=False,
                                           use_text_flow=True) if not in_table(w)]
    # group words into lines
    lines = []
    for wd in words:
        if lines and abs(wd["top"] - lines[-1]["top"]) < max(2, wd["size"] * 0.4):
            ln = lines[-1]
            ln["words"].append(wd)
            ln["bottom"] = max(ln["bottom"], wd["bottom"])
        else:
            lines.append({"top": wd["top"], "bottom": wd["bottom"], "words": [wd]})
    # group lines into paragraphs
    para = None
    for ln in lines:
        text = " ".join(w["text"] for w in sorted(ln["words"], key=lambda w: w["x0"]))
        size = sum(w["size"] for w in ln["words"]) / len(ln["words"])
        bold = all("bold" in (w["fontname"] or "").lower() for w in ln["words"])
        if para and abs(size - para["size"]) < 0.8 and bold == para["bold"] and \
                ln["top"] - para["bottom"] < size * 0.9:
            joined = para["text"]
            para["text"] = (joined[:-1] if joined.endswith("-") else joined + " ") + text
            para["bottom"] = ln["bottom"]
        else:
            if para:
                blocks.append(("text", para["top"], (para["text"], para["size"], para["bold"])))
            para = {"top": ln["top"], "bottom": ln["bottom"], "text": text, "size": size, "bold": bold}
    if para:
        blocks.append(("text", para["top"], (para["text"], para["size"], para["bold"])))
    return blocks


def pdf_to_excel(files, out_dir, layout="per_page", **_):
    import pdfplumber
    from openpyxl import Workbook
    from openpyxl.styles import Font

    src = files[0]
    open_pdf(src)
    wb = Workbook()
    wb.remove(wb.active)
    found = 0
    with pdfplumber.open(str(src)) as pdf:
        if len(pdf.pages) > MAX_RENDER_PAGES:
            raise ToolError(f"This PDF has more than {MAX_RENDER_PAGES} pages.")
        single = wb.create_sheet("Tables") if layout == "single" else None
        used: dict[str, bool] = {}
        for pno, page in enumerate(pdf.pages, 1):
            tables = page.extract_tables()
            if not tables:
                t = page.extract_table({"vertical_strategy": "text", "horizontal_strategy": "text"})
                tables = [t] if t and len(t) > 1 else []
            if not tables:
                continue
            ws = single or wb.create_sheet(f"Page {pno}")
            for t in tables:
                found += 1
                if used.get(ws.title):
                    ws.append([])
                used[ws.title] = True
                if single is not None:
                    ws.append([f"Page {pno}"])
                    ws.cell(ws.max_row, 1).font = Font(bold=True)
                for row in t:
                    ws.append([_cell_value(c) for c in row])
    if not found:
        raise ToolError("No tables were found in this PDF.")
    for ws in wb.worksheets:
        for col in ws.columns:
            width = max((len(str(c.value)) for c in col if c.value is not None), default=8)
            ws.column_dimensions[col[0].column_letter].width = min(60, max(8, width + 2))
    out = out_dir / f"{stem(src)}.xlsx"
    wb.save(out)
    return out


def _cell_value(c):
    if c is None:
        return None
    s = str(c).strip()
    n = s.replace(",", "")
    if re.fullmatch(r"-?\d+", n) and len(n) < 16:
        return int(n)
    if re.fullmatch(r"-?\d*\.\d+", n):
        return float(n)
    return s


def pdf_to_ppt(files, out_dir, **_):
    from pptx import Presentation
    from pptx.util import Emu

    src = files[0]
    open_pdf(src)
    doc = pdfium.PdfDocument(str(src))
    try:
        if len(doc) > MAX_RENDER_PAGES:
            raise ToolError(f"This PDF has more than {MAX_RENDER_PAGES} pages.")
        w, h = doc[0].get_size()
        prs = Presentation()
        prs.slide_width = Emu(int(w * 12700))
        prs.slide_height = Emu(int(h * 12700))
        blank = prs.slide_layouts[6]
        for i in range(len(doc)):
            pw, ph = doc[i].get_size()
            img = doc[i].render(scale=2).to_pil().convert("RGB")
            b = io.BytesIO()
            img.save(b, "JPEG", quality=88)
            b.seek(0)
            slide = prs.slides.add_slide(blank)
            s = min(w / pw, h / ph)
            dw, dh = pw * s, ph * s
            slide.shapes.add_picture(b, Emu(int((w - dw) / 2 * 12700)), Emu(int((h - dh) / 2 * 12700)),
                                     Emu(int(dw * 12700)), Emu(int(dh * 12700)))
    finally:
        doc.close()
    out = out_dir / f"{stem(src)}.pptx"
    prs.save(out)
    return out


def html_to_pdf(files, out_dir, **kw):
    return office_to_pdf(files, out_dir, **kw)


def ocr_available() -> bool:
    return shutil.which("tesseract") is not None


def ocr_languages() -> list[str]:
    if not ocr_available():
        return []
    try:
        out = subprocess.run(["tesseract", "--list-langs"], capture_output=True, text=True, timeout=10).stdout
    except Exception:  # noqa: BLE001
        return ["eng"]
    return [l.strip() for l in out.splitlines()[1:] if l.strip() and l.strip() != "osd"]


LANG_NAMES = {"eng": "English", "hin": "Hindi", "tel": "Telugu", "tam": "Tamil", "kan": "Kannada",
              "mar": "Marathi", "ben": "Bengali", "fra": "French", "deu": "German", "spa": "Spanish",
              "ara": "Arabic", "por": "Portuguese", "ita": "Italian", "chi_sim": "Chinese (Simplified)",
              "jpn": "Japanese"}


def ocr(files, out_dir, lang="eng", dpi="300", **_):
    if not ocr_available():
        raise ToolError("OCR is not installed on this server.")
    if lang not in ocr_languages():
        lang = "eng"
    src = files[0]
    reader = open_pdf(src)
    w = _normalized_writer(reader)
    scale = _num(dpi, 300, 150, 400) / 72
    doc = pdfium.PdfDocument(str(src))
    work = out_dir / "ocr"
    work.mkdir()
    try:
        if len(doc) > MAX_RENDER_PAGES:
            raise ToolError(f"This PDF has more than {MAX_RENDER_PAGES} pages.")
        for i, page in enumerate(w.pages):
            img_path = work / f"p{i}.png"
            doc[i].render(scale=scale).to_pil().convert("L").save(img_path)
            base = work / f"p{i}"
            try:
                subprocess.run(
                    ["tesseract", str(img_path), str(base), "-l", lang, "-c", "textonly_pdf=1",
                     "--dpi", str(int(scale * 72)), "pdf"],
                    check=True, timeout=OCR_TIMEOUT, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL,
                    env={**os.environ, "OMP_THREAD_LIMIT": "1"})
            except subprocess.TimeoutExpired as exc:
                raise ToolError(f"Page {i + 1} took too long to read.") from exc
            except subprocess.CalledProcessError as exc:
                raise ToolError(f"Page {i + 1} could not be read.") from exc
            layer = PdfReader(str(base) + ".pdf").pages[0]
            box = page.cropbox
            lw, lh = float(layer.mediabox.width), float(layer.mediabox.height)
            sx, sy = float(box.width) / lw, float(box.height) / lh
            page.merge_transformed_page(
                layer, Transformation().scale(sx, sy).translate(float(box.left), float(box.bottom)))
    finally:
        doc.close()
    return write_pdf(w, out_dir / f"{stem(src)}_searchable.pdf")


# ---------------------------------------------------------------- forms

def read_form_fields(path: Path) -> list[dict]:
    reader = open_pdf(path)
    fields = reader.get_fields() or {}
    out = []
    for name, f in fields.items():
        ft = f.get("/FT")
        if ft not in ("/Tx", "/Btn", "/Ch"):
            continue
        if f.get("/Kids") and ft is None:
            continue
        flags = int(f.get("/Ff", 0) or 0)
        entry = {"name": name, "label": str(f.get("/TU") or name), "value": str(f.get("/V") or "")}
        if ft == "/Tx":
            entry["type"] = "textarea" if flags & (1 << 12) else "text"
        elif ft == "/Ch":
            entry["type"] = "select"
            opts = f.get("/Opt") or []
            entry["options"] = [str(o[1] if isinstance(o, list) else o) for o in opts]
        else:
            if flags & (1 << 16):  # push button
                continue
            states = [s for s in (f.get("/_States_", []) or []) if s != "/Off"]
            if flags & (1 << 15):
                entry["type"] = "radio"
                entry["options"] = [s.lstrip("/") for s in states]
            else:
                entry["type"] = "checkbox"
                entry["on"] = (states[0] if states else "/Yes").lstrip("/")
            entry["value"] = entry["value"].lstrip("/")
        out.append(entry)
    return out


def fill_form(files, out_dir, fields="{}", flatten_after="no", **_):
    src = files[0]
    reader = open_pdf(src)
    try:
        values = json.loads(fields or "{}")
        assert isinstance(values, dict)
    except Exception as exc:  # noqa: BLE001
        raise ToolError("Form data was not valid.") from exc
    known = {f["name"]: f for f in read_form_fields(src)}
    if not known:
        raise ToolError("This PDF has no fillable form fields.")
    w = PdfWriter(clone_from=reader)
    clean = {}
    for k, v in values.items():
        f = known.get(k)
        if not f:
            continue
        v = str(v)[:5000]
        if f["type"] in ("checkbox", "radio"):
            v = NameObject("/" + v) if v and v != "Off" else NameObject("/Off")
        clean[k] = v
    for page in w.pages:
        w.update_page_form_field_values(page, clean, auto_regenerate=False)
    w.set_need_appearances_writer(True)
    out = out_dir / f"{stem(src)}_filled.pdf"
    write_pdf(w, out)
    if flatten_after == "yes":
        flat_dir = out_dir / "flat"
        flat_dir.mkdir()
        res = flatten([out], flat_dir)
        shutil.move(res, out)
    return out


# ---------------------------------------------------------------- visual organizer and editor

def organize(files, out_dir, spec="[]", **_):
    """spec: [{"f": file index, "p": zero-based page or -1 for blank, "r": extra rotation}]"""
    try:
        items = json.loads(spec)
        assert isinstance(items, list) and items
    except Exception as exc:  # noqa: BLE001
        raise ToolError("Nothing to save: add at least one page.") from exc
    readers = [open_pdf(f) for f in files]
    w = PdfWriter()
    last_size = (595.28, 841.89)
    for it in items[:5000]:
        fi, pi, rot = int(it.get("f", 0)), int(it.get("p", 0)), int(it.get("r", 0)) % 360
        if pi == -1:
            w.add_blank_page(*last_size)
            continue
        if not (0 <= fi < len(readers)) or not (0 <= pi < len(readers[fi].pages)):
            raise ToolError("The page list refers to a page that doesn't exist.")
        added = w.add_page(readers[fi].pages[pi])
        if rot in (90, 180, 270):
            added.rotate(rot)
        box = added.mediabox
        last_size = (float(box.width), float(box.height))
    name = "organized.pdf" if len(files) > 1 else f"{stem(files[0])}_organized.pdf"
    return write_pdf(w, out_dir / name)


def _decode_data_url(s: str) -> Image.Image:
    m = re.fullmatch(r"data:image/(png|jpeg|jpg|webp);base64,(.+)", s or "", re.S)
    if not m:
        raise ToolError("An image in your edits couldn't be read.")
    raw = base64.b64decode(m.group(2))
    if len(raw) > 15 * 1024 * 1024:
        raise ToolError("An image in your edits is too large.")
    img = Image.open(io.BytesIO(raw))
    img.load()
    return img


FONTS = {"helvetica": "Helvetica", "times": "Times-Roman", "courier": "Courier",
         "helvetica-bold": "Helvetica-Bold", "times-bold": "Times-Bold"}


def _hex(c, default="#000000"):
    return c if isinstance(c, str) and re.fullmatch(r"#[0-9a-fA-F]{6}", c) else default


def edit_pdf(files, out_dir, edits="[]", **_):
    """Apply annotations drawn in the browser editor.

    Each edit has a page index and a box in fractions of the displayed page
    (0..1, origin top-left), so the result doesn't depend on screen zoom."""
    src = files[0]
    reader = open_pdf(src)
    try:
        items = json.loads(edits or "[]")
        assert isinstance(items, list)
    except Exception as exc:  # noqa: BLE001
        raise ToolError("Your edits could not be read.") from exc
    if not items:
        raise ToolError("Add at least one edit first.")
    w = _normalized_writer(reader)
    by_page: dict[int, list] = {}
    for it in items[:2000]:
        p = int(it.get("page", -1))
        if 0 <= p < len(w.pages):
            by_page.setdefault(p, []).append(it)
    images: dict[int, ImageReader] = {}
    for p, its in by_page.items():
        page = w.pages[p]
        box = page.cropbox
        W, H = float(box.width), float(box.height)

        def draw(c, _W, _H, its=its, W=W, H=H):
            for it in its:
                x = _num(it.get("x"), 0, -1, 2) * W
                y_top = _num(it.get("y"), 0, -1, 2) * H
                bw = _num(it.get("w"), 0, 0, 2) * W
                bh = _num(it.get("h"), 0, 0, 2) * H
                y = H - y_top - bh  # bottom-left in PDF space
                kind = it.get("type")
                opacity = _num(it.get("opacity"), 1, 0, 1)
                c.saveState()
                if kind == "text":
                    size = _num(it.get("size"), 0.02, 0.003, 0.5) * H
                    font = FONTS.get(it.get("font"), "Helvetica")
                    c.setFont(font, size)
                    c.setFillColor(HexColor(_hex(it.get("color"))), alpha=opacity)
                    lines = str(it.get("text", ""))[:5000].split("\n")
                    for k, line in enumerate(lines):
                        c.drawString(x, H - y_top - size * (0.95 + k * 1.2), line)
                elif kind in ("rect", "whiteout", "ellipse", "highlight"):
                    fill = it.get("fill")
                    stroke = it.get("stroke")
                    if kind == "whiteout":
                        fill, stroke, opacity = "#ffffff", None, 1
                    if kind == "highlight":
                        fill, stroke = fill or "#ffeb3b", None
                        opacity = min(opacity, 0.4)
                    if fill:
                        c.setFillColor(HexColor(_hex(fill, "#ffffff")), alpha=opacity)
                    if stroke:
                        c.setStrokeColor(HexColor(_hex(stroke)), alpha=opacity)
                        c.setLineWidth(_num(it.get("lw"), 0.002, 0.0005, 0.05) * W)
                    if kind == "ellipse":
                        c.ellipse(x, y, x + bw, y + bh, stroke=1 if stroke else 0, fill=1 if fill else 0)
                    else:
                        c.rect(x, y, bw, bh, stroke=1 if stroke else 0, fill=1 if fill else 0)
                elif kind in ("line", "ink"):
                    pts = it.get("points") or []
                    if len(pts) >= 2:
                        c.setStrokeColor(HexColor(_hex(it.get("stroke") or it.get("color"))), alpha=opacity)
                        c.setLineWidth(_num(it.get("lw"), 0.003, 0.0005, 0.05) * W)
                        c.setLineCap(1)
                        c.setLineJoin(1)
                        path = c.beginPath()
                        path.moveTo(_num(pts[0][0]) * W, H - _num(pts[0][1]) * H)
                        for px, py in pts[1:2000]:
                            path.lineTo(_num(px) * W, H - _num(py) * H)
                        c.drawPath(path, stroke=1, fill=0)
                elif kind == "image":
                    key = id(it)
                    if key not in images:
                        img = _decode_data_url(it.get("src", ""))
                        if img.mode not in ("RGB", "RGBA", "L"):
                            img = img.convert("RGBA")
                        images[key] = ImageReader(img)
                    c.drawImage(images[key], x, y, bw, bh, mask="auto")
                c.restoreState()

        page.merge_translated_page(_overlay(W, H, draw), float(box.left), float(box.bottom))
    return write_pdf(w, out_dir / f"{stem(src)}_edited.pdf")


# ---------------------------------------------------------------- make it look scanned

def look_scanned(files, out_dir, color="gray", tilt="slight", noise="medium", blur="slight",
                 paper="off-white", border="yes", dpi="150", **_):
    """Rasterize each page and add the imperfections of a real scan: a small random
    tilt, paper tone, grain, softness, uneven lighting and a dark scanner edge."""
    import random

    from PIL import ImageChops, ImageEnhance, ImageFilter

    src = files[0]
    open_pdf(src)
    scale = _num(dpi, 150, 100, 300) / 72
    tilt_max = {"none": 0, "slight": 0.8, "more": 2.0}.get(tilt, 0.8)
    noise_amt = {"none": 0, "low": 8, "medium": 16, "high": 28}.get(noise, 16)
    blur_r = {"none": 0, "slight": 0.6, "more": 1.2}.get(blur, 0.6)
    paper_rgb = {"white": (255, 255, 255), "off-white": (246, 243, 234),
                 "yellowed": (240, 230, 205)}.get(paper, (246, 243, 234))
    rng = random.Random()
    doc = pdfium.PdfDocument(str(src))
    out = out_dir / f"{stem(src)}_scanned.pdf"
    c = None
    try:
        if len(doc) > MAX_RENDER_PAGES:
            raise ToolError(f"This PDF has more than {MAX_RENDER_PAGES} pages.")
        for i in range(len(doc)):
            page = doc[i]
            pw, ph = page.get_size()
            img = page.render(scale=scale).to_pil().convert("RGB")
            W, H = img.size
            if color in ("gray", "bw"):
                img = img.convert("L").convert("RGB")
            # paper tone: multiply white areas towards the paper colour
            img = ImageChops.multiply(img, Image.new("RGB", img.size, paper_rgb))
            # slight shift and tilt, as if the sheet lay crooked on the glass
            angle = rng.uniform(-tilt_max, tilt_max) if tilt_max else 0
            dx, dy = rng.randint(-W // 120, W // 120), rng.randint(-H // 120, H // 120)
            if angle or dx or dy:
                img = img.rotate(angle, resample=Image.BICUBIC, translate=(dx, dy), fillcolor=paper_rgb)
            # uneven lighting: a soft gradient across the page
            grad = Image.linear_gradient("L").rotate(rng.choice([0, 90, 180, 270])).resize((W, H))
            shade = Image.eval(grad, lambda v: 255 - v // 14)
            img = ImageChops.multiply(img, Image.merge("RGB", (shade, shade, shade)))
            if blur_r:
                img = img.filter(ImageFilter.GaussianBlur(blur_r * scale / 2))
            if noise_amt:
                grain = Image.effect_noise((W, H), noise_amt).convert("L")
                # add zero-centred grain: pixel + (noise - 128)
                img = ImageChops.add(img, Image.merge("RGB", (grain,) * 3), scale=1.0, offset=-128)
                # a few dust specks
                from PIL import ImageDraw
                d = ImageDraw.Draw(img)
                for _ in range(rng.randint(3, 12)):
                    x, y, r = rng.randint(0, W), rng.randint(0, H), rng.uniform(0.5, 1.6) * scale
                    g = rng.randint(60, 140)
                    d.ellipse((x - r, y - r, x + r, y + r), fill=(g, g, g))
            img = ImageEnhance.Contrast(img).enhance(1.08)
            if border == "yes":
                # dark scanner-lid shadow along one edge
                from PIL import ImageDraw
                edge = Image.new("L", (W, H), 255)
                ed = ImageDraw.Draw(edge)
                side = rng.choice(["left", "right", "top"])
                width = int(rng.uniform(0.004, 0.012) * W)
                box = {"left": (0, 0, width, H), "right": (W - width, 0, W, H), "top": (0, 0, W, width)}[side]
                ed.rectangle(box, fill=70)
                edge = edge.filter(ImageFilter.GaussianBlur(width / 2 + 1))
                img = ImageChops.multiply(img, Image.merge("RGB", (edge,) * 3))
            if color == "bw":
                img = img.convert("L").point(lambda v: 255 if v > 150 else 0).convert("1")
            elif color == "gray":
                img = img.convert("L")
            buf = io.BytesIO()
            if color == "bw":
                img.save(buf, "PNG", optimize=True)
            else:
                img.save(buf, "JPEG", quality=72, optimize=True)
            buf.seek(0)
            if c is None:
                c = canvas.Canvas(str(out), pagesize=(pw, ph))
            else:
                c.setPageSize((pw, ph))
            c.drawImage(ImageReader(buf), 0, 0, pw, ph)
            c.showPage()
    finally:
        doc.close()
    c.setTitle(f"Scan {dt.date.today().isoformat()}")
    c.setProducer("Scanner")
    c.save()
    return out
