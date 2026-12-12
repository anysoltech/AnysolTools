namespace AnysolSuite.Tools;

/// <summary>Tool registry: one entry per tool. The front end renders itself from this list
/// (served at /api/config), so adding a tool here is enough to show it.</summary>
public static class Registry
{
    private static readonly string[] Pdf = [".pdf"];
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
        return d;
    }).ToList();
}
