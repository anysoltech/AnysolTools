namespace AnysolSuite.Tools;

/// <summary>Tool registry: one entry per tool. The front end renders itself from this list
/// (served at /api/config), so adding a tool here is enough to show it.</summary>
public static class Registry
{
    private static readonly string[] Pdf = [".pdf"];
    private static readonly string[] None = [];
    private static readonly string[] Any = ["*"];
    private static readonly string[] ImageTypes = [".jpg", ".jpeg", ".png", ".webp", ".bmp", ".gif", ".tif", ".tiff"];

    private static readonly Choice[] SizeChoices =
        [new("a4", "A4"), new("letter", "US Letter"), new("legal", "US Legal"), new("a3", "A3"), new("a5", "A5")];

    private static ToolOption Opt(string name, string label, string type = "text", string def = "",
        Choice[]? choices = null, string? help = null, (string Key, string[] Values)? showIf = null) =>
        new(name, label, type, def, choices, help,
            showIf is { } s ? new Dictionary<string, string[]> { [s.Key] = s.Values } : null);

    private static Choice[] C(params (string Value, string Label)[] items) => items.Select(i => new Choice(i.Value, i.Label)).ToArray();

    public static readonly IReadOnlyList<ToolDef> Tools = Build();

    private static List<ToolDef> Build()
    {
        var tools = new List<ToolDef>
        {
            // ---------------- Edit & Sign
            new() { Id = "edit", Name = "Edit PDF", Group = "Edit & Sign", Icon = "edit", Run = Edit.EditPdf, Ui = "editor",
                Desc = "Add text, images, shapes, highlights and whiteout directly on your pages.",
                Accept = Pdf, Cta = "Save changes" },
            new() { Id = "sign", Name = "Sign PDF", Group = "Edit & Sign", Icon = "sign", Run = Edit.EditPdf, Ui = "editor",
                Desc = "Draw, type or upload your signature and place it anywhere on the document.",
                Accept = Pdf, Cta = "Save signed PDF", Mode = "sign" },
            new() { Id = "fill-form", Name = "Fill PDF Form", Group = "Edit & Sign", Icon = "form", Run = Forms.Fill, Ui = "form",
                Desc = "Fill in the fields of a PDF form and optionally lock the answers in.",
                Accept = Pdf, Cta = "Save filled form", Options =
                [
                    Opt("flatten_after", "After filling", "select", "no",
                        C(("no", "Keep fields editable"), ("yes", "Flatten (lock answers)"))),
                ] },
            new() { Id = "header-footer", Name = "Header & Footer", Group = "Edit & Sign", Icon = "header", Run = Edit.HeaderFooter,
                Desc = "Add headers and footers with page numbers, dates, file name or Bates numbers.",
                Accept = Pdf, Cta = "Add header & footer", Options =
                [
                    Opt("header_left", "Header left"), Opt("header_center", "Header center"),
                    Opt("header_right", "Header right", def: "{date}"),
                    Opt("footer_left", "Footer left", def: "{filename}"), Opt("footer_center", "Footer center"),
                    Opt("footer_right", "Footer right", def: "Page {n} of {total}",
                        help: "Placeholders: {n} {total} {date} {filename} {bates}"),
                    Opt("bates_prefix", "Bates prefix", help: "Used by {bates}, e.g. ANY-000001"),
                    Opt("bates_start", "Bates start number", "number", "1"),
                    Opt("font_size", "Font size", "number", "10"),
                    Opt("color", "Color", "color", "#333333"),
                    Opt("pages", "Pages", def: "all"),
                ] },

            // ---------------- Organize
            new() { Id = "merge", Name = "Merge PDF", Group = "Organize", Icon = "merge", Run = Organize.Merge,
                Desc = "Combine several PDFs into one document, in the order you choose.",
                Accept = Pdf, Multiple = true, Sortable = true, Cta = "Merge PDFs" },
            new() { Id = "split", Name = "Split PDF", Group = "Organize", Icon = "split", Run = Organize.Split,
                Desc = "Break a PDF apart by page ranges, every N pages, bookmarks or file size.",
                Accept = Pdf, Cta = "Split PDF", Options =
                [
                    Opt("mode", "Split mode", "select", "ranges", C(
                        ("ranges", "Custom ranges (one file per range)"), ("every", "Every page as its own file"),
                        ("extract", "Extract selected pages into one file"), ("every_n", "Every N pages"),
                        ("bookmarks", "By bookmarks (chapters)"), ("size", "By file size"))),
                    Opt("ranges", "Pages", def: "1-2,3-", help: "Example: 1-3,5,8-", showIf: ("mode", ["ranges", "extract"])),
                    Opt("every_n", "Pages per file", "number", "2", showIf: ("mode", ["every_n"])),
                    Opt("max_mb", "Max size per file (MB)", "number", "5", showIf: ("mode", ["size"])),
                ] },
            new() { Id = "reorder", Name = "Reorder Pages", Group = "Organize", Icon = "reorder", Run = Organize.Reorder,
                Desc = "Put pages in a new order. Pages you leave out are dropped.",
                Accept = Pdf, Cta = "Reorder pages", Options =
                [
                    Opt("order", "New page order", help: "Example: 3,1,2,4- (4- means 4 to the end)"),
                ] },
            new() { Id = "remove-pages", Name = "Remove Pages", Group = "Organize", Icon = "trash", Run = Organize.RemovePages,
                Desc = "Delete the pages you don't need from a PDF.",
                Accept = Pdf, Cta = "Remove pages", Options = [Opt("pages", "Pages to remove", help: "Example: 2,5-7")] },
            new() { Id = "rotate", Name = "Rotate PDF", Group = "Organize", Icon = "rotate", Run = Organize.Rotate,
                Desc = "Turn all pages, or only some, by 90, 180 or 270 degrees.",
                Accept = Pdf, Cta = "Rotate PDF", Options =
                [
                    Opt("angle", "Rotate by", "select", "90",
                        C(("90", "90° clockwise"), ("180", "180°"), ("270", "90° counter-clockwise"))),
                    Opt("pages", "Pages", def: "all", help: "'all' or a list such as 1,3-5"),
                ] },
            new() { Id = "organize", Name = "Organize Pages", Group = "Organize", Icon = "grid", Run = Organize.OrganizePages, Ui = "organizer",
                Desc = "See every page as a thumbnail: drag to reorder, rotate, delete or add blank pages, across several PDFs.",
                Accept = Pdf, Multiple = true, Cta = "Save PDF" },
            new() { Id = "alternate-mix", Name = "Alternate & Mix", Group = "Organize", Icon = "mix", Run = Organize.AlternateMix,
                Desc = "Interleave pages from two or more PDFs, such as separately scanned front and back sides.",
                Accept = Pdf, Multiple = true, Sortable = true, Cta = "Mix PDFs", Options =
                [
                    Opt("reverse_second", "Second file order", "select", "no",
                        C(("no", "Normal"), ("yes", "Reversed (back sides scanned last-to-first)"))),
                ] },

            new() { Id = "remove-blank", Name = "Remove Blank Pages", Group = "Organize", Icon = "blank", Run = Extras.RemoveBlank,
                Desc = "Find and delete empty pages, such as blank backs from double-sided scans.",
                Accept = Pdf, Cta = "Remove blank pages", Options =
                [
                    Opt("sensitivity", "Treat as blank", "select", "normal", C(
                        ("strict", "Only completely empty pages"), ("normal", "Nearly empty pages (recommended)"),
                        ("loose", "Pages with specks or scanner noise"))),
                ] },

            // ---------------- Optimize
            new() { Id = "compress", Name = "Compress PDF", Group = "Optimize", Icon = "compress", Run = Optimize.Compress,
                Desc = "Shrink PDF file size by optimizing images and internal structure.",
                Accept = Pdf, Cta = "Compress PDF", Options =
                [
                    Opt("level", "Compression", "select", "recommended", C(
                        ("low", "Light: best quality"), ("recommended", "Recommended: balanced"),
                        ("extreme", "Strong: smallest file"))),
                ] },
            new() { Id = "ocr", Name = "OCR PDF", Group = "Optimize", Icon = "ocr", Run = Optimize.Ocr, Requires = Optimize.OcrAvailable,
                Desc = "Make scanned PDFs searchable and selectable by recognizing the text.",
                Accept = Pdf, Cta = "Make searchable" },
            new() { Id = "grayscale", Name = "Grayscale PDF", Group = "Optimize", Icon = "contrast", Run = Optimize.Grayscale,
                Desc = "Convert text, graphics and images to black and white for cheaper printing.",
                Accept = Pdf, Cta = "Convert to grayscale" },
            new() { Id = "flatten", Name = "Flatten PDF", Group = "Optimize", Icon = "layers", Run = Optimize.Flatten,
                Desc = "Merge form fields, comments and annotations into the page so they can't be changed.",
                Accept = Pdf, Cta = "Flatten PDF" },
            new() { Id = "repair", Name = "Repair PDF", Group = "Optimize", Icon = "wrench", Run = Optimize.Repair,
                Desc = "Recover damaged or corrupt PDFs that won't open properly.",
                Accept = Pdf, Cta = "Repair PDF" },

            // ---------------- Page layout
            new() { Id = "crop", Name = "Crop PDF", Group = "Page Layout", Icon = "crop", Run = Organize.Crop,
                Desc = "Trim white margins automatically, or crop by exact margins.",
                Accept = Pdf, Cta = "Crop PDF", Options =
                [
                    Opt("mode", "Crop mode", "select", "auto",
                        C(("auto", "Automatic: trim white space"), ("manual", "Manual margins"))),
                    Opt("top", "Top (mm)", "number", "10", showIf: ("mode", ["manual"])),
                    Opt("right", "Right (mm)", "number", "10", showIf: ("mode", ["manual"])),
                    Opt("bottom", "Bottom (mm)", "number", "10", showIf: ("mode", ["manual"])),
                    Opt("left", "Left (mm)", "number", "10", showIf: ("mode", ["manual"])),
                    Opt("pages", "Pages", def: "all"),
                ] },
            new() { Id = "resize-pages", Name = "Resize Pages", Group = "Page Layout", Icon = "resize", Run = Organize.ResizePages,
                Desc = "Change the paper size of every page, scaling the content to fit.",
                Accept = Pdf, Cta = "Resize pages", Options =
                [
                    Opt("size", "Paper size", "select", "a4", SizeChoices),
                    Opt("orientation", "Orientation", "select", "auto",
                        C(("auto", "Match each page"), ("portrait", "Portrait"), ("landscape", "Landscape"))),
                ] },
            new() { Id = "n-up", Name = "Pages per Sheet", Group = "Page Layout", Icon = "nup", Run = Organize.NUp,
                Desc = "Print several pages on one sheet (2, 4, 6 or 9 up) to save paper.",
                Accept = Pdf, Cta = "Combine pages", Options =
                [
                    Opt("per_sheet", "Pages per sheet", "select", "2", C(("2", "2"), ("4", "4"), ("6", "6"), ("9", "9"))),
                    Opt("size", "Sheet size", "select", "a4", SizeChoices),
                    Opt("orientation", "Orientation", "select", "auto",
                        C(("auto", "Best fit"), ("portrait", "Portrait"), ("landscape", "Landscape"))),
                    Opt("border", "Page borders", "select", "no", C(("no", "No"), ("yes", "Yes"))),
                ] },
            new() { Id = "booklet", Name = "PDF Booklet", Group = "Page Layout", Icon = "book", Run = Organize.Booklet,
                Desc = "Arrange pages to print double-sided and fold into a booklet or zine, in the right order.",
                Accept = Pdf, Cta = "Make booklet", Options =
                [
                    Opt("size", "Sheet size", "select", "a4", SizeChoices),
                    Opt("binding", "Binding", "select", "left", C(("left", "Left (English, Hindi)"), ("right", "Right (Arabic, Urdu)"))),
                    Opt("margin", "Margin", "select", "small", C(("none", "None"), ("small", "Small"), ("large", "Large"))),
                    Opt("fold_line", "Fold mark", "select", "no", C(("no", "No"), ("yes", "Yes"))),
                ],
                Help = "Print double-sided, flipping on the short edge, then fold the stack in half." },
            new() { Id = "split-half", Name = "Split Pages in Half", Group = "Page Layout", Icon = "half", Run = Organize.SplitHalf,
                Desc = "Cut each page into two, for scanned book spreads or A3 sheets.",
                Accept = Pdf, Cta = "Split pages", Options =
                [
                    Opt("direction", "Cut", "select", "vertical",
                        C(("vertical", "Left and right halves"), ("horizontal", "Top and bottom halves"))),
                ] },

            // ---------------- Convert
            new() { Id = "pdf-to-jpg", Name = "PDF to JPG", Group = "Convert from PDF", Icon = "image", Run = Converters.PdfToImage,
                Desc = "Turn every page of a PDF into a JPG or PNG image.",
                Accept = Pdf, Cta = "Convert to images", Options =
                [
                    Opt("fmt", "Image format", "select", "jpg", C(("jpg", "JPG"), ("png", "PNG"))),
                    Opt("dpi", "Resolution", "select", "150",
                        C(("72", "Screen (72 dpi)"), ("150", "Standard (150 dpi)"), ("300", "Print (300 dpi)"))),
                ] },
            new() { Id = "jpg-to-pdf", Name = "JPG to PDF", Group = "Convert to PDF", Icon = "pdf", Run = Converters.ImageToPdf,
                Desc = "Turn photos and images (JPG, PNG, WebP and more) into a single PDF.",
                Accept = ImageTypes, Multiple = true, Sortable = true, Cta = "Create PDF", Options =
                [
                    Opt("page_size", "Page size", "select", "fit", C(("fit", "Fit to image"), ("a4", "A4"), ("letter", "US Letter"))),
                    Opt("orientation", "Orientation", "select", "auto",
                        C(("auto", "Automatic"), ("portrait", "Portrait"), ("landscape", "Landscape")),
                        showIf: ("page_size", ["a4", "letter"])),
                    Opt("margin", "Margin", "select", "none", C(("none", "None"), ("small", "Small"), ("large", "Large"))),
                ] },
            new() { Id = "pdf-to-text", Name = "PDF to Text", Group = "Convert from PDF", Icon = "text", Run = Converters.PdfToText,
                Desc = "Pull the text out of a PDF into a plain .txt file.",
                Accept = Pdf, Cta = "Extract text" },
            new() { Id = "pdf-to-word", Name = "PDF to Word", Group = "Convert from PDF", Icon = "word", Run = Converters.PdfToWord,
                Desc = "Turn a PDF into an editable Word document with headings, tables and images.",
                Accept = Pdf, Cta = "Convert to Word" },
            new() { Id = "pdf-to-excel", Name = "PDF to Excel", Group = "Convert from PDF", Icon = "sheet", Run = Converters.PdfToExcel,
                Desc = "Pull tables out of a PDF into an Excel workbook.",
                Accept = Pdf, Cta = "Convert to Excel", Options =
                [
                    Opt("layout", "Layout", "select", "per_page",
                        C(("per_page", "One sheet per page"), ("single", "All tables in one sheet"))),
                ] },
            new() { Id = "pdf-to-ppt", Name = "PDF to PowerPoint", Group = "Convert from PDF", Icon = "slides", Run = Converters.PdfToPpt,
                Desc = "Turn each PDF page into a PowerPoint slide.",
                Accept = Pdf, Cta = "Convert to PowerPoint" },
            new() { Id = "look-scanned", Name = "Make PDF Look Scanned", Group = "Convert from PDF", Icon = "scan", Run = Converters.LookScanned,
                Desc = "Turn a digital PDF into one that looks like it went through a scanner.",
                Accept = Pdf, Cta = "Make it look scanned", Options =
                [
                    Opt("color", "Colour", "select", "gray", C(("gray", "Grayscale"), ("color", "Colour"), ("bw", "Black & white"))),
                    Opt("tilt", "Tilt", "select", "slight", C(("none", "None"), ("slight", "Slight"), ("more", "Noticeable"))),
                    Opt("noise", "Grain", "select", "medium", C(("none", "None"), ("low", "Low"), ("medium", "Medium"), ("high", "High"))),
                    Opt("blur", "Softness", "select", "slight", C(("none", "Sharp"), ("slight", "Slight"), ("more", "Soft"))),
                    Opt("paper", "Paper", "select", "off-white",
                        C(("white", "White"), ("off-white", "Off-white"), ("yellowed", "Yellowed / old"))),
                    Opt("border", "Scanner edge shadow", "select", "yes", C(("yes", "Yes"), ("no", "No"))),
                    Opt("dpi", "Resolution", "select", "150",
                        C(("100", "100 dpi (small file)"), ("150", "150 dpi"), ("200", "200 dpi"), ("300", "300 dpi"))),
                ] },
            new() { Id = "extract-images", Name = "Extract Images", Group = "Convert from PDF", Icon = "images", Run = Converters.ExtractImages,
                Desc = "Save every picture embedded in a PDF at its original quality.",
                Accept = Pdf, Cta = "Extract images", Options = [Opt("min_size", "Skip images smaller than (px)", "number", "50")] },
            new() { Id = "pdf-to-tiff", Name = "PDF to TIFF", Group = "Convert from PDF", Icon = "tiff", Run = Extras.PdfToTiff,
                Desc = "Turn a PDF into one multi-page TIFF, for archives, fax and document systems.",
                Accept = Pdf, Cta = "Convert to TIFF", Options =
                [
                    Opt("color", "Colour", "select", "color", C(("color", "Colour"), ("gray", "Grayscale"), ("bw", "Black & white (fax, smallest)"))),
                    Opt("dpi", "Resolution", "select", "200", C(("150", "150 dpi"), ("200", "200 dpi"), ("300", "300 dpi"))),
                ] },

            // ---------------- Edit
            new() { Id = "page-numbers", Name = "Add Page Numbers", Group = "Edit & Sign", Icon = "numbers", Run = Edit.PageNumbers,
                Desc = "Stamp page numbers on your PDF, with your choice of position and style.",
                Accept = Pdf, Cta = "Add page numbers", Options =
                [
                    Opt("position", "Position", "select", "bottom-center", C(
                        ("bottom-center", "Bottom center"), ("bottom-right", "Bottom right"), ("bottom-left", "Bottom left"),
                        ("top-center", "Top center"), ("top-right", "Top right"), ("top-left", "Top left"))),
                    Opt("template", "Format", "select", "Page {n} of {total}", C(
                        ("{n}", "1"), ("Page {n}", "Page 1"), ("Page {n} of {total}", "Page 1 of 10"), ("{n} / {total}", "1 / 10"))),
                    Opt("start", "Start at", "number", "1"),
                    Opt("font_size", "Font size", "number", "11"),
                ] },
            new() { Id = "watermark", Name = "Watermark PDF", Group = "Edit & Sign", Icon = "stamp", Run = Edit.Watermark,
                Desc = "Place a text watermark such as CONFIDENTIAL or DRAFT across every page.",
                Accept = Pdf, Cta = "Add watermark", Options =
                [
                    Opt("text", "Watermark text", def: "CONFIDENTIAL"),
                    Opt("color", "Color", "color", "#d32f2f"),
                    Opt("opacity", "Opacity", "select", "0.15",
                        C(("0.08", "Faint"), ("0.15", "Light"), ("0.3", "Medium"), ("0.6", "Strong"))),
                    Opt("font_size", "Font size", "number", "60"),
                    Opt("angle", "Angle", "select", "45", C(("0", "Horizontal"), ("45", "Diagonal"), ("90", "Vertical"))),
                ] },

            new() { Id = "stamp-image", Name = "Add Logo to PDF", Group = "Edit & Sign", Icon = "logo", Run = Extras.StampImage,
                Desc = "Stamp your logo, seal or any image on every page, with the position and transparency you want.",
                Accept = [".pdf", ".png", ".jpg", ".jpeg", ".webp"], Multiple = true, Cta = "Add logo", Options =
                [
                    Opt("position", "Position", "select", "center", C(
                        ("center", "Center"), ("top-left", "Top left"), ("top-center", "Top center"), ("top-right", "Top right"),
                        ("bottom-left", "Bottom left"), ("bottom-center", "Bottom center"), ("bottom-right", "Bottom right"))),
                    Opt("size", "Width (% of page)", "number", "25"),
                    Opt("opacity", "Opacity", "select", "0.5",
                        C(("0.15", "Faint"), ("0.3", "Light"), ("0.5", "Medium"), ("1", "Solid"))),
                    Opt("pages", "Pages", def: "all"),
                ],
                Help = "Add one PDF and one image (PNG with a transparent background works best)." },

            // ---------------- Security
            new() { Id = "protect", Name = "Protect PDF", Group = "Security", Icon = "lock", Run = Security.Protect,
                Desc = "Add a password with strong AES-256 encryption.",
                Accept = Pdf, Cta = "Protect PDF", Options = [Opt("password", "Password", "password")] },
            new() { Id = "unlock", Name = "Unlock PDF", Group = "Security", Icon = "unlock", Run = Security.Unlock,
                Desc = "Remove the password from a PDF you're allowed to open.",
                Accept = Pdf, Cta = "Unlock PDF", Options = [Opt("password", "Current password", "password")] },
            new() { Id = "metadata", Name = "Edit Metadata", Group = "Security", Icon = "tag", Run = Security.EditMetadata, Ui = "metadata",
                Desc = "View and change a PDF's title, author, subject and keywords, or remove them.",
                Accept = Pdf, Cta = "Save metadata", Options =
                [
                    Opt("title", "Title"), Opt("author", "Author"), Opt("subject", "Subject"),
                    Opt("keywords", "Keywords"), Opt("creator", "Creator"), Opt("producer", "Producer"),
                ] },

            new() { Id = "redact", Name = "Redact PDF", Group = "Security", Icon = "redact", Run = Extras.Redact,
                Desc = "Permanently black out names, numbers or emails. The hidden text is removed, not just covered.",
                Accept = Pdf, Cta = "Redact PDF", Options =
                [
                    Opt("terms", "Words to redact", help: "Separate with commas, e.g. John Smith, ACME Ltd"),
                    Opt("emails", "Email addresses", "select", "no", C(("no", "Keep"), ("yes", "Redact all"))),
                    Opt("numbers", "Phone and account numbers", "select", "no", C(("no", "Keep"), ("yes", "Redact all (7+ digits)"))),
                    Opt("match_case", "Match case", "select", "no", C(("no", "No"), ("yes", "Yes"))),
                    Opt("color", "Box colour", "select", "black", C(("black", "Black"), ("white", "White"))),
                ] },
            new() { Id = "compare", Name = "Compare PDF", Group = "Security", Icon = "compare", Run = Extras.Compare,
                Desc = "Spot every difference between two versions of a document, highlighted page by page.",
                Accept = Pdf, Multiple = true, Sortable = true, Cta = "Compare PDFs",
                Help = "Add the original first, then the changed version." },
            new() { Id = "sanitize", Name = "Remove Hidden Data", Group = "Security", Icon = "shield", Run = Extras.Sanitize,
                Desc = "Strip metadata, scripts, attachments and comments before you share a PDF.",
                Accept = Pdf, Cta = "Clean PDF", Options =
                [
                    Opt("metadata", "Metadata (author, software, XMP)", "select", "yes", C(("yes", "Remove"), ("no", "Keep"))),
                    Opt("scripts", "JavaScript and actions", "select", "yes", C(("yes", "Remove"), ("no", "Keep"))),
                    Opt("attachments", "Attached files", "select", "yes", C(("yes", "Remove"), ("no", "Keep"))),
                    Opt("annotations", "Comments and markup", "select", "comments", C(
                        ("keep", "Keep"), ("comments", "Remove comments (keep links and form fields)"),
                        ("all", "Remove comments and links (keep form fields)"))),
                ] },

            // ---------------- Images
            new() { Id = "compress-image", Name = "Compress Image", Group = "Images", Icon = "compress", Run = Images.Compress,
                Desc = "Make JPG, PNG and WebP images smaller while keeping them sharp.",
                Accept = [".jpg", ".jpeg", ".png", ".webp"], Multiple = true, Cta = "Compress images", Options =
                [
                    Opt("quality", "Quality", "select", "70", C(("85", "High"), ("70", "Balanced"), ("50", "Small file"))),
                ] },
            new() { Id = "resize-image", Name = "Resize Image", Group = "Images", Icon = "resize", Run = Images.Resize,
                Desc = "Change image dimensions by pixels or by percentage.",
                Accept = ImageTypes, Multiple = true, Cta = "Resize images", Options =
                [
                    Opt("by", "Resize by", "select", "percent", C(("percent", "Percentage"), ("pixels", "Pixels"))),
                    Opt("percent", "Scale (%)", "number", "50", showIf: ("by", ["percent"])),
                    Opt("width", "Width (px)", "number", "", showIf: ("by", ["pixels"])),
                    Opt("height", "Height (px)", "number", "", help: "Fill one side to keep the aspect ratio",
                        showIf: ("by", ["pixels"])),
                ] },
            new() { Id = "convert-image", Name = "Convert Image", Group = "Images", Icon = "convert", Run = Images.ConvertImage,
                Desc = "Convert between JPG, PNG and WebP (and from BMP, GIF, TIFF).",
                Accept = ImageTypes, Multiple = true, Cta = "Convert images", Options =
                [
                    Opt("to", "Convert to", "select", "jpg", C(("jpg", "JPG"), ("png", "PNG"), ("webp", "WebP"))),
                ] },
            new() { Id = "rotate-image", Name = "Rotate Image", Group = "Images", Icon = "rotate", Run = Extras.RotateImage,
                Desc = "Turn images by 90 or 180 degrees, or flip them like a mirror.",
                Accept = ImageTypes, Multiple = true, Cta = "Rotate images", Options =
                [
                    Opt("angle", "Rotate by", "select", "90",
                        C(("0", "Don't rotate"), ("90", "90° clockwise"), ("180", "180°"), ("270", "90° counter-clockwise"))),
                    Opt("flip", "Flip", "select", "none", C(("none", "No flip"), ("horizontal", "Mirror left-right"), ("vertical", "Upside-down mirror"))),
                ] },
            new() { Id = "watermark-image", Name = "Watermark Image", Group = "Images", Icon = "stamp", Run = Extras.WatermarkImage,
                Desc = "Protect your photos with a text watermark, once or tiled across the picture.",
                Accept = ImageTypes, Multiple = true, Cta = "Add watermark", Options =
                [
                    Opt("text", "Watermark text", def: "© Anysol Technologies"),
                    Opt("layout", "Placement", "select", "center", C(
                        ("center", "Center"), ("diagonal", "Diagonal"), ("tile", "Tiled across the image"), ("bottom-right", "Bottom right corner"))),
                    Opt("color", "Color", "color", "#ffffff"),
                    Opt("opacity", "Opacity", "select", "0.35", C(("0.15", "Faint"), ("0.35", "Light"), ("0.6", "Medium"), ("0.9", "Strong"))),
                    Opt("size", "Text size (% of image)", "number", "8"),
                ] },
            new() { Id = "image-to-text", Name = "Image to Text", Group = "Images", Icon = "ocr", Run = Extras.ImageToText, Requires = Optimize.OcrAvailable,
                Desc = "Copy the text out of photos, screenshots and scans with OCR.",
                Accept = ImageTypes, Multiple = true, Cta = "Extract text" },
        };
        tools.AddRange(Utilities());
        tools.AddRange(BrowserApps());
        var langs = Optimize.OcrLanguages();
        if (langs.Count > 0)
        {
            tools.First(t => t.Id == "image-to-text").Options =
            [
                Opt("lang", "Text language", "select", langs.Contains("eng") ? "eng" : langs[0],
                    langs.Select(l => new Choice(l, Optimize.LangNames.GetValueOrDefault(l, l))).ToArray()),
            ];
            tools.First(t => t.Id == "ocr").Options =
            [
                Opt("lang", "Document language", "select", langs.Contains("eng") ? "eng" : langs[0],
                    langs.Select(l => new Choice(l, Optimize.LangNames.GetValueOrDefault(l, l))).ToArray()),
                Opt("dpi", "Scan quality", "select", "300", C(("200", "Fast"), ("300", "Accurate"))),
            ];
        }
        return tools;
    }


    private static Choice[] YesNo(string yes = "Yes", string no = "No") => C(("yes", yes), ("no", no));

    /// <summary>Tools beyond PDF and images: text, developer, QR and barcodes, files, calculators.</summary>
    /// <summary>Tools that run entirely in the browser (wwwroot/ui/apps/{Mode}.mjs): nothing is uploaded
    /// and the server does no work for them.</summary>
    private static IEnumerable<ToolDef> BrowserApps()
    {
        static string InBrowser(ToolContext _) => throw new ToolException("This tool runs in your browser.");
        ToolDef App(string id, string name, string group, string icon, string mode, string desc) =>
            new() { Id = id, Name = name, Group = group, Icon = icon, Run = InBrowser, Ui = "app", Mode = mode, Desc = desc, Accept = None };
        yield return App("compare-files", "Compare Files & Folders", "Files", "diff2", "compare",
            "Side-by-side compare of text, code, PDF, Word and Excel files, whole folders or ZIPs, and images. Merge changes either way.");
        yield return App("regex-tester", "Regex Tester", "Developer", "regex", "regex",
            "Test regular expressions live: highlighted matches, groups and a replace preview.");
        yield return App("color-converter", "Color Converter", "Developer", "palette", "color",
            "Convert HEX, RGB, HSL and CMYK, get tints and shades, and check text contrast for accessibility.");
        yield return App("base-converter", "Number Base Converter", "Developer", "binary", "base",
            "Convert between binary, octal, decimal, hex and any base, and turn text into binary or hex.");
        yield return App("number-to-words", "Number to Words", "Calculators", "words", "numwords",
            "Write amounts in words for cheques and invoices, in lakh and crore or million and billion.");
        yield return App("sip-calculator", "SIP Calculator", "Calculators", "growth", "sip",
            "Estimate the growth of a SIP, step-up SIP or lump sum investment, year by year.");
        yield return App("pq-encrypt", "Quantum-safe Encrypt", "Encryption", "vault", "pqcrypt",
            "Encrypt files and messages with a password or a public key, using post-quantum ML-KEM-768 + X25519 and AES-256.");
        yield return App("pq-sign", "Quantum-safe Signatures", "Encryption", "seal", "pqsign",
            "Sign files and text with ML-DSA (NIST FIPS 204) and check signatures, so anyone can verify who sent it.");
        yield return App("password-strength", "Password Strength Checker", "Encryption", "gauge", "passcheck",
            "See how long a password would hold out against guessing, what makes it weak, and how to fix it.");
        yield return App("totp-generator", "2FA Code Generator", "Encryption", "otp", "totp",
            "Get the 6-digit sign-in codes for an authenticator setup key or QR link, to test or back up 2FA.");
        yield return App("photo-privacy", "Remove Photo Location & Metadata", "Images", "eyeoff", "photometa",
            "See and remove the GPS location, camera and date hidden in photos before you share them. No quality loss.");
        yield return App("image-base64", "Image to Base64", "Images", "b64", "imgb64",
            "Turn an image into a Base64 data URI for HTML, CSS or JSON, or decode Base64 back into an image.");
        yield return App("svg-to-png", "SVG to PNG", "Images", "svg", "svgpng",
            "Convert SVG graphics to PNG, JPG or WebP at any size, with a transparent or solid background.");
        yield return App("text-to-speech", "Text to Speech", "Text", "speaker", "tts",
            "Hear any text read aloud in English, Hindi and other languages, at the speed you like.");
        yield return App("crop-image", "Crop & Flip Image", "Images", "crop2", "cropimage",
            "Crop with preset ratios such as passport size, rotate, flip and resize, then save as JPG, PNG or WebP.");
        yield return App("image-collage", "Photo Collage", "Images", "collage", "collage",
            "Arrange 2 to 9 photos in a grid with spacing, rounded corners and a background colour, and save as one image.");
        yield return App("favicon-generator", "Favicon Generator", "Images", "favicon", "favicon",
            "Make a website icon from an image, text or emoji: favicon.ico plus PNG sizes for phones, with the HTML to paste.");
        yield return App("image-palette", "Color Palette from Image", "Images", "drops", "palette",
            "Pick out the main colours of a photo or logo, with HEX and RGB codes and CSS to copy.");
        yield return App("screen-recorder", "Screen Recorder", "Files", "record", "screenrec",
            "Record your screen, a window or a tab, with optional microphone, and save it as a video. Nothing is uploaded.");
        yield return App("image-redact", "Blur & Hide Parts of an Image", "Images", "blur", "redact",
            "Pixelate, blur or black out faces, number plates and account numbers in a photo or screenshot.");
        yield return App("cron-explainer", "Cron Expression Explainer", "Developer", "clock", "cron",
            "See what a cron schedule means in plain English and when it will run next.");
        yield return App("income-tax-calculator", "Income Tax Calculator", "Calculators", "tax", "incometax",
            "Compare the new and old tax regimes for FY 2026-27 and see which one saves you more.");
        yield return App("fd-rd-calculator", "FD & RD Calculator", "Calculators", "piggy", "fdrd",
            "Work out the maturity value and interest of a fixed deposit or recurring deposit.");
        yield return App("typing-test", "Typing Speed Test", "Text", "keyboard", "typing",
            "Measure your typing speed in words per minute and your accuracy, over 30 seconds to 2 minutes.");
    }

    private static IEnumerable<ToolDef> Utilities()
    {
        // ---------------- Text
        yield return new() { Id = "word-counter", Name = "Word Counter", Group = "Text", Icon = "count", Run = TextTools.WordCount, Inline = "text",
            Desc = "Count words, characters, sentences and paragraphs, with reading time and top keywords.",
            Accept = None, Cta = "Count", Options = [Opt("text", "Your text", "textarea")] };
        yield return new() { Id = "case-converter", Name = "Case Converter", Group = "Text", Icon = "case", Run = TextTools.ChangeCase, Inline = "text",
            Desc = "Switch text to UPPER, lower, Title, Sentence, camelCase, snake_case and more.",
            Accept = None, Cta = "Convert", Options =
            [
                Opt("text", "Your text", "textarea"),
                Opt("mode", "Convert to", "select", "upper", C(("upper", "UPPER CASE"), ("lower", "lower case"), ("title", "Title Case"),
                    ("sentence", "Sentence case"), ("camel", "camelCase"), ("pascal", "PascalCase"), ("snake", "snake_case"),
                    ("kebab", "kebab-case"), ("constant", "CONSTANT_CASE"), ("alternating", "aLtErNaTiNg"), ("invert", "iNVERT cASE"))),
            ] };
        yield return new() { Id = "text-diff", Name = "Compare Text", Group = "Text", Icon = "compare", Run = TextTools.Diff, Inline = "diff",
            Desc = "See what changed between two versions of a text, line by line.",
            Accept = None, Cta = "Compare", Options =
            [
                Opt("text_a", "Original text", "textarea"), Opt("text_b", "Changed text", "textarea"),
                Opt("ignore_case", "Ignore upper/lower case", "select", "no", YesNo()),
                Opt("ignore_space", "Ignore extra spaces", "select", "no", YesNo()),
            ] };
        yield return new() { Id = "line-tools", Name = "Sort & Clean Lines", Group = "Text", Icon = "reorder", Run = TextTools.Lines, Inline = "text",
            Desc = "Sort lines, remove duplicates or blanks, trim, reverse, shuffle, number or join them.",
            Accept = None, Cta = "Apply", Options =
            [
                Opt("text", "Your lines", "textarea"),
                Opt("action", "Action", "select", "sort", C(("sort", "Sort A to Z"), ("sort_desc", "Sort Z to A"), ("sort_num", "Sort by number"),
                    ("sort_len", "Sort by length"), ("dedupe", "Remove duplicate lines"), ("remove_empty", "Remove empty lines"),
                    ("trim", "Trim spaces"), ("reverse", "Reverse order"), ("shuffle", "Shuffle randomly"), ("number", "Number the lines"),
                    ("join", "Join into one line"))),
                Opt("separator", "Join with", def: ", ", help: "Use \\n for a new line or \\t for a tab", showIf: ("action", ["join"])),
                Opt("ignore_case", "Ignore upper/lower case", "select", "yes", YesNo(), showIf: ("action", ["sort", "sort_desc", "dedupe", "sort_num", "sort_len"])),
            ] };
        yield return new() { Id = "find-replace", Name = "Find & Replace", Group = "Text", Icon = "search", Run = TextTools.FindReplace, Inline = "text",
            Desc = "Replace words or patterns across a whole text at once, with optional regular expressions.",
            Accept = None, Cta = "Replace all", Options =
            [
                Opt("text", "Your text", "textarea"), Opt("find", "Find"), Opt("replace", "Replace with"),
                Opt("match_case", "Match case", "select", "no", YesNo()),
                Opt("whole_word", "Whole words only", "select", "no", YesNo()),
                Opt("regex", "Regular expression", "select", "no", YesNo(), help: "With Yes, use $1, $2 in the replacement for groups"),
            ] };
        yield return new() { Id = "lorem-ipsum", Name = "Lorem Ipsum Generator", Group = "Text", Icon = "text", Run = TextTools.LoremIpsum, Inline = "text",
            Desc = "Generate placeholder text for designs and mock-ups.",
            Accept = None, Cta = "Generate", Options =
            [
                Opt("count", "How many", "number", "3"),
                Opt("unit", "Of", "select", "paragraphs", C(("paragraphs", "Paragraphs"), ("sentences", "Sentences"), ("words", "Words"))),
                Opt("start_lorem", "Start with \"Lorem ipsum…\"", "select", "yes", YesNo()),
            ] };

        // ---------------- Developer
        yield return new() { Id = "json-formatter", Name = "JSON Formatter", Group = "Developer", Icon = "braces", Run = DevTools.Json, Inline = "text",
            Desc = "Pretty-print, minify, sort or validate JSON, with clear error positions.",
            Accept = None, Cta = "Format JSON", Options =
            [
                Opt("text", "JSON", "textarea"),
                Opt("action", "Action", "select", "format", C(("format", "Format (2 spaces)"), ("format4", "Format (4 spaces)"), ("minify", "Minify"), ("validate", "Validate only"))),
                Opt("sort_keys", "Sort keys A to Z", "select", "no", YesNo(), showIf: ("action", ["format", "format4", "minify"])),
            ] };
        yield return new() { Id = "xml-formatter", Name = "XML Formatter", Group = "Developer", Icon = "code", Run = DevTools.Xml, Inline = "text",
            Desc = "Indent or minify XML and check that it is well formed.",
            Accept = None, Cta = "Format XML", Options =
            [
                Opt("text", "XML", "textarea"),
                Opt("action", "Action", "select", "format", C(("format", "Format"), ("minify", "Minify"))),
            ] };
        yield return new() { Id = "base64", Name = "Base64 Encode / Decode", Group = "Developer", Icon = "binary", Run = DevTools.Base64, Inline = "text",
            Desc = "Encode text to Base64 or decode it back, including data: URLs and files hidden in Base64.",
            Accept = None, Cta = "Convert", Options =
            [
                Opt("action", "Action", "select", "encode", C(("encode", "Encode"), ("decode", "Decode"))),
                Opt("text", "Text", "textarea"),
                Opt("variant", "Alphabet", "select", "standard", C(("standard", "Standard"), ("url", "URL-safe (no padding)")), showIf: ("action", ["encode"])),
            ] };
        yield return new() { Id = "url-encoder", Name = "URL Encode / Decode", Group = "Developer", Icon = "link", Run = DevTools.UrlEncode, Inline = "text",
            Desc = "Percent-encode text for URLs and query strings, or decode it.",
            Accept = None, Cta = "Convert", Options =
            [
                Opt("action", "Action", "select", "encode", C(("encode", "Encode a value"), ("encode_url", "Clean up a full URL"), ("decode", "Decode"))),
                Opt("text", "Text", "textarea"),
            ] };
        yield return new() { Id = "hash-generator", Name = "Hash Generator", Group = "Encryption", Icon = "hash", Run = DevTools.HashText, Inline = "text",
            Desc = "SHA-256, SHA-512 and quantum-safe SHA3 of any text (plus legacy MD5 and SHA-1), with optional HMAC key.",
            Accept = None, Cta = "Generate hashes", Options =
            [
                Opt("text", "Text", "textarea"), Opt("hmac_key", "HMAC secret key (optional)", "password"),
                Opt("case", "Letters", "select", "lower", C(("lower", "lowercase"), ("upper", "UPPERCASE"))),
            ] };
        yield return new() { Id = "uuid-generator", Name = "UUID Generator", Group = "Developer", Icon = "key", Run = DevTools.Uuid, Inline = "text",
            Desc = "Create random v4 or time-ordered v7 UUIDs (GUIDs), up to 1,000 at once.",
            Accept = None, Cta = "Generate", Options =
            [
                Opt("count", "How many", "number", "5"),
                Opt("version", "Version", "select", "v4", C(("v4", "v4 (random)"), ("v7", "v7 (time-ordered)"))),
                Opt("format", "Format", "select", "standard", C(("standard", "Standard"), ("upper", "UPPERCASE"), ("nohyphen", "No hyphens"), ("braces", "{With braces}"))),
            ] };
        yield return new() { Id = "jwt-decoder", Name = "JWT Decoder", Group = "Developer", Icon = "token", Run = DevTools.Jwt, Inline = "text",
            Desc = "Read the header and claims of a JSON Web Token, with expiry shown as a date.",
            Accept = None, Cta = "Decode", Options = [Opt("token", "Token", "textarea")] };
        yield return new() { Id = "timestamp-converter", Name = "Timestamp Converter", Group = "Developer", Icon = "clock", Run = DevTools.Timestamp, Inline = "text",
            Desc = "Convert Unix timestamps and dates, and see the time in India, Dubai, London, New York and more.",
            Accept = None, Cta = "Convert", Options =
            [
                Opt("value", "Timestamp or date", def: "now", help: "e.g. 1767225600, 1767225600000 or 2026-01-01 10:30"),
            ] };
        yield return new() { Id = "password-generator", Name = "Password Generator", Group = "Encryption", Icon = "lock", Run = DevTools.Password, Inline = "text",
            Desc = "Create strong random passwords with the characters you choose.",
            Accept = None, Cta = "Generate", Options =
            [
                Opt("length", "Length", "number", "16"), Opt("count", "How many", "number", "5"),
                Opt("upper", "Capital letters (A-Z)", "select", "yes", YesNo()), Opt("lower", "Small letters (a-z)", "select", "yes", YesNo()),
                Opt("digits", "Numbers (0-9)", "select", "yes", YesNo()), Opt("symbols", "Symbols (!@#…)", "select", "yes", YesNo()),
                Opt("ambiguous", "Look-alike characters (I, l, 1, O, 0)", "select", "exclude", C(("exclude", "Leave out"), ("include", "Allow"))),
            ] };
        yield return new() { Id = "csv-json", Name = "CSV ⇄ JSON", Group = "Developer", Icon = "convert", Run = DevTools.CsvJson, Inline = "text",
            Desc = "Turn CSV into JSON, or a JSON array into CSV, with automatic delimiter detection.",
            Accept = None, Cta = "Convert", Options =
            [
                Opt("action", "Direction", "select", "csv2json", C(("csv2json", "CSV to JSON"), ("json2csv", "JSON to CSV"))),
                Opt("text", "Data", "textarea"),
                Opt("delimiter", "Delimiter", "select", "auto", C(("auto", "Detect automatically"), ("comma", "Comma"), ("semicolon", "Semicolon"), ("tab", "Tab"), ("pipe", "Pipe |"))),
                Opt("header", "First row is the header", "select", "yes", YesNo(), showIf: ("action", ["csv2json"])),
                Opt("types", "Numbers and true/false as values", "select", "yes", YesNo("Yes", "No, keep everything as text"), showIf: ("action", ["csv2json"])),
            ] };

        // ---------------- QR & Barcode
        var colours = new[] { Opt("fg", "Colour", "color", "#000000"), Opt("bg", "Background", "color", "#ffffff") };
        var fileFormat = Opt("file_format", "File type", "select", "png", C(("png", "PNG"), ("svg", "SVG (vector, for print)"), ("jpg", "JPG")));
        yield return new() { Id = "qr-code", Name = "QR Code Generator", Group = "QR & Barcode", Icon = "qr", Run = CodeTools.Qr, Inline = "image",
            Desc = "Make QR codes for links, Wi-Fi, UPI payments, WhatsApp, contacts, email, SMS or any text.",
            Accept = None, Cta = "Create QR code", Options =
            [
                Opt("kind", "QR code for", "select", "url", C(("url", "Website link"), ("text", "Plain text"), ("wifi", "Wi-Fi network"),
                    ("upi", "UPI payment"), ("whatsapp", "WhatsApp chat"), ("vcard", "Contact card (vCard)"), ("email", "Email"),
                    ("phone", "Phone call"), ("sms", "SMS"))),
                Opt("url", "Web address", def: "https://", showIf: ("kind", ["url", "vcard"])),
                Opt("text", "Text", "textarea", showIf: ("kind", ["text"])),
                Opt("wifi_ssid", "Network name (SSID)", showIf: ("kind", ["wifi"])),
                Opt("wifi_password", "Wi-Fi password", showIf: ("kind", ["wifi"])),
                Opt("wifi_security", "Security", "select", "WPA", C(("WPA", "WPA / WPA2 / WPA3"), ("WEP", "WEP"), ("nopass", "None (open)")), showIf: ("kind", ["wifi"])),
                Opt("wifi_hidden", "Hidden network", "select", "no", YesNo(), showIf: ("kind", ["wifi"])),
                Opt("upi_id", "UPI ID", help: "e.g. business@okhdfcbank", showIf: ("kind", ["upi"])),
                Opt("upi_name", "Payee name", showIf: ("kind", ["upi"])),
                Opt("upi_amount", "Amount in ₹ (optional)", "number", showIf: ("kind", ["upi"])),
                Opt("upi_note", "Note (optional)", showIf: ("kind", ["upi"])),
                Opt("vc_name", "Full name", showIf: ("kind", ["vcard"])),
                Opt("vc_company", "Company", showIf: ("kind", ["vcard"])),
                Opt("vc_title", "Job title", showIf: ("kind", ["vcard"])),
                Opt("vc_address", "Address", showIf: ("kind", ["vcard"])),
                Opt("phone", "Phone number", help: "With country code, e.g. +91 98xxxxxxxx", showIf: ("kind", ["phone", "sms", "whatsapp", "vcard"])),
                Opt("sms_body", "Message (optional)", showIf: ("kind", ["sms", "whatsapp"])),
                Opt("email_to", "Email address", showIf: ("kind", ["email", "vcard"])),
                Opt("email_subject", "Subject", showIf: ("kind", ["email"])),
                Opt("email_body", "Message", showIf: ("kind", ["email"])),
                Opt("size", "Size", "select", "512", C(("256", "Small (256 px)"), ("512", "Medium (512 px)"), ("1024", "Large (1024 px)"), ("2048", "Print (2048 px)"))),
                Opt("ecc", "Error correction", "select", "M", C(("L", "Low (7%)"), ("M", "Medium (15%)"), ("Q", "High (25%)"), ("H", "Highest (30%)"))),
                Opt("margin", "Quiet zone (modules)", "number", "2"),
                colours[0], colours[1], fileFormat,
            ] };
        yield return new() { Id = "barcode", Name = "Barcode Generator", Group = "QR & Barcode", Icon = "barcode", Run = CodeTools.Barcode, Inline = "image",
            Desc = "Create Code 128, EAN-13, UPC-A, Code 39, ITF, Data Matrix and PDF417 barcodes.",
            Accept = None, Cta = "Create barcode", Options =
            [
                Opt("format", "Barcode type", "select", "code128", C(("code128", "Code 128 (letters and numbers)"), ("ean13", "EAN-13 (retail, 12-13 digits)"),
                    ("upca", "UPC-A (retail US, 11-12 digits)"), ("ean8", "EAN-8 (7-8 digits)"), ("code39", "Code 39"), ("itf", "ITF (even digits)"),
                    ("datamatrix", "Data Matrix (2D)"), ("pdf417", "PDF417 (2D)"))),
                Opt("text", "Value", def: "ANYSOL-0001"),
                Opt("width", "Width (px)", "number", "600"),
                Opt("height", "Bar height (px)", "number", "160"),
                Opt("show_text", "Print the value under the bars", "select", "yes", YesNo()),
                colours[0], colours[1], fileFormat,
            ] };
        yield return new() { Id = "scan-code", Name = "Scan QR / Barcode", Group = "QR & Barcode", Icon = "scan", Run = CodeTools.Scan, Inline = "text",
            Desc = "Read QR codes and barcodes from photos or screenshots.",
            Accept = ImageTypes, Multiple = true, Cta = "Read codes" };

        // ---------------- Files
        yield return new() { Id = "zip-files", Name = "Create ZIP", Group = "Files", Icon = "zip", Run = FileTools.Zip,
            Desc = "Bundle any files into one ZIP archive.",
            Accept = Any, Multiple = true, Cta = "Create ZIP", Options =
            [
                Opt("name", "Archive name", def: "archive"),
                Opt("level", "Compression", "select", "optimal", C(("optimal", "Balanced"), ("smallest", "Smallest file"), ("fastest", "Fastest"), ("store", "No compression"))),
            ] };
        yield return new() { Id = "unzip", Name = "Extract ZIP", Group = "Files", Icon = "unzip", Run = FileTools.Unzip,
            Desc = "Open a ZIP archive and get the file inside, or a clean copy of everything in it.",
            Accept = [".zip"], Cta = "Extract" };
        yield return new() { Id = "zip-contents", Name = "View ZIP Contents", Group = "Files", Icon = "list", Run = FileTools.ListZip, Inline = "text",
            Desc = "List every file in a ZIP with its size and date, without extracting it.",
            Accept = [".zip"], Cta = "List files" };
        yield return new() { Id = "file-checksum", Name = "File Checksum", Group = "Encryption", Icon = "hash", Run = DevTools.FileChecksum, Inline = "text",
            Desc = "Get SHA-256, SHA-512, SHA3, MD5 and SHA-1 of any file and check a download against its published hash.",
            Accept = Any, Multiple = true, Cta = "Calculate", Options =
            [
                Opt("expected", "Expected checksum (optional)", help: "Paste the published hash to verify the file"),
            ] };
        yield return new() { Id = "csv-to-excel", Name = "CSV to Excel", Group = "Files", Icon = "sheet", Run = FileTools.CsvToExcel,
            Desc = "Turn CSV or TSV files into a formatted Excel workbook, one sheet per file.",
            Accept = [".csv", ".tsv", ".txt"], Multiple = true, Cta = "Create Excel", Options =
            [
                Opt("header", "First row is a header", "select", "yes", YesNo("Yes (bold, frozen, with filters)", "No")),
            ] };
        yield return new() { Id = "excel-to-csv", Name = "Excel to CSV", Group = "Files", Icon = "sheet", Run = FileTools.ExcelToCsv,
            Desc = "Export every sheet of an Excel workbook as CSV.",
            Accept = [".xlsx", ".xlsm"], Cta = "Convert to CSV", Options =
            [
                Opt("delimiter", "Delimiter", "select", "comma", C(("comma", "Comma"), ("semicolon", "Semicolon"), ("tab", "Tab (TSV)"))),
            ] };
        yield return new() { Id = "text-to-pdf", Name = "Text to PDF", Group = "Convert to PDF", Icon = "text", Run = TextPdf.Run,
            Desc = "Turn plain text, notes or code into a neat PDF with page numbers and optional line numbers.",
            Accept = None, Cta = "Create PDF", Options =
            [
                Opt("text", "Text", "textarea"),
                Opt("title", "Title (optional)"),
                Opt("font", "Font", "select", "sans", C(("sans", "Sans"), ("serif", "Serif"), ("mono", "Monospace (code)"))),
                Opt("font_size", "Font size", "number", "11"),
                Opt("size", "Page size", "select", "a4", SizeChoices),
                Opt("orientation", "Orientation", "select", "portrait", C(("portrait", "Portrait"), ("landscape", "Landscape"))),
                Opt("line_numbers", "Line numbers", "select", "no", C(("no", "No"), ("yes", "Yes"))),
            ] };
        yield return new() { Id = "markdown-to-html", Name = "Markdown to HTML", Group = "Files", Icon = "code", Run = FileTools.MarkdownToHtml,
            Desc = "Turn Markdown, with tables and task lists, into a clean, styled HTML page.",
            Accept = None, Cta = "Create HTML", Options = [Opt("text", "Markdown", "textarea")] };

        // ---------------- Calculators
        yield return new() { Id = "invoice-generator", Name = "GST Invoice Generator", Group = "Calculators", Icon = "receipt",
            Run = Invoice.Run, Ui = "app", Mode = "invoice", Accept = None,
            Desc = "Make a GST tax invoice as a PDF, with CGST and SGST or IGST, totals and the amount in words worked out for you." };
        yield return new() { Id = "gst-calculator", Name = "GST Calculator", Group = "Calculators", Icon = "rupee", Run = Calculators.Gst, Inline = "text",
            Desc = "Add or remove GST with the CGST, SGST and IGST split, and optional cess.",
            Accept = None, Cta = "Calculate", Options =
            [
                Opt("amount", "Amount (₹)", "number", "10000"),
                Opt("rate", "GST rate (%)", "number", "18", help: "Main slabs are 5%, 18% and 40%; also 0.25% and 3%"),
                Opt("mode", "The amount", "select", "add", C(("add", "Excludes GST (add GST)"), ("remove", "Includes GST (remove GST)"))),
                Opt("supply", "Supply", "select", "intra", C(("intra", "Within the state (CGST + SGST)"), ("inter", "To another state (IGST)"))),
                Opt("cess", "Cess (%)", "number", "0"),
            ] };
        yield return new() { Id = "emi-calculator", Name = "Loan EMI Calculator", Group = "Calculators", Icon = "bank", Run = Calculators.Emi, Inline = "text",
            Desc = "Work out the monthly EMI, total interest and a year-by-year repayment schedule.",
            Accept = None, Cta = "Calculate EMI", Options =
            [
                Opt("principal", "Loan amount (₹)", "number", "1000000"),
                Opt("rate", "Interest rate (% a year)", "number", "9"),
                Opt("tenure", "Loan term", "number", "5"),
                Opt("unit", "Term in", "select", "years", C(("years", "Years"), ("months", "Months"))),
            ] };
        yield return new() { Id = "date-calculator", Name = "Date & Age Calculator", Group = "Calculators", Icon = "calendar", Run = Calculators.DateCalc, Inline = "text",
            Desc = "Days between dates, working days, exact age, or a date plus or minus days, months or years.",
            Accept = None, Cta = "Calculate", Options =
            [
                Opt("mode", "Calculate", "select", "between", C(("between", "Time between two dates"), ("age", "Age from date of birth"), ("add", "Add or subtract time"))),
                Opt("date1", "Date (or date of birth)", "date"),
                Opt("date2", "Second date", "date", help: "Leave empty for today when working out age", showIf: ("mode", ["between", "age"])),
                Opt("amount", "Amount (negative to subtract)", "number", "30", showIf: ("mode", ["add"])),
                Opt("unit", "Unit", "select", "days", C(("days", "Days"), ("workdays", "Working days"), ("weeks", "Weeks"), ("months", "Months"), ("years", "Years")), showIf: ("mode", ["add"])),
            ] };
        yield return new() { Id = "percentage-calculator", Name = "Percentage Calculator", Group = "Calculators", Icon = "percent", Run = Calculators.Percentage, Inline = "text",
            Desc = "Percent of a number, percentage change, increases, discounts and profit margin.",
            Accept = None, Cta = "Calculate", Options =
            [
                Opt("mode", "Question", "select", "of", C(("of", "What is A% of B?"), ("what", "A is what % of B?"), ("change", "% change from A to B"),
                    ("increase", "Increase B by A%"), ("decrease", "Decrease B by A% (discount)"), ("margin", "Profit margin (A = cost, B = price)"))),
                Opt("a", "A", "number", "15"), Opt("b", "B", "number", "200"),
            ] };
        var unitOpts = new List<ToolOption>
        {
            Opt("category", "Measure", "select", "length", Calculators.Units.Select(kv => new Choice(kv.Key, kv.Value.Label)).ToArray()),
            Opt("value", "Value", "number", "1"),
        };
        foreach (var (key, (_, units)) in Calculators.Units)
            unitOpts.Add(Opt($"from_{key}", "From", "select", units[Math.Min(2, units.Length - 1)].Id,
                units.Select(u => new Choice(u.Id, u.Name)).ToArray(), showIf: ("category", [key])));
        yield return new() { Id = "unit-converter", Name = "Unit Converter", Group = "Calculators", Icon = "ruler", Run = Calculators.Convert, Inline = "text",
            Desc = "Convert length, weight, temperature, area (acres, cents, guntha), volume, speed, data and more.",
            Accept = None, Cta = "Convert", Options = unitOpts };
    }

    public static ToolDef? Find(string id) => Tools.FirstOrDefault(t => t.Id == id);

    /// <summary>The list the front end renders, in the same JSON shape as before (snake_case, optional keys left out).</summary>
    public static List<Dictionary<string, object>> PublicList() => Tools.Where(t => t.IsAvailable).Select(t =>
    {
        var d = new Dictionary<string, object>
        {
            ["id"] = t.Id, ["name"] = t.Name, ["group"] = t.Group, ["icon"] = t.Icon, ["desc"] = t.Desc,
            ["accept"] = t.Accept, ["cta"] = t.Cta,
            ["options"] = t.Options.Select(o =>
            {
                var od = new Dictionary<string, object> { ["name"] = o.Name, ["label"] = o.Label, ["type"] = o.Type, ["default"] = o.Default };
                if (o.Choices is { Count: > 0 }) od["choices"] = o.Choices.Select(ch => new Dictionary<string, string> { ["value"] = ch.Value, ["label"] = ch.Label });
                if (o.Help is not null) od["help"] = o.Help;
                if (o.ShowIf is not null) od["show_if"] = o.ShowIf;
                return od;
            }).ToList(),
        };
        if (t.Multiple) d["multiple"] = true;
        if (t.Sortable) d["sortable"] = true;
        if (t.Ui is not null) d["ui"] = t.Ui;
        if (t.Mode is not null) d["mode"] = t.Mode;
        if (t.Help is not null) d["help"] = t.Help;
        if (t.Inline is not null) d["inline"] = t.Inline;
        return d;
    }).ToList();
}
