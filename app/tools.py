"""Tool registry: one entry per tool. The front end renders itself from this
list (served at /api/tools), so adding a tool here is enough to show it."""
from . import processing as p

PDF = [".pdf"]
IMAGES = [".jpg", ".jpeg", ".png", ".webp", ".bmp", ".gif", ".tif", ".tiff"]
OFFICE = [".doc", ".docx", ".odt", ".rtf", ".txt", ".xls", ".xlsx", ".ods", ".csv",
          ".ppt", ".pptx", ".odp"]


def opt(name, label, kind="text", default="", choices=None, help="", show_if=None):
    o = {"name": name, "label": label, "type": kind, "default": default}
    if choices:
        o["choices"] = [{"value": v, "label": l} for v, l in choices]
    if help:
        o["help"] = help
    if show_if:
        o["show_if"] = show_if
    return o


TOOLS = [
    # ---------------- Organize
    dict(id="merge", name="Merge PDF", group="Organize", icon="merge", fn=p.merge,
         desc="Combine several PDFs into one document, in the order you choose.",
         accept=PDF, multiple=True, sortable=True, options=[], cta="Merge PDFs"),
    dict(id="split", name="Split PDF", group="Organize", icon="split", fn=p.split,
         desc="Break a PDF into separate files by page ranges, or one file per page.",
         accept=PDF, options=[
             opt("mode", "Split mode", "select", "ranges", [
                 ("ranges", "Custom ranges (one file per range)"),
                 ("every", "Every page as its own file"),
                 ("extract", "Extract selected pages into one file")]),
             opt("ranges", "Pages", "text", "1-2,3-", help="Example: 1-3,5,8-",
                 show_if={"mode": ["ranges", "extract"]}),
         ], cta="Split PDF"),
    dict(id="reorder", name="Reorder Pages", group="Organize", icon="reorder", fn=p.reorder,
         desc="Put pages in a new order. Pages you leave out are dropped.",
         accept=PDF, options=[
             opt("order", "New page order", "text", "", help="Example: 3,1,2,4- (4- means 4 to the end)"),
         ], cta="Reorder pages"),
    dict(id="remove-pages", name="Remove Pages", group="Organize", icon="trash", fn=p.remove_pages,
         desc="Delete the pages you don't need from a PDF.",
         accept=PDF, options=[opt("pages", "Pages to remove", "text", "", help="Example: 2,5-7")],
         cta="Remove pages"),
    dict(id="rotate", name="Rotate PDF", group="Organize", icon="rotate", fn=p.rotate,
         desc="Turn all pages, or only some, by 90, 180 or 270 degrees.",
         accept=PDF, options=[
             opt("angle", "Rotate by", "select", "90", [("90", "90° clockwise"), ("180", "180°"),
                                                       ("270", "90° counter-clockwise")]),
             opt("pages", "Pages", "text", "all", help="'all' or a list such as 1,3-5"),
         ], cta="Rotate PDF"),
    # ---------------- Optimize
    dict(id="compress", name="Compress PDF", group="Optimize", icon="compress", fn=p.compress,
         desc="Shrink PDF file size by optimizing images and internal structure.",
         accept=PDF, options=[
             opt("level", "Compression", "select", "recommended", [
                 ("low", "Light: best quality"), ("recommended", "Recommended: balanced"),
                 ("extreme", "Strong: smallest file")]),
         ], cta="Compress PDF"),
    # ---------------- Convert
    dict(id="pdf-to-jpg", name="PDF to JPG", group="Convert", icon="image", fn=p.pdf_to_image,
         desc="Turn every page of a PDF into a JPG or PNG image.",
         accept=PDF, options=[
             opt("fmt", "Image format", "select", "jpg", [("jpg", "JPG"), ("png", "PNG")]),
             opt("dpi", "Resolution", "select", "150", [("72", "Screen (72 dpi)"), ("150", "Standard (150 dpi)"),
                                                       ("300", "Print (300 dpi)")]),
         ], cta="Convert to images"),
    dict(id="jpg-to-pdf", name="JPG to PDF", group="Convert", icon="pdf", fn=p.image_to_pdf,
         desc="Turn photos and images (JPG, PNG, WebP and more) into a single PDF.",
         accept=IMAGES, multiple=True, sortable=True, options=[
             opt("page_size", "Page size", "select", "fit", [("fit", "Fit to image"), ("a4", "A4"),
                                                             ("letter", "US Letter")]),
             opt("orientation", "Orientation", "select", "auto",
                 [("auto", "Automatic"), ("portrait", "Portrait"), ("landscape", "Landscape")],
                 show_if={"page_size": ["a4", "letter"]}),
             opt("margin", "Margin", "select", "none", [("none", "None"), ("small", "Small"), ("large", "Large")]),
         ], cta="Create PDF"),
    dict(id="office-to-pdf", name="Office to PDF", group="Convert", icon="doc", fn=p.office_to_pdf,
         desc="Convert Word, Excel, PowerPoint and OpenDocument files to PDF.",
         accept=OFFICE, multiple=True, options=[], cta="Convert to PDF",
         requires=p.office_available),
    dict(id="pdf-to-text", name="PDF to Text", group="Convert", icon="text", fn=p.pdf_to_text,
         desc="Pull the text out of a PDF into a plain .txt file.",
         accept=PDF, options=[], cta="Extract text"),
    # ---------------- Edit
    dict(id="page-numbers", name="Add Page Numbers", group="Edit", icon="numbers", fn=p.page_numbers,
         desc="Stamp page numbers on your PDF, with your choice of position and style.",
         accept=PDF, options=[
             opt("position", "Position", "select", "bottom-center", [
                 ("bottom-center", "Bottom center"), ("bottom-right", "Bottom right"),
                 ("bottom-left", "Bottom left"), ("top-center", "Top center"),
                 ("top-right", "Top right"), ("top-left", "Top left")]),
             opt("template", "Format", "select", "Page {n} of {total}", [
                 ("{n}", "1"), ("Page {n}", "Page 1"), ("Page {n} of {total}", "Page 1 of 10"),
                 ("{n} / {total}", "1 / 10")]),
             opt("start", "Start at", "number", "1"),
             opt("font_size", "Font size", "number", "11"),
         ], cta="Add page numbers"),
    dict(id="watermark", name="Watermark PDF", group="Edit", icon="stamp", fn=p.watermark,
         desc="Place a text watermark such as CONFIDENTIAL or DRAFT across every page.",
         accept=PDF, options=[
             opt("text", "Watermark text", "text", "CONFIDENTIAL"),
             opt("color", "Color", "color", "#d32f2f"),
             opt("opacity", "Opacity", "select", "0.15", [("0.08", "Faint"), ("0.15", "Light"),
                                                          ("0.3", "Medium"), ("0.6", "Strong")]),
             opt("font_size", "Font size", "number", "60"),
             opt("angle", "Angle", "select", "45", [("0", "Horizontal"), ("45", "Diagonal"), ("90", "Vertical")]),
         ], cta="Add watermark"),
    # ---------------- Security
    dict(id="protect", name="Protect PDF", group="Security", icon="lock", fn=p.protect,
         desc="Add a password with strong AES-256 encryption.",
         accept=PDF, options=[opt("password", "Password", "password", "")], cta="Protect PDF"),
    dict(id="unlock", name="Unlock PDF", group="Security", icon="unlock", fn=p.unlock,
         desc="Remove the password from a PDF you're allowed to open.",
         accept=PDF, options=[opt("password", "Current password", "password", "")], cta="Unlock PDF"),
    # ---------------- Images
    dict(id="compress-image", name="Compress Image", group="Images", icon="compress", fn=p.compress_image,
         desc="Make JPG, PNG and WebP images smaller while keeping them sharp.",
         accept=[".jpg", ".jpeg", ".png", ".webp"], multiple=True, options=[
             opt("quality", "Quality", "select", "70", [("85", "High"), ("70", "Balanced"), ("50", "Small file")]),
         ], cta="Compress images"),
    dict(id="resize-image", name="Resize Image", group="Images", icon="resize", fn=p.resize_image,
         desc="Change image dimensions by pixels or by percentage.",
         accept=IMAGES, multiple=True, options=[
             opt("by", "Resize by", "select", "percent", [("percent", "Percentage"), ("pixels", "Pixels")]),
             opt("percent", "Scale (%)", "number", "50", show_if={"by": ["percent"]}),
             opt("width", "Width (px)", "number", "", show_if={"by": ["pixels"]}),
             opt("height", "Height (px)", "number", "", help="Fill one side to keep the aspect ratio",
                 show_if={"by": ["pixels"]}),
         ], cta="Resize images"),
    dict(id="convert-image", name="Convert Image", group="Images", icon="convert", fn=p.convert_image,
         desc="Convert between JPG, PNG and WebP (and from BMP, GIF, TIFF).",
         accept=IMAGES, multiple=True, options=[
             opt("to", "Convert to", "select", "jpg", [("jpg", "JPG"), ("png", "PNG"), ("webp", "WebP")]),
         ], cta="Convert images"),
]

BY_ID = {t["id"]: t for t in TOOLS}


def available(tool) -> bool:
    req = tool.get("requires")
    return req() if req else True


def public_list():
    out = []
    for t in TOOLS:
        if not available(t):
            continue
        out.append({k: v for k, v in t.items() if k not in {"fn", "requires"}})
    return out
