using System.Text;
using System.Text.Json;
using ClosedXML.Excel;
using DocumentFormat.OpenXml.Packaging;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using W = DocumentFormat.OpenXml.Wordprocessing;

namespace AnysolSuite.Tests;

/// <summary>End-to-end tests for the second set of tools.</summary>
public class ExtraTests(AppFactory factory) : ApiTest(factory)
{
    private static PdfDocument Read(byte[] pdf) => PdfReader.Open(new MemoryStream(pdf), PdfDocumentOpenMode.Import);

    [Fact]
    public async Task Alternate_mix()
    {
        var r = await Ok(await Run("alternate-mix", [("a.pdf", MakePdf(2)), ("b.pdf", MakePdf(3))], ("reverse_second", "yes")));
        Assert.Equal(5, Pages(r));
        Assert.Contains("page 1", Text(r, 1));
        Assert.Contains("page 3", Text(r, 2));
    }

    [Fact]
    public async Task Crop_manual_and_auto()
    {
        var r = await Ok(await Run("crop", "a.pdf", MakePdf(1), ("mode", "manual"), ("top", "10"), ("right", "10"),
            ("bottom", "10"), ("left", "10")));
        using (var d = Read(r))
            Assert.Equal(Math.Round(595 - 2 * 10 * 72 / 25.4), Math.Round(d.Pages[0].CropBox.Width));
        r = await Ok(await Run("crop", "a.pdf", MakePdf(1), ("mode", "auto")));
        using (var d = Read(r)) Assert.True(d.Pages[0].CropBox.Height < 100);
        Assert.Contains("Hello page 1", Text(r, 1));
    }

    [Fact]
    public async Task Resize_nup_and_half()
    {
        var r = await Ok(await Run("resize-pages", "a.pdf", MakePdf(2), ("size", "letter"), ("orientation", "portrait")));
        using (var d = Read(r)) Assert.Equal((612.0, 792.0), (Math.Round(d.Pages[0].Width.Point), Math.Round(d.Pages[0].Height.Point)));
        Assert.Contains("Hello page 2", Text(r, 2));
        r = await Ok(await Run("n-up", "a.pdf", MakePdf(5), ("per_sheet", "4")));
        Assert.Equal(2, Pages(r));
        Assert.Contains("page 4", Text(r, 1));
        r = await Ok(await Run("split-half", "a.pdf", MakePdf(2), ("direction", "vertical")));
        using (var d = Read(r))
        {
            Assert.Equal(4, d.PageCount);
            Assert.Equal(0, d.Pages[0].MediaBox.X1);
            Assert.True(d.Pages[1].MediaBox.X1 > 200);
        }
    }

    [Fact]
    public async Task Split_bookmarks_size_every_n()
    {
        var r = await Ok(await Run("split", "a.pdf", FixtureBytes("bookmarks.pdf"), ("mode", "bookmarks")));
        Assert.Equal([2, 3], ZipEntries(r).Select(Pages).Order().ToList());
        r = await Ok(await Run("split", "a.pdf", MakePdf(5), ("mode", "every_n"), ("every_n", "2")));
        Assert.Equal(3, ZipEntries(r).Count);
        await Ok(await Run("split", "a.pdf", MakePdf(4, withImage: true), ("mode", "size"), ("max_mb", "0.2")));
        await Error(await Run("split", "a.pdf", MakePdf(2), ("mode", "bookmarks")), 400);
    }

    [Fact]
    public async Task Header_footer_bates()
    {
        var r = await Ok(await Run("header-footer", "doc.pdf", MakePdf(2), ("header_left", "{bates}"),
            ("footer_right", "Page {n} of {total}"), ("bates_prefix", "ANY-"), ("bates_start", "7")));
        var t = Text(r, 2);
        Assert.Contains("ANY-000008", t);
        Assert.Contains("Page 2 of 2", t);
    }

    [Fact]
    public async Task Grayscale()
    {
        var r = await Ok(await Run("grayscale", "c.pdf", FixtureBytes("colored.pdf")));
        using var d = PdfReader.Open(new MemoryStream(r), PdfDocumentOpenMode.Modify);
        var content = Encoding.Latin1.GetString(d.Pages[0].Contents.CreateSingleContent().Stream.UnfilteredValue);
        Assert.DoesNotContain(" rg", content);
        Assert.DoesNotContain(" k\n", content);
        var images = d.Internals.GetAllObjects().OfType<PdfDictionary>()
            .Where(x => x.Elements.GetName("/Subtype") == "/Image").ToList();
        Assert.NotEmpty(images);
        Assert.All(images, i => Assert.Equal("/DeviceGray", i.Elements.GetName("/ColorSpace")));
        // the page still renders, now without colour
        var bytes = r;
        using var bmp = AnysolSuite.Tools.Render.Page(bytes, 0, 36);
        for (var y = 0; y < bmp.Height; y += 3)
            for (var x = 0; x < bmp.Width; x += 3)
            {
                var p = bmp.GetPixel(x, y);
                Assert.True(Math.Abs(p.Red - p.Green) < 12 && Math.Abs(p.Green - p.Blue) < 12, $"colour at {x},{y}: {p}");
            }
    }

    [Fact]
    public async Task Fill_form_and_flatten()
    {
        var json = JsonDocument.Parse(await (await Inspect("form-fields", FixtureBytes("form.pdf"))).Content.ReadAsStringAsync());
        var fields = json.RootElement.GetProperty("fields").EnumerateArray()
            .ToDictionary(f => f.GetProperty("name").GetString()!, f => f);
        Assert.Equal("text", fields["name"].GetProperty("type").GetString());
        Assert.Equal("checkbox", fields["agree"].GetProperty("type").GetString());
        Assert.Contains("Bengaluru", fields["city"].GetProperty("options").EnumerateArray().Select(o => o.GetString()));
        var on = fields["agree"].GetProperty("on").GetString()!;

        var r = await Ok(await Run("fill-form", "f.pdf", FixtureBytes("form.pdf"),
            ("fields", JsonSerializer.Serialize(new Dictionary<string, string> { ["name"] = "Raghu", ["agree"] = on, ["city"] = "Bengaluru" }))));
        json = JsonDocument.Parse(await (await Inspect("form-fields", r)).Content.ReadAsStringAsync());
        var values = json.RootElement.GetProperty("fields").EnumerateArray()
            .ToDictionary(f => f.GetProperty("name").GetString()!, f => f.GetProperty("value").GetString());
        Assert.Equal("Raghu", values["name"]);
        Assert.Equal("Bengaluru", values["city"]);
        Assert.Equal(on, values["agree"]);

        r = await Ok(await Run("fill-form", "f.pdf", FixtureBytes("form.pdf"),
            ("fields", """{"name": "Raghu"}"""), ("flatten_after", "yes")));
        json = JsonDocument.Parse(await (await Inspect("form-fields", r)).Content.ReadAsStringAsync());
        Assert.Empty(json.RootElement.GetProperty("fields").EnumerateArray());
        Assert.Contains("Raghu", Text(r, 1));
    }

    [Fact]
    public async Task Flatten_repair_metadata_extract_images()
    {
        var flat = await Ok(await Run("flatten", "f.pdf", FixtureBytes("form.pdf")));
        using (var d = Read(flat)) Assert.False(d.Internals.Catalog.Elements.ContainsKey("/AcroForm"));

        var src = MakePdf(2);
        var cut = Encoding.Latin1.GetString(src).LastIndexOf("xref", StringComparison.Ordinal);
        var broken = src[..cut]; // chop the cross-reference table
        var r = await Ok(await Run("repair", "b.pdf", broken));
        Assert.Equal(2, Pages(r));

        var meta = JsonDocument.Parse(await (await Inspect("metadata", MakePdf(1))).Content.ReadAsStringAsync()).RootElement;
        Assert.Equal(1, meta.GetProperty("pages").GetInt32());
        r = await Ok(await Run("metadata", "a.pdf", MakePdf(1), ("title", "Annual report"), ("author", "Anysol"), ("subject", "")));
        meta = JsonDocument.Parse(await (await Inspect("metadata", r)).Content.ReadAsStringAsync()).RootElement;
        Assert.Equal("Annual report", meta.GetProperty("title").GetString());
        Assert.Equal("Anysol", meta.GetProperty("author").GetString());
        Assert.Equal("", meta.GetProperty("subject").GetString());
        Assert.Equal("", meta.GetProperty("producer").GetString());
        Assert.Equal("", meta.GetProperty("creator").GetString());
        Assert.Equal(1, Pages(r));

        r = await Ok(await Run("extract-images", "c.pdf", FixtureBytes("colored.pdf")));
        Assert.Single(ZipEntries(r));
        await Error(await Run("extract-images", "a.pdf", MakePdf(1)), 400);
    }

    [Fact]
    public async Task Pdf_to_word_excel_ppt()
    {
        var r = await Ok(await Run("pdf-to-word", "t.pdf", FixtureBytes("table.pdf")));
        using (var wd = WordprocessingDocument.Open(new MemoryStream(r), false))
        {
            var body = wd.MainDocumentPart!.Document.Body!;
            var text = string.Join("\n", body.Elements<W.Paragraph>().Select(p => p.InnerText));
            Assert.Contains("Quarterly Report", text);
            Assert.Contains("body paragraph", text);
            var table = body.Elements<W.Table>().First();
            Assert.Equal("Apples", table.Elements<W.TableRow>().ElementAt(1).Elements<W.TableCell>().First().InnerText);
        }
        r = await Ok(await Run("pdf-to-excel", "t.pdf", FixtureBytes("table.pdf")));
        using (var wb = new XLWorkbook(new MemoryStream(r)))
        {
            var ws = wb.Worksheets.First();
            Assert.Equal("Apples", ws.Cell("A2").GetString());
            Assert.Equal(10, ws.Cell("B3").GetDouble());
            Assert.Equal(2.25, ws.Cell("C3").GetDouble());
        }
        r = await Ok(await Run("pdf-to-ppt", "t.pdf", MakePdf(3)));
        using (var p = PresentationDocument.Open(new MemoryStream(r), false))
            Assert.Equal(3, p.PresentationPart!.SlideParts.Count());
    }

    [SkippableOcrFact]
    public async Task Ocr()
    {
        var src = FixtureBytes("scanned.pdf");
        Assert.True(string.IsNullOrWhiteSpace(Text(src, 1)));
        var r = await Ok(await Run("ocr", "s.pdf", src, ("lang", "eng")));
        Assert.Contains("4821", Text(r, 1));
    }

    [Fact]
    public async Task Organize()
    {
        var spec = """[{"f": 1, "p": 0, "r": 0}, {"f": 0, "p": 1, "r": 90}, {"f": 0, "p": -1}]""";
        var r = await Ok(await Run("organize", [("a.pdf", MakePdf(2)), ("b.pdf", MakePdf(1))], ("spec", spec)));
        using (var d = Read(r))
        {
            Assert.Equal(3, d.PageCount);
            Assert.Equal(90, d.Pages[1].Rotate);
        }
        Assert.Contains("page 2", Text(r, 2));
        Assert.True(string.IsNullOrWhiteSpace(Text(r, 3)));
        await Error(await Run("organize", "a.pdf", MakePdf(1), ("spec", """[{"f": 0, "p": 9}]""")), 400);
    }

    [Fact]
    public async Task Edit_pdf()
    {
        var sig = MakeImage(SkiaSharp.SKEncodedImageFormat.Png, 300, 100);
        var dataUrl = "data:image/png;base64," + Convert.ToBase64String(sig);
        var edits = JsonSerializer.Serialize(new object[]
        {
            new { page = 0, type = "text", x = 0.1, y = 0.5, text = "Approved by Anysol", size = 0.02, color = "#0b6e79" },
            new { page = 0, type = "whiteout", x = 0.1, y = 0.05, w = 0.5, h = 0.05 },
            new { page = 0, type = "rect", x = 0.5, y = 0.5, w = 0.2, h = 0.1, stroke = "#ff0000" },
            new { page = 0, type = "highlight", x = 0.1, y = 0.6, w = 0.2, h = 0.03 },
            new { page = 0, type = "ellipse", x = 0.4, y = 0.6, w = 0.2, h = 0.1, stroke = "#00ff00", fill = "#ffffff" },
            new { page = 0, type = "ink", points = new[] { new[] { 0.1, 0.8 }, new[] { 0.2, 0.85 }, new[] { 0.3, 0.8 } }, stroke = "#000000" },
            new { page = 0, type = "image", x = 0.6, y = 0.8, w = 0.2, h = 0.06, src = dataUrl },
        });
        var r = await Ok(await Run("edit", "a.pdf", MakePdf(1), ("edits", edits)));
        Assert.Contains("Approved by Anysol", Text(r, 1));
        await Error(await Run("sign", "a.pdf", MakePdf(1), ("edits", "[]")), 400);
    }

    [Fact]
    public async Task Look_scanned()
    {
        foreach (var color in new[] { "gray", "color", "bw" })
        {
            var r = await Ok(await Run("look-scanned", "a.pdf", MakePdf(2), ("color", color), ("dpi", "100")));
            Assert.Equal(2, Pages(r));
            Assert.True(string.IsNullOrWhiteSpace(Text(r, 1))); // text is now an image, like a real scan
            using var d = Read(r);
            Assert.Equal(595, Math.Round(d.Pages[0].Width.Point));
        }
    }
}

/// <summary>OCR runs where the Tesseract native libraries and language data are present (the Windows CI build).</summary>
public sealed class SkippableOcrFactAttribute : FactAttribute
{
    public SkippableOcrFactAttribute()
    {
        // CI sets REQUIRE_OCR so that a broken OCR setup fails the build instead of being skipped.
        if (Environment.GetEnvironmentVariable("REQUIRE_OCR") is not { Length: > 0 } && !AnysolSuite.Tools.Optimize.OcrAvailable())
            Skip = "Tesseract is not available here (it ships for Windows; CI runs this test).";
    }
}
