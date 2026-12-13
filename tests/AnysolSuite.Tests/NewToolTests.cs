using System.Text.Json;
using BitMiracle.LibTiff.Classic;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using SkiaSharp;

namespace AnysolSuite.Tests;

/// <summary>Compare, redact, sanitize, blank pages, logo stamp, TIFF and image tools.</summary>
public class NewToolTests(AppFactory factory) : ApiTest(factory)
{
    private static PdfDocument Read(byte[] pdf) => PdfReader.Open(new MemoryStream(pdf), PdfDocumentOpenMode.Import);

    private static SKBitmap Render(byte[] pdf, int index, int dpi = 72) =>
        PDFtoImage.Conversion.ToImage(pdf, index, null, new PDFtoImage.RenderOptions(Dpi: dpi));

    private static int Lum(SKColor c) => (c.Red * 299 + c.Green * 587 + c.Blue * 114) / 1000;

    [Fact]
    public async Task Config_lists_new_tools()
    {
        var json = JsonDocument.Parse(await Client.GetStringAsync("/api/config")).RootElement;
        var tools = json.GetProperty("tools").EnumerateArray().ToList();
        var ids = tools.Select(t => t.GetProperty("id").GetString()).ToHashSet();
        Assert.Superset(new HashSet<string?> { "compare", "redact", "sanitize", "remove-blank", "stamp-image",
            "pdf-to-tiff", "rotate-image", "watermark-image" }, ids);
        Assert.True(tools.First(t => t.GetProperty("id").GetString() == "compare").TryGetProperty("help", out _));
    }

    [Fact]
    public async Task Front_end_has_logo_and_favicon()
    {
        var html = await Client.GetStringAsync("/");
        Assert.Contains("/logo.png", html);
        foreach (var path in new[] { "/logo.png", "/favicon-32.png", "/favicon.ico", "/apple-touch-icon.png" })
            Assert.True((await Client.GetAsync(path)).IsSuccessStatusCode, path);
    }

    [Fact]
    public async Task Redact_removes_text_only_where_matched()
    {
        var r = await Ok(await Run("redact", "a.pdf", MakePdf(3), ("terms", "Hello page 2")));
        Assert.Equal(3, Pages(r));
        Assert.Contains("page 1", Text(r, 1));
        Assert.DoesNotContain("page", Text(r, 2));
        Assert.Contains("page 3", Text(r, 3));
        // the words are blacked out where they were
        using var before = Render(MakePdf(3), 1);
        using var after = Render(r, 1);
        var dark = 0;
        var black = 0;
        for (var y = 0; y < before.Height; y++)
            for (var x = 0; x < before.Width; x++)
                if (Lum(before.GetPixel(x, y)) < 128)
                {
                    dark++;
                    if (Lum(after.GetPixel(Math.Min(x, after.Width - 1), Math.Min(y, after.Height - 1))) < 40) black++;
                }
        Assert.True(dark > 0);
        Assert.True(black >= dark * 0.9, $"{black} of {dark}");
        Assert.Contains("found", await Error(await Run("redact", "a.pdf", MakePdf(1), ("terms", "zebra")), 400));
        await Error(await Run("redact", "a.pdf", MakePdf(1)), 400);
    }

    [Fact]
    public async Task Redact_boxes_follow_rotated_and_offset_pages()
    {
        var src = FixtureBytes("rotated.pdf");
        var words = new HashSet<string>();
        using (var pig = Pig(src))
            foreach (var p in pig.GetPages())
                foreach (var w in p.GetWords()) words.Add(w.Text);
        Assert.NotEmpty(words);
        var r = await Ok(await Run("redact", "r.pdf", src, ("terms", string.Join(",", words)), ("match_case", "yes")));
        for (var i = 0; i < Pages(src); i++)
        {
            using var before = Render(src, i);
            using var after = Render(r, i);
            Assert.Equal((before.Width, before.Height), (after.Width, after.Height));
            int dark = 0, black = 0;
            for (var y = 0; y < before.Height; y++)
                for (var x = 0; x < before.Width; x++)
                    if (Lum(before.GetPixel(x, y)) < 128)
                    {
                        dark++;
                        if (Lum(after.GetPixel(x, y)) < 40) black++;
                    }
            Assert.True(dark > 0);
            Assert.True(black >= dark * 0.95, $"page {i + 1}: {black} of {dark}");
            Assert.True(string.IsNullOrWhiteSpace(Text(r, i + 1)));
        }
    }

    [Fact]
    public async Task Compare_reports_changed_pages()
    {
        var same = await Ok(await Run("compare", [("a.pdf", MakePdf(2)), ("b.pdf", MakePdf(2))]));
        Assert.Equal(3, Pages(same));
        Assert.Contains("No visual differences", Text(same, 1));

        var diff = await Ok(await Run("compare", [("a.pdf", MakePdf(2)), ("b.pdf", MakePdf(3))]));
        Assert.Equal(4, Pages(diff));
        Assert.Contains("Differences on 1 of 3 pages: page 3", Text(diff, 1));
        await Error(await Run("compare", "a.pdf", MakePdf(1)), 400);
    }

    [Fact]
    public async Task Remove_blank_pages()
    {
        Fonts.Register();
        byte[] withBlank;
        using (var doc = PdfReader.Open(new MemoryStream(MakePdf(2)), PdfDocumentOpenMode.Modify))
        {
            var blank = doc.InsertPage(1);
            blank.Width = XUnit.FromPoint(595);
            blank.Height = XUnit.FromPoint(842);
            using var ms = new MemoryStream();
            doc.Save(ms);
            withBlank = ms.ToArray();
        }
        Assert.Equal(3, Pages(withBlank));
        var r = await Ok(await Run("remove-blank", "a.pdf", withBlank));
        Assert.Equal(2, Pages(r));
        Assert.Contains("page 2", Text(r, 2));
        Assert.Contains("No blank", await Error(await Run("remove-blank", "a.pdf", MakePdf(2)), 400));
    }

    [Fact]
    public async Task Sanitize_strips_metadata_scripts_and_comments()
    {
        Fonts.Register();
        byte[] src;
        using (var doc = PdfReader.Open(new MemoryStream(MakePdf(1)), PdfDocumentOpenMode.Modify))
        {
            doc.Info.Author = "Secret Person";
            var js = new PdfDictionary(doc);
            js.Elements.SetName("/S", "/JavaScript");
            js.Elements.SetString("/JS", "app.alert('hi')");
            doc.Internals.Catalog.Elements["/OpenAction"] = js;
            var note = new PdfDictionary(doc);
            note.Elements.SetName("/Type", "/Annot");
            note.Elements.SetName("/Subtype", "/Text");
            note.Elements["/Rect"] = new PdfArray(doc, new PdfInteger(10), new PdfInteger(10), new PdfInteger(30), new PdfInteger(30));
            note.Elements.SetString("/Contents", "internal note");
            doc.Internals.AddObject(note);
            doc.Pages[0].Elements["/Annots"] = new PdfArray(doc, note.Reference!);
            using var ms = new MemoryStream();
            doc.Save(ms);
            src = ms.ToArray();
        }
        var r = await Ok(await Run("sanitize", "a.pdf", src));
        using (var d = Read(r))
        {
            Assert.Null(d.Info.Elements.GetString("/Author") is { Length: > 0 } a ? a : null);
            Assert.True(string.IsNullOrEmpty(d.Info.Elements.GetString("/Producer")));
            Assert.False(d.Internals.Catalog.Elements.ContainsKey("/OpenAction"));
            Assert.False(d.Pages[0].Elements.ContainsKey("/Annots"));
        }
        Assert.DoesNotContain("internal note", System.Text.Encoding.Latin1.GetString(r));
        Assert.Contains("page 1", Text(r, 1));
    }

    [Fact]
    public async Task Stamp_image_on_pdf()
    {
        var png = MakeImage(SKEncodedImageFormat.Png, 200, 100);
        var r = await Ok(await Run("stamp-image", [("logo.png", png), ("a.pdf", MakePdf(2))],
            ("position", "top-right"), ("opacity", "1"), ("pages", "2")));
        Assert.Equal(2, Pages(r));
        using (var p1 = Render(r, 0))
            Assert.True(Lum(p1.GetPixel(p1.Width - 60, 50)) > 240); // page 1 untouched
        using (var p2 = Render(r, 1))
        {
            var c = p2.GetPixel(p2.Width - 60, 50);
            Assert.True(c.Blue > 150 && c.Red < 80, c.ToString()); // the blue stamp, top right
        }
        await Error(await Run("stamp-image", "a.pdf", MakePdf(1)), 400);
    }

    private static byte[] TransparentPng()
    {
        using var bmp = new SKBitmap(new SKImageInfo(100, 50, SKColorType.Rgba8888, SKAlphaType.Premul));
        bmp.Erase(SKColors.Transparent);
        for (var y = 20; y < 30; y++) for (var x = 10; x < 90; x++) bmp.SetPixel(x, y, SKColors.Blue);
        using var img = SKImage.FromBitmap(bmp);
        return img.Encode(SKEncodedImageFormat.Png, 100).ToArray();
    }

    [Fact]
    public async Task Editor_replaces_existing_text()
    {
        // "Hello page 1" is drawn at x=72pt, baseline 82pt from the top, 12pt. Replace it with "Hi".
        double W = 595, H = 842;
        var edits = JsonSerializer.Serialize(new[]
        {
            new { page = 0, type = "textedit", x = 72 / W, y = 71 / H, w = 72 / W, h = 14 / H, @base = 82 / H,
                  size = 12 / H, text = "Hi", font = "helvetica", color = "#000000", bg = "#ffffff" },
        });
        var r = await Ok(await Run("edit", "a.pdf", MakePdf(1), ("edits", edits)));
        using (var pig = Pig(r))
            Assert.Contains("Hi", pig.GetPage(1).Text);
        using var page = Render(r, 0);
        int Dark(double x0, double x1) // dark pixels on the text line between two x positions (pt)
        {
            var n = 0;
            for (var x = (int)(x0 / W * page.Width); x < (int)(x1 / W * page.Width); x++)
                for (var y = (int)(73 / H * page.Height); y < (int)(84 / H * page.Height); y++)
                    if (Lum(page.GetPixel(x, y)) < 128) n++;
            return n;
        }
        Assert.True(Dark(72, 84) > 0);   // the new text
        Assert.Equal(0, Dark(100, 140)); // where "page 1" was: covered
    }

    [Theory]
    [InlineData("Hello page 11", 1)]   // every glyph is in the embedded subset: no new font
    [InlineData("Hello world 1", 2)]   // w, r, d are not: those come from a bundled font
    public async Task Editor_keeps_the_original_font(string text, int fonts)
    {
        double W = 595, H = 842;
        var src = MakePdf(1);
        string baseFont;
        using (var d = PdfReader.Open(new MemoryStream(src), PdfDocumentOpenMode.Import))
        {
            var f = d.Pages[0].Resources.Elements.GetDictionary("/Font")!;
            var font = (PdfDictionary)((PdfSharp.Pdf.Advanced.PdfReference)f.Elements.Values.First()!).Value;
            baseFont = font.Elements.GetName("/BaseFont").TrimStart('/');
        }
        var edits = JsonSerializer.Serialize(new[]
        {
            new { page = 0, type = "textedit", x = 72 / W, y = 71 / H, w = 72 / W, h = 14 / H, @base = 82 / H,
                  size = 12 / H, text, font = "helvetica", color = "#000000", bg = "#ffffff", pdffont = baseFont },
        });
        var r = await Ok(await Run("edit", "a.pdf", src, ("edits", edits)));
        using (var pig = Pig(r)) // mixed pieces are extracted out of order, so check the letters only
            Assert.All(text.Replace(" ", ""), ch => Assert.Contains(ch, pig.GetPage(1).Text));
        using var doc = PdfReader.Open(new MemoryStream(r), PdfDocumentOpenMode.Import);
        Assert.Equal(fonts, doc.Pages[0].Resources.Elements.GetDictionary("/Font")!.Elements.Count);
    }

    [Fact]
    public async Task Transparent_images_stay_transparent()
    {
        // a signature-like PNG placed with the editor: the clear parts must not turn black
        var edits = JsonSerializer.Serialize(new[]
        {
            new { page = 0, type = "image", x = 0.1, y = 0.1, w = 0.5, h = 0.25,
                  src = "data:image/png;base64," + Convert.ToBase64String(TransparentPng()) },
        });
        var r = await Ok(await Run("edit", "a.pdf", MakePdf(1), ("edits", edits)));
        using (var page = Render(r, 0))
        {
            Assert.True(Lum(page.GetPixel((int)(page.Width * 0.15), (int)(page.Height * 0.12))) > 240); // clear area
            var c = page.GetPixel((int)(page.Width * 0.35), (int)(page.Height * 0.225));
            Assert.True(c.Blue > 200 && c.Red < 60, c.ToString()); // the stroke
        }
        r = await Ok(await Run("stamp-image", [("a.pdf", MakePdf(1)), ("s.png", TransparentPng())], ("opacity", "1"), ("size", "50")));
        using (var page = Render(r, 0))
        {
            Assert.True(Lum(page.GetPixel(page.Width / 2, page.Height / 2 - page.Width / 10 + 2)) > 240);
            var c = page.GetPixel(page.Width / 2, page.Height / 2);
            Assert.True(c.Blue > 200 && c.Red < 60, c.ToString());
        }
    }

    [Theory]
    [InlineData("color")]
    [InlineData("gray")]
    [InlineData("bw")]
    public async Task Pdf_to_tiff(string mode)
    {
        var r = await Ok(await Run("pdf-to-tiff", "a.pdf", MakePdf(3), ("color", mode), ("dpi", "150")));
        var path = Path.Combine(Path.GetTempPath(), $"anysol-{Guid.NewGuid():N}.tif");
        File.WriteAllBytes(path, r);
        try
        {
            using var tif = Tiff.Open(path, "r");
            Assert.NotNull(tif);
            Assert.Equal(3, tif.NumberOfDirectories());
            Assert.InRange(tif.GetField(TiffTag.IMAGEWIDTH)[0].ToInt(), 1238, 1242);
            var w = tif.GetField(TiffTag.IMAGEWIDTH)[0].ToInt();
            var h = tif.GetField(TiffTag.IMAGELENGTH)[0].ToInt();
            var raster = new int[w * h];
            Assert.True(tif.ReadRGBAImageOriented(w, h, raster, Orientation.TOPLEFT));
            Assert.Contains(raster, v => (v & 0xff) < 100); // some dark text pixels
            Assert.Contains(raster, v => (v & 0xff) > 240); // white paper
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public async Task Rotate_and_flip_image()
    {
        using var bmp = new SKBitmap(80, 40, SKColorType.Rgba8888, SKAlphaType.Opaque);
        bmp.Erase(SKColors.White);
        for (var y = 0; y < 10; y++) for (var x = 0; x < 10; x++) bmp.SetPixel(x, y, SKColors.Red); // red top-left
        using var img = SKImage.FromBitmap(bmp);
        var png = img.Encode(SKEncodedImageFormat.Png, 100).ToArray();

        var r = await Ok(await Run("rotate-image", "a.png", png, ("angle", "90")));
        using (var o = SKBitmap.Decode(r))
        {
            Assert.Equal((40, 80), (o.Width, o.Height));
            Assert.Equal(SKColors.Red, o.GetPixel(35, 5)); // top-left moves to top-right
        }
        r = await Ok(await Run("rotate-image", "a.png", png, ("angle", "0"), ("flip", "horizontal")));
        using (var o = SKBitmap.Decode(r))
        {
            Assert.Equal((80, 40), (o.Width, o.Height));
            Assert.Equal(SKColors.Red, o.GetPixel(75, 5));
        }
        await Error(await Run("rotate-image", "a.png", png, ("angle", "0"), ("flip", "none")), 400);
    }

    [Fact]
    public async Task Watermark_image()
    {
        var src = MakeImage(SKEncodedImageFormat.Png, 600, 400);
        foreach (var layout in new[] { "center", "tile", "diagonal", "bottom-right" })
        {
            var r = await Ok(await Run("watermark-image", "a.png", src, ("text", "ANYSOL"), ("layout", layout),
                ("opacity", "0.9"), ("color", "#ffffff")));
            using var o = SKBitmap.Decode(r);
            Assert.Equal((600, 400), (o.Width, o.Height));
            var light = 0;
            for (var y = 0; y < o.Height; y += 2) for (var x = 0; x < o.Width; x += 2) if (Lum(o.GetPixel(x, y)) > 200) light++;
            Assert.True(light > 50, $"{layout}: {light}");
        }
        await Error(await Run("watermark-image", "a.png", src, ("text", " ")), 400);
    }

    [SkippableOcrFact]
    public async Task Image_to_text()
    {
        using var bmp = new SKBitmap(900, 300, SKColorType.Rgba8888, SKAlphaType.Opaque);
        bmp.Erase(SKColors.White);
        using (var cv = new SKCanvas(bmp))
        using (var tf = SKTypeface.FromData(SKData.CreateCopy(new Fonts().GetFont("Sans")!)))
        using (var font = new SKFont(tf, 72))
        using (var p = new SKPaint { Color = SKColors.Black, IsAntialias = true })
            cv.DrawText("Invoice 4821", 40, 180, SKTextAlign.Left, font, p);
        using var img = SKImage.FromBitmap(bmp);
        var r = await Ok(await Run("image-to-text", "a.png", img.Encode(SKEncodedImageFormat.Png, 100).ToArray()));
        Assert.Contains("4821", System.Text.Encoding.UTF8.GetString(r));
    }
}
