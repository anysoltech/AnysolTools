"""End-to-end tests: every tool is called through the HTTP API."""
import io
import zipfile

import pikepdf
import pytest
from fastapi.testclient import TestClient
from PIL import Image
from pypdf import PdfReader
from reportlab.pdfgen import canvas

from app import main
from app.processing import office_available

client = TestClient(main.app)


def make_pdf(pages=3, with_image=False):
    buf = io.BytesIO()
    c = canvas.Canvas(buf, pagesize=(595, 842))
    for i in range(pages):
        c.drawString(72, 760, f"Hello page {i + 1}")
        if with_image:
            img = Image.effect_noise((1800, 1800), 60).convert("RGB")
            ib = io.BytesIO(); img.save(ib, "PNG"); ib.seek(0)
            from reportlab.lib.utils import ImageReader
            c.drawImage(ImageReader(ib), 72, 200, 400, 400)
        c.showPage()
    c.save()
    return buf.getvalue()


def make_img(fmt="JPEG", size=(800, 600)):
    b = io.BytesIO()
    Image.new("RGB", size, (30, 120, 200)).save(b, fmt)
    return b.getvalue()


def run(tool, files, **data):
    return client.post(f"/api/tools/{tool}", files=[("files", f) for f in files], data=data)


def pages(content):
    return len(PdfReader(io.BytesIO(content)).pages)


def test_config_lists_tools():
    r = client.get("/api/config")
    assert r.status_code == 200
    ids = {t["id"] for t in r.json()["tools"]}
    assert {"merge", "split", "compress", "protect", "jpg-to-pdf"} <= ids


def test_merge():
    r = run("merge", [("a.pdf", make_pdf(2)), ("b.pdf", make_pdf(3))])
    assert r.status_code == 200, r.text
    assert pages(r.content) == 5


def test_merge_needs_two():
    r = run("merge", [("a.pdf", make_pdf(2))])
    assert r.status_code == 400


def test_split_ranges_zip():
    r = run("split", [("a.pdf", make_pdf(5))], mode="ranges", ranges="1-2,3-")
    assert r.status_code == 200
    z = zipfile.ZipFile(io.BytesIO(r.content))
    assert sorted(pages(z.read(n)) for n in z.namelist()) == [2, 3]


def test_split_every_and_extract():
    r = run("split", [("a.pdf", make_pdf(4))], mode="every")
    assert len(zipfile.ZipFile(io.BytesIO(r.content)).namelist()) == 4
    r = run("split", [("a.pdf", make_pdf(4))], mode="extract", ranges="2,4")
    assert pages(r.content) == 2


def test_bad_range():
    r = run("split", [("a.pdf", make_pdf(3))], mode="ranges", ranges="2-9")
    assert r.status_code == 400 and "outside" in r.json()["error"]


def test_rotate():
    r = run("rotate", [("a.pdf", make_pdf(3))], angle="90", pages="2")
    rot = [p.rotation for p in PdfReader(io.BytesIO(r.content)).pages]
    assert rot == [0, 90, 0]


def test_reorder_and_remove():
    r = run("reorder", [("a.pdf", make_pdf(3))], order="3,1,2")
    texts = [p.extract_text() for p in PdfReader(io.BytesIO(r.content)).pages]
    assert "page 3" in texts[0] and "page 1" in texts[1]
    r = run("remove-pages", [("a.pdf", make_pdf(4))], pages="2-3")
    assert pages(r.content) == 2


def test_page_numbers_and_watermark():
    r = run("page-numbers", [("a.pdf", make_pdf(2))], template="Page {n} of {total}")
    assert "Page 2 of 2" in PdfReader(io.BytesIO(r.content)).pages[1].extract_text()
    r = run("watermark", [("a.pdf", make_pdf(2))], text="DRAFT")
    assert "DRAFT" in PdfReader(io.BytesIO(r.content)).pages[0].extract_text()


def test_compress_shrinks():
    src = make_pdf(2, with_image=True)
    r = run("compress", [("big.pdf", src)], level="extreme")
    assert r.status_code == 200
    assert len(r.content) < len(src) * 0.8
    assert pages(r.content) == 2


def test_protect_unlock_roundtrip():
    r = run("protect", [("a.pdf", make_pdf(1))], password="s3cret!")
    assert PdfReader(io.BytesIO(r.content)).is_encrypted
    bad = run("unlock", [("a.pdf", r.content)], password="nope")
    assert bad.status_code == 400
    ok = run("unlock", [("a.pdf", r.content)], password="s3cret!")
    assert not PdfReader(io.BytesIO(ok.content)).is_encrypted
    # other tools refuse locked files with a friendly message
    m = run("rotate", [("a.pdf", r.content)])
    assert m.status_code == 400 and "password" in m.json()["error"]


def test_pdf_to_jpg():
    r = run("pdf-to-jpg", [("a.pdf", make_pdf(1))], fmt="jpg", dpi="72")
    assert r.headers["content-type"] == "image/jpeg"
    r = run("pdf-to-jpg", [("a.pdf", make_pdf(3))], fmt="png")
    assert len(zipfile.ZipFile(io.BytesIO(r.content)).namelist()) == 3


def test_jpg_to_pdf():
    r = run("jpg-to-pdf", [("a.jpg", make_img()), ("b.png", make_img("PNG", (300, 900)))], page_size="a4")
    assert pages(r.content) == 2


def test_pdf_to_text():
    r = run("pdf-to-text", [("a.pdf", make_pdf(2))])
    assert "Hello page 2" in r.text


def test_image_tools():
    big = io.BytesIO(); Image.effect_noise((1200, 900), 40).convert("RGB").save(big, "JPEG", quality=98)
    r = run("compress-image", [("p.jpg", big.getvalue())], quality="50")
    assert len(r.content) < len(big.getvalue())
    r = run("resize-image", [("p.jpg", make_img())], by="percent", percent="50")
    assert Image.open(io.BytesIO(r.content)).size == (400, 300)
    r = run("resize-image", [("p.jpg", make_img())], by="pixels", width="200")
    assert Image.open(io.BytesIO(r.content)).size == (200, 150)
    r = run("convert-image", [("p.jpg", make_img())], to="webp")
    assert Image.open(io.BytesIO(r.content)).format == "WEBP"


@pytest.mark.skipif(not office_available(), reason="LibreOffice not installed")
def test_office_to_pdf():
    r = run("office-to-pdf", [("notes.txt", b"Quarterly report\nLine two")])
    assert r.status_code == 200, r.text
    assert "Quarterly" in PdfReader(io.BytesIO(r.content)).pages[0].extract_text()


def test_rejects_wrong_type_and_garbage():
    r = run("merge", [("a.exe", b"MZ"), ("b.pdf", make_pdf(1))])
    assert r.status_code == 400
    r = run("rotate", [("a.pdf", b"not a pdf")])
    assert r.status_code == 400


def test_temp_files_cleaned_up():
    before = set(main.TEMP_ROOT.iterdir())
    run("merge", [("a.pdf", make_pdf(1)), ("b.pdf", make_pdf(1))])
    run("rotate", [("a.pdf", b"broken")])
    assert set(main.TEMP_ROOT.iterdir()) == before


def test_upload_limit(monkeypatch):
    monkeypatch.setattr(main, "MAX_UPLOAD_MB", 0)
    r = run("rotate", [("a.pdf", make_pdf(1))])
    assert r.status_code == 413
