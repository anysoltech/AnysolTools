"""Tool registry: one entry per tool. The front end renders itself from this
list (served at /api/tools), so adding a tool here is enough to show it."""
from . import extra as x
from . import processing as p

PDF = [".pdf"]
IMAGES = [".jpg", ".jpeg", ".png", ".webp", ".bmp", ".gif", ".tif", ".tiff"]
OFFICE = [".doc", ".docx", ".odt", ".rtf", ".txt", ".xls", ".xlsx", ".ods", ".csv",
          ".ppt", ".pptx", ".odp"]
HTML = [".html", ".htm"]
SIZE_CHOICES = [("a4", "A4"), ("letter", "US Letter"), ("legal", "US Legal"), ("a3", "A3"), ("a5", "A5")]


def opt(name, label, kind="text", default="", choices=None, help="", show_if=None):
    o = {"name": name, "label": label, "type": kind, "default": default}
    if choices:
        o["choices"] = [{"value": v, "label": l} for v, l in choices]
    if help:
        o["help"] = help
    if show_if:
        o["show_if"] = show_if
    return o


EDIT_SIGN = [
    dict(id="edit", name="Edit PDF", group="Edit & Sign", icon="edit", fn=x.edit_pdf, ui="editor",
         desc="Add text, images, shapes, highlights and whiteout directly on your pages.",
         accept=PDF, options=[], cta="Save changes"),
    dict(id="sign", name="Sign PDF", group="Edit & Sign", icon="sign", fn=x.edit_pdf, ui="editor",
         desc="Draw, type or upload your signature and place it anywhere on the document.",
         accept=PDF, options=[], cta="Save signed PDF", mode="sign"),
    dict(id="fill-form", name="Fill PDF Form", group="Edit & Sign", icon="form", fn=x.fill_form, ui="form",
         desc="Fill in the fields of a PDF form and optionally lock the answers in.",
         accept=PDF, options=[
             opt("flatten_after", "After filling", "select", "no",
                 [("no", "Keep fields editable"), ("yes", "Flatten (lock answers)")]),
         ], cta="Save filled form"),
    dict(id="header-footer", name="Header & Footer", group="Edit & Sign", icon="header", fn=x.header_footer,
         desc="Add headers and footers with page numbers, dates, file name or Bates numbers.",
         accept=PDF, options=[
             opt("header_left", "Header left", "text", ""),
             opt("header_center", "Header center", "text", ""),
             opt("header_right", "Header right", "text", "{date}"),
             opt("footer_left", "Footer left", "text", "{filename}"),
             opt("footer_center", "Footer center", "text", ""),
             opt("footer_right", "Footer right", "text", "Page {n} of {total}",
                 help="Placeholders: {n} {total} {date} {filename} {bates}"),
             opt("bates_prefix", "Bates prefix", "text", "", help="Used by {bates}, e.g. ANY-000001"),
             opt("bates_start", "Bates start number", "number", "1"),
             opt("font_size", "Font size", "number", "10"),
             opt("color", "Color", "color", "#333333"),
             opt("pages", "Pages", "text", "all"),
         ], cta="Add header & footer"),
]

ORGANIZE_MORE = [
    dict(id="organize", name="Organize Pages", group="Organize", icon="grid", fn=x.organize, ui="organizer",
         desc="See every page as a thumbnail: drag to reorder, rotate, delete or add blank pages, across several PDFs.",
         accept=PDF, multiple=True, options=[], cta="Save PDF"),
    dict(id="alternate-mix", name="Alternate & Mix", group="Organize", icon="mix", fn=x.alternate_mix,
         desc="Interleave pages from two or more PDFs, such as separately scanned front and back sides.",
         accept=PDF, multiple=True, sortable=True, options=[
             opt("reverse_second", "Second file order", "select", "no",
                 [("no", "Normal"), ("yes", "Reversed (back sides scanned last-to-first)")]),
         ], cta="Mix PDFs"),
]

OPTIMIZE_MORE = [
    dict(id="ocr", name="OCR PDF", group="Optimize", icon="ocr", fn=x.ocr, requires=x.ocr_available,
         desc="Make scanned PDFs searchable and selectable by recognizing the text.",
         accept=PDF, options=[], cta="Make searchable"),
    dict(id="grayscale", name="Grayscale PDF", group="Optimize", icon="contrast", fn=x.grayscale,
         desc="Convert text, graphics and images to black and white for cheaper printing.",
         accept=PDF, options=[], cta="Convert to grayscale"),
    dict(id="flatten", name="Flatten PDF", group="Optimize", icon="layers", fn=x.flatten,
         desc="Merge form fields, comments and annotations into the page so they can't be changed.",
         accept=PDF, options=[], cta="Flatten PDF"),
    dict(id="repair", name="Repair PDF", group="Optimize", icon="wrench", fn=x.repair,
         desc="Recover damaged or corrupt PDFs that won't open properly.",
         accept=PDF, options=[], cta="Repair PDF"),
]

LAYOUT = [
    dict(id="crop", name="Crop PDF", group="Page Layout", icon="crop", fn=x.crop,
         desc="Trim white margins automatically, or crop by exact margins.",
         accept=PDF, options=[
             opt("mode", "Crop mode", "select", "auto",
                 [("auto", "Automatic: trim white space"), ("manual", "Manual margins")]),
             opt("top", "Top (mm)", "number", "10", show_if={"mode": ["manual"]}),
             opt("right", "Right (mm)", "number", "10", show_if={"mode": ["manual"]}),
             opt("bottom", "Bottom (mm)", "number", "10", show_if={"mode": ["manual"]}),
             opt("left", "Left (mm)", "number", "10", show_if={"mode": ["manual"]}),
             opt("pages", "Pages", "text", "all"),
         ], cta="Crop PDF"),
    dict(id="resize-pages", name="Resize Pages", group="Page Layout", icon="resize", fn=x.resize_pages,
         desc="Change the paper size of every page, scaling the content to fit.",
         accept=PDF, options=[
             opt("size", "Paper size", "select", "a4", SIZE_CHOICES),
             opt("orientation", "Orientation", "select", "auto",
                 [("auto", "Match each page"), ("portrait", "Portrait"), ("landscape", "Landscape")]),
         ], cta="Resize pages"),
    dict(id="n-up", name="Pages per Sheet", group="Page Layout", icon="nup", fn=x.nup,
         desc="Print several pages on one sheet (2, 4, 6 or 9 up) to save paper.",
         accept=PDF, options=[
             opt("per_sheet", "Pages per sheet", "select", "2", [("2", "2"), ("4", "4"), ("6", "6"), ("9", "9")]),
             opt("size", "Sheet size", "select", "a4", SIZE_CHOICES),
             opt("orientation", "Orientation", "select", "auto",
                 [("auto", "Best fit"), ("portrait", "Portrait"), ("landscape", "Landscape")]),
             opt("border", "Page borders", "select", "no", [("no", "No"), ("yes", "Yes")]),
         ], cta="Combine pages"),
    dict(id="split-half", name="Split Pages in Half", group="Page Layout", icon="half", fn=x.split_half,
         desc="Cut each page into two, for scanned book spreads or A3 sheets.",
         accept=PDF, options=[
             opt("direction", "Cut", "select", "vertical",
                 [("vertical", "Left and right halves"), ("horizontal", "Top and bottom halves")]),
         ], cta="Split pages"),
]

CONVERT_MORE = [
    dict(id="pdf-to-word", name="PDF to Word", group="Convert from PDF", icon="word", fn=x.pdf_to_word,
         desc="Turn a PDF into an editable Word document with headings, tables and images.",
         accept=PDF, options=[], cta="Convert to Word"),
    dict(id="pdf-to-excel", name="PDF to Excel", group="Convert from PDF", icon="sheet", fn=x.pdf_to_excel,
         desc="Pull tables out of a PDF into an Excel workbook.",
         accept=PDF, options=[
             opt("layout", "Layout", "select", "per_page",
                 [("per_page", "One sheet per page"), ("single", "All tables in one sheet")]),
         ], cta="Convert to Excel"),
    dict(id="pdf-to-ppt", name="PDF to PowerPoint", group="Convert from PDF", icon="slides", fn=x.pdf_to_ppt,
         desc="Turn each PDF page into a PowerPoint slide.",
         accept=PDF, options=[], cta="Convert to PowerPoint"),
    dict(id="look-scanned", name="Make PDF Look Scanned", group="Convert from PDF", icon="scan",
         fn=x.look_scanned,
         desc="Turn a digital PDF into one that looks like it went through a scanner.",
         accept=PDF, options=[
             opt("color", "Colour", "select", "gray",
                 [("gray", "Grayscale"), ("color", "Colour"), ("bw", "Black & white")]),
             opt("tilt", "Tilt", "select", "slight", [("none", "None"), ("slight", "Slight"), ("more", "Noticeable")]),
             opt("noise", "Grain", "select", "medium",
                 [("none", "None"), ("low", "Low"), ("medium", "Medium"), ("high", "High")]),
             opt("blur", "Softness", "select", "slight", [("none", "Sharp"), ("slight", "Slight"), ("more", "Soft")]),
             opt("paper", "Paper", "select", "off-white",
                 [("white", "White"), ("off-white", "Off-white"), ("yellowed", "Yellowed / old")]),
             opt("border", "Scanner edge shadow", "select", "yes", [("yes", "Yes"), ("no", "No")]),
             opt("dpi", "Resolution", "select", "150",
                 [("100", "100 dpi (small file)"), ("150", "150 dpi"), ("200", "200 dpi"), ("300", "300 dpi")]),
         ], cta="Make it look scanned"),
    dict(id="extract-images", name="Extract Images", group="Convert from PDF", icon="images", fn=x.extract_images,
         desc="Save every picture embedded in a PDF at its original quality.",
         accept=PDF, options=[
             opt("min_size", "Skip images smaller than (px)", "number", "50"),
         ], cta="Extract images"),
    dict(id="html-to-pdf", name="HTML to PDF", group="Convert to PDF", icon="code", fn=x.html_to_pdf,
         desc="Convert saved web pages and HTML files to PDF.",
         accept=HTML, multiple=True, options=[], cta="Convert to PDF",
         requires=p.office_available),
]

SECURITY_MORE = [
    dict(id="metadata", name="Edit Metadata", group="Security", icon="tag", fn=x.edit_metadata, ui="metadata",
         desc="View and change a PDF's title, author, subject and keywords, or remove them.",
         accept=PDF, options=[
             opt("title", "Title", "text", ""), opt("author", "Author", "text", ""),
             opt("subject", "Subject", "text", ""), opt("keywords", "Keywords", "text", ""),
             opt("creator", "Creator", "text", ""), opt("producer", "Producer", "text", ""),
         ], cta="Save metadata"),
]

TOOLS = [
    # ---------------- Edit & Sign
    *EDIT_SIGN,
    # ---------------- Organize
    dict(id="merge", name="Merge PDF", group="Organize", icon="merge", fn=p.merge,
         desc="Combine several PDFs into one document, in the order you choose.",
         accept=PDF, multiple=True, sortable=True, options=[], cta="Merge PDFs"),
    dict(id="split", name="Split PDF", group="Organize", icon="split", fn=p.split,
         desc="Break a PDF apart by page ranges, every N pages, bookmarks or file size.",
         accept=PDF, options=[
             opt("mode", "Split mode", "select", "ranges", [
                 ("ranges", "Custom ranges (one file per range)"),
                 ("every", "Every page as its own file"),
                 ("extract", "Extract selected pages into one file"),
                 ("every_n", "Every N pages"),
                 ("bookmarks", "By bookmarks (chapters)"),
                 ("size", "By file size")]),
             opt("ranges", "Pages", "text", "1-2,3-", help="Example: 1-3,5,8-",
                 show_if={"mode": ["ranges", "extract"]}),
             opt("every_n", "Pages per file", "number", "2", show_if={"mode": ["every_n"]}),
             opt("max_mb", "Max size per file (MB)", "number", "5", show_if={"mode": ["size"]}),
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
    *ORGANIZE_MORE,
    # ---------------- Optimize
    dict(id="compress", name="Compress PDF", group="Optimize", icon="compress", fn=p.compress,
         desc="Shrink PDF file size by optimizing images and internal structure.",
         accept=PDF, options=[
             opt("level", "Compression", "select", "recommended", [
                 ("low", "Light: best quality"), ("recommended", "Recommended: balanced"),
                 ("extreme", "Strong: smallest file")]),
         ], cta="Compress PDF"),
    *OPTIMIZE_MORE,
    *LAYOUT,
    # ---------------- Convert
    dict(id="pdf-to-jpg", name="PDF to JPG", group="Convert from PDF", icon="image", fn=p.pdf_to_image,
         desc="Turn every page of a PDF into a JPG or PNG image.",
         accept=PDF, options=[
             opt("fmt", "Image format", "select", "jpg", [("jpg", "JPG"), ("png", "PNG")]),
             opt("dpi", "Resolution", "select", "150", [("72", "Screen (72 dpi)"), ("150", "Standard (150 dpi)"),
                                                       ("300", "Print (300 dpi)")]),
         ], cta="Convert to images"),
    dict(id="jpg-to-pdf", name="JPG to PDF", group="Convert to PDF", icon="pdf", fn=p.image_to_pdf,
         desc="Turn photos and images (JPG, PNG, WebP and more) into a single PDF.",
         accept=IMAGES, multiple=True, sortable=True, options=[
             opt("page_size", "Page size", "select", "fit", [("fit", "Fit to image"), ("a4", "A4"),
                                                             ("letter", "US Letter")]),
             opt("orientation", "Orientation", "select", "auto",
                 [("auto", "Automatic"), ("portrait", "Portrait"), ("landscape", "Landscape")],
                 show_if={"page_size": ["a4", "letter"]}),
             opt("margin", "Margin", "select", "none", [("none", "None"), ("small", "Small"), ("large", "Large")]),
         ], cta="Create PDF"),
    dict(id="office-to-pdf", name="Office to PDF", group="Convert to PDF", icon="doc", fn=p.office_to_pdf,
         desc="Convert Word, Excel, PowerPoint and OpenDocument files to PDF.",
         accept=OFFICE, multiple=True, options=[], cta="Convert to PDF",
         requires=p.office_available),
    dict(id="pdf-to-text", name="PDF to Text", group="Convert from PDF", icon="text", fn=p.pdf_to_text,
         desc="Pull the text out of a PDF into a plain .txt file.",
         accept=PDF, options=[], cta="Extract text"),
    *CONVERT_MORE,
    # ---------------- Edit
    dict(id="page-numbers", name="Add Page Numbers", group="Edit & Sign", icon="numbers", fn=p.page_numbers,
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
    dict(id="watermark", name="Watermark PDF", group="Edit & Sign", icon="stamp", fn=p.watermark,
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
    *SECURITY_MORE,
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


def _setup_ocr_options():
    langs = x.ocr_languages()
    if not langs:
        return
    choices = [(code, x.LANG_NAMES.get(code, code)) for code in sorted(
        langs, key=lambda c: (c != "eng", x.LANG_NAMES.get(c, c)))]
    BY_ID["ocr"]["options"] = [
        opt("lang", "Document language", "select", "eng" if "eng" in langs else langs[0], choices),
        opt("dpi", "Scan quality", "select", "300", [("200", "Fast"), ("300", "Accurate")]),
    ]


_setup_ocr_options()
