"""End-to-end tests for the second set of tools."""
import io
import json
import zipfile

import pytest
from PIL import Image, ImageDraw, ImageFont
from pypdf import PdfReader, PdfWriter
from reportlab.lib import colors
from reportlab.lib.pagesizes import A4
from reportlab.lib.utils import ImageReader
from reportlab.pdfgen import canvas
from reportlab.platypus import SimpleDocTemplate, Table, TableStyle, Paragraph
from reportlab.lib.styles import getSampleStyleSheet

from app.extra import ocr_available
from tests.test_api import client, make_pdf, pages, run


def reader(content):
    return PdfReader(io.BytesIO(content))


def colored_pdf():
    b = io.BytesIO()
    c = canvas.Canvas(b, pagesize=A4)
    c.setFillColorRGB(1, 0, 0)
    c.rect(100, 500, 200, 200, fill=1)
    c.setFillColorCMYK(0, 1, 1, 0)
    c.drawString(100, 450, "Red text")
    img = Image.new("RGB", (200, 200), (0, 0, 255))
    c.drawImage(ImageReader(img), 300, 100, 100, 100)
    c.showPage()
    c.save()
    return b.getvalue()


def form_pdf():
    b = io.BytesIO()
    c = canvas.Canvas(b, pagesize=A4)
    c.drawString(72, 760, "Name:")
    c.acroForm.textfield(name="name", tooltip="Full name", x=120, y=750, width=200, height=20)
    c.acroForm.checkbox(name="agree", x=120, y=700, size=16)
    c.acroForm.choice(name="city", value="Hyderabad", options=["Hyderabad", "Bengaluru"], x=120, y=650,
                      width=150, height=20)
    c.showPage()
    c.save()
    return b.getvalue()


def bookmarked_pdf():
    w = PdfWriter()
    w.append(reader(make_pdf(5)))
    w.add_outline_item(title="Intro", page_number=0)
    w.add_outline_item(title="Chapter 2", page_number=2)
    b = io.BytesIO()
    w.write(b)
    return b.getvalue()


def table_pdf():
    b = io.BytesIO()
    doc = SimpleDocTemplate(b, pagesize=A4)
    data = [["Item", "Qty", "Price"], ["Apples", "3", "1.50"], ["Pears", "10", "2.25"]]
    t = Table(data)
    t.setStyle(TableStyle([("GRID", (0, 0), (-1, -1), 1, colors.black)]))
    st = getSampleStyleSheet()
    doc.build([Paragraph("Quarterly Report", st["Title"]),
               Paragraph("This is the body paragraph of the report.", st["BodyText"]), t])
    return b.getvalue()


def scanned_pdf():
    img = Image.new("RGB", (1700, 2200), "white")
    d = ImageDraw.Draw(img)
    try:
        font = ImageFont.truetype("DejaVuSans.ttf", 64)
    except OSError:
        font = ImageFont.load_default(size=64)
    d.text((150, 300), "Invoice number 4821", fill="black", font=font)
    b = io.BytesIO()
    img.save(b, "PDF", resolution=200)
    return b.getvalue()


def test_alternate_mix():
    r = run("alternate-mix", [("a.pdf", make_pdf(2)), ("b.pdf", make_pdf(3))], reverse_second="yes")
    texts = [p.extract_text() for p in reader(r.content).pages]
    assert len(texts) == 5
    assert "page 1" in texts[0] and "page 3" in texts[1]


def test_crop_manual_and_auto():
    r = run("crop", [("a.pdf", make_pdf(1))], mode="manual", top="10", right="10", bottom="10", left="10")
    box = reader(r.content).pages[0].cropbox
    assert round(float(box.width)) == round(595 - 2 * 10 * 72 / 25.4)
    r = run("crop", [("a.pdf", make_pdf(1))], mode="auto")
    assert float(reader(r.content).pages[0].cropbox.height) < 100


def test_resize_and_nup_and_half():
    r = run("resize-pages", [("a.pdf", make_pdf(2))], size="letter", orientation="portrait")
    p = reader(r.content).pages[0]
    assert (round(float(p.mediabox.width)), round(float(p.mediabox.height))) == (612, 792)
    r = run("n-up", [("a.pdf", make_pdf(5))], per_sheet="4")
    assert pages(r.content) == 2
    r = run("split-half", [("a.pdf", make_pdf(2))], direction="vertical")
    rd = reader(r.content)
    assert len(rd.pages) == 4
    assert float(rd.pages[0].mediabox.left) == 0 and float(rd.pages[1].mediabox.left) > 200


def test_split_bookmarks_size_every_n():
    r = run("split", [("a.pdf", bookmarked_pdf())], mode="bookmarks")
    z = zipfile.ZipFile(io.BytesIO(r.content))
    assert sorted(pages(z.read(n)) for n in z.namelist()) == [2, 3]
    r = run("split", [("a.pdf", make_pdf(5))], mode="every_n", every_n="2")
    assert len(zipfile.ZipFile(io.BytesIO(r.content)).namelist()) == 3
    r = run("split", [("a.pdf", make_pdf(4, with_image=True))], mode="size", max_mb="0.2")
    assert r.status_code == 200
    r = run("split", [("a.pdf", make_pdf(2))], mode="bookmarks")
    assert r.status_code == 400


def test_header_footer_bates():
    r = run("header-footer", [("doc.pdf", make_pdf(2))], header_left="{bates}", footer_right="Page {n} of {total}",
            bates_prefix="ANY-", bates_start="7")
    t = reader(r.content).pages[1].extract_text()
    assert "ANY-000008" in t and "Page 2 of 2" in t


def test_grayscale():
    r = run("grayscale", [("c.pdf", colored_pdf())])
    assert r.status_code == 200
    data = reader(r.content).pages[0].get_contents().get_data()
    assert b" rg" not in data and b" k" not in data
    import pikepdf
    with pikepdf.open(io.BytesIO(r.content)) as pdf:
        for _, im in pdf.pages[0].get_images().items():
            assert im.ColorSpace == "/DeviceGray"


def test_fill_form_and_flatten():
    fields = client.post("/api/inspect/form-fields", files={"file": ("f.pdf", form_pdf())}).json()["fields"]
    names = {f["name"]: f for f in fields}
    assert names["name"]["type"] == "text" and names["agree"]["type"] == "checkbox"
    assert "Bengaluru" in names["city"]["options"]
    r = run("fill-form", [("f.pdf", form_pdf())],
            fields=json.dumps({"name": "Raghu", "agree": names["agree"]["on"], "city": "Bengaluru"}))
    got = reader(r.content).get_fields()
    assert got["name"]["/V"] == "Raghu" and got["city"]["/V"] == "Bengaluru"
    r = run("fill-form", [("f.pdf", form_pdf())], fields=json.dumps({"name": "Raghu"}), flatten_after="yes")
    rd = reader(r.content)
    assert not rd.get_fields()
    assert "Raghu" in rd.pages[0].extract_text()


def test_flatten_repair_metadata_extract_images():
    assert run("flatten", [("f.pdf", form_pdf())]).status_code == 200
    broken = make_pdf(2)
    broken = broken[: broken.rfind(b"xref")]  # chop the cross-reference table
    r = run("repair", [("b.pdf", broken)])
    assert r.status_code == 200 and pages(r.content) == 2
    meta = client.post("/api/inspect/metadata", files={"file": ("a.pdf", make_pdf(1))}).json()
    assert meta["pages"] == 1
    r = run("metadata", [("a.pdf", make_pdf(1))], title="Annual report", author="Anysol", producer="")
    md = reader(r.content).metadata
    assert md.title == "Annual report" and md.author == "Anysol" and "/Producer" not in md
    r = run("extract-images", [("c.pdf", colored_pdf())])
    assert len(zipfile.ZipFile(io.BytesIO(r.content)).namelist()) == 1
    assert run("extract-images", [("a.pdf", make_pdf(1))]).status_code == 400


def test_pdf_to_word_excel_ppt():
    from docx import Document
    from openpyxl import load_workbook
    from pptx import Presentation
    r = run("pdf-to-word", [("t.pdf", table_pdf())])
    assert r.status_code == 200, r.text
    d = Document(io.BytesIO(r.content))
    text = "\n".join(p.text for p in d.paragraphs)
    assert "Quarterly Report" in text and "body paragraph" in text
    assert d.tables and d.tables[0].cell(1, 0).text == "Apples"
    r = run("pdf-to-excel", [("t.pdf", table_pdf())])
    ws = load_workbook(io.BytesIO(r.content)).active
    assert ws["A2"].value == "Apples" and ws["B3"].value == 10 and ws["C3"].value == 2.25
    r = run("pdf-to-ppt", [("t.pdf", make_pdf(3))])
    assert len(Presentation(io.BytesIO(r.content)).slides) == 3


def test_html_to_pdf():
    r = run("html-to-pdf", [("p.html", b"<html><body><h1>Hello Anysol</h1></body></html>")])
    if r.status_code == 404:
        pytest.skip("LibreOffice not installed")
    assert "Hello Anysol" in reader(r.content).pages[0].extract_text()


@pytest.mark.skipif(not ocr_available(), reason="tesseract not installed")
def test_ocr():
    src = scanned_pdf()
    assert not reader(src).pages[0].extract_text().strip()
    r = run("ocr", [("s.pdf", src)], lang="eng")
    assert r.status_code == 200, r.text
    assert "4821" in reader(r.content).pages[0].extract_text()


def test_organize():
    spec = [{"f": 1, "p": 0, "r": 0}, {"f": 0, "p": 1, "r": 90}, {"f": 0, "p": -1}]
    r = run("organize", [("a.pdf", make_pdf(2)), ("b.pdf", make_pdf(1))], spec=json.dumps(spec))
    rd = reader(r.content)
    assert len(rd.pages) == 3 and rd.pages[1].rotation == 90
    assert "page 2" in rd.pages[1].extract_text() and not rd.pages[2].extract_text().strip()
    assert run("organize", [("a.pdf", make_pdf(1))], spec=json.dumps([{"f": 0, "p": 9}])).status_code == 400


def test_edit_pdf():
    sig = io.BytesIO()
    Image.new("RGBA", (300, 100), (0, 0, 0, 0)).save(sig, "PNG")
    import base64
    data_url = "data:image/png;base64," + base64.b64encode(sig.getvalue()).decode()
    edits = [
        {"page": 0, "type": "text", "x": 0.1, "y": 0.5, "text": "Approved by Anysol", "size": 0.02,
         "color": "#0b6e79"},
        {"page": 0, "type": "whiteout", "x": 0.1, "y": 0.05, "w": 0.5, "h": 0.05},
        {"page": 0, "type": "rect", "x": 0.5, "y": 0.5, "w": 0.2, "h": 0.1, "stroke": "#ff0000"},
        {"page": 0, "type": "ink", "points": [[0.1, 0.8], [0.2, 0.85], [0.3, 0.8]], "stroke": "#000000"},
        {"page": 0, "type": "image", "x": 0.6, "y": 0.8, "w": 0.2, "h": 0.06, "src": data_url},
    ]
    r = run("edit", [("a.pdf", make_pdf(1))], edits=json.dumps(edits))
    assert r.status_code == 200, r.text
    assert "Approved by Anysol" in reader(r.content).pages[0].extract_text()
    assert run("sign", [("a.pdf", make_pdf(1))], edits="[]").status_code == 400


def test_look_scanned():
    for color in ("gray", "color", "bw"):
        r = run("look-scanned", [("a.pdf", make_pdf(2))], color=color, dpi="100")
        assert r.status_code == 200, r.text
        rd = reader(r.content)
        assert len(rd.pages) == 2
        assert not rd.pages[0].extract_text().strip()  # text is now an image, like a real scan
        assert round(float(rd.pages[0].mediabox.width)) == 595
