using System.Text.Json;
using PdfSharp.Pdf.IO;
using SkiaSharp;

namespace AnysolSuite.Tests;

/// <summary>End-to-end tests: every tool is called through the HTTP API.</summary>
public class ApiTests(AppFactory factory) : ApiTest(factory)
{
    [Fact]
    public async Task Config_lists_tools()
    {
        var json = JsonDocument.Parse(await Client.GetStringAsync("/api/config")).RootElement;
        Assert.Equal("Anysol Tools", json.GetProperty("app_name").GetString());
        var ids = json.GetProperty("tools").EnumerateArray().Select(t => t.GetProperty("id").GetString()).ToHashSet();
        Assert.Superset(new HashSet<string?> { "merge", "split", "compress", "protect", "jpg-to-pdf", "look-scanned", "edit" }, ids);
        var split = json.GetProperty("tools").EnumerateArray().First(t => t.GetProperty("id").GetString() == "split");
        Assert.Equal("select", split.GetProperty("options")[0].GetProperty("type").GetString());
        Assert.True(split.GetProperty("options")[1].TryGetProperty("show_if", out _));
    }

    [Fact]
    public async Task Front_end_and_health_are_served()
    {
        Assert.Contains("<html", await Client.GetStringAsync("/"), StringComparison.OrdinalIgnoreCase);
        var r = await Client.GetAsync("/vendor/pdfjs/pdf.min.mjs");
        Assert.Equal("text/javascript", r.Content.Headers.ContentType?.MediaType);
        Assert.Contains("ok", await Client.GetStringAsync("/healthz"));
    }

    [Fact]
    public async Task Legal_pages_and_contact_settings_are_served()
    {
        var json = JsonDocument.Parse(await Client.GetStringAsync("/api/config")).RootElement;
        Assert.True(json.GetProperty("legal").TryGetProperty("contact_email", out _));
        var legal = await Client.GetStringAsync("/ui/legal.mjs");
        foreach (var s in new[] { "Privacy Policy", "Terms of Use", "Cookie Policy", "Grievance Officer", "Open-source licences" })
            Assert.Contains(s, legal);
        var page = await Client.GetStringAsync("/");
        Assert.Contains("#/privacy", page);
        Assert.Contains("class=\"consent\"", page);
    }

    [Fact]
    public async Task Browser_tools_are_listed_and_never_run_on_the_server()
    {
        var json = JsonDocument.Parse(await Client.GetStringAsync("/api/config")).RootElement;
        var apps = json.GetProperty("tools").EnumerateArray()
            .Where(t => t.TryGetProperty("ui", out var u) && u.GetString() == "app").ToList();
        Assert.Contains(apps, t => t.GetProperty("id").GetString() == "compare-files");
        Assert.True(apps.Count >= 7);
        foreach (var t in apps) // each has its browser module
            Assert.True((await Client.GetAsync($"/ui/apps/{t.GetProperty("mode").GetString()}.mjs")).IsSuccessStatusCode);
        var r = await Client.PostAsync("/api/tools/regex-tester", new FormUrlEncodedContent([]));
        Assert.Equal(400, (int)r.StatusCode);
    }

    [Fact]
    public async Task Assets_are_versioned_so_browsers_never_use_stale_files()
    {
        var page = await Client.GetAsync("/");
        Assert.Equal("no-cache", page.Headers.CacheControl?.ToString());
        var html = await page.Content.ReadAsStringAsync();
        Assert.DoesNotContain("__V__", html);
        var m = System.Text.RegularExpressions.Regex.Match(html, @"/app\.js\?v=([0-9a-f]+)");
        Assert.True(m.Success);
        var js = await Client.GetAsync("/app.js?v=" + m.Groups[1].Value);
        Assert.Contains("immutable", js.Headers.CacheControl?.ToString());
        Assert.Equal("no-cache", (await Client.GetAsync("/app.js")).Headers.CacheControl?.ToString());
        using var req = new HttpRequestMessage(HttpMethod.Get, "/app.js?v=" + m.Groups[1].Value);
        req.Headers.AcceptEncoding.ParseAdd("br");
        var br = await Client.SendAsync(req);
        Assert.Contains("br", br.Content.Headers.ContentEncoding);
    }

    [Fact]
    public async Task Merge()
    {
        var r = await Run("merge", [("a.pdf", MakePdf(2)), ("b.pdf", MakePdf(3))]);
        Assert.Equal(5, Pages(await Ok(r)));
    }

    [Fact]
    public async Task Merge_needs_two() =>
        await Error(await Run("merge", "a.pdf", MakePdf(2)), 400);

    [Fact]
    public async Task Split_ranges_zip()
    {
        var r = await Run("split", "a.pdf", MakePdf(5), ("mode", "ranges"), ("ranges", "1-2,3-"));
        var counts = ZipEntries(await Ok(r)).Select(Pages).Order().ToList();
        Assert.Equal([2, 3], counts);
    }

    [Fact]
    public async Task Split_every_and_extract()
    {
        var r = await Run("split", "a.pdf", MakePdf(4), ("mode", "every"));
        Assert.Equal(4, ZipEntries(await Ok(r)).Count);
        r = await Run("split", "a.pdf", MakePdf(4), ("mode", "extract"), ("ranges", "2,4"));
        Assert.Equal(2, Pages(await Ok(r)));
    }

    [Fact]
    public async Task Bad_range()
    {
        var msg = await Error(await Run("split", "a.pdf", MakePdf(3), ("mode", "ranges"), ("ranges", "2-9")), 400);
        Assert.Contains("outside", msg);
    }

    [Fact]
    public async Task Rotate()
    {
        var r = await Run("rotate", "a.pdf", MakePdf(3), ("angle", "90"), ("pages", "2"));
        using var doc = PdfReader.Open(new MemoryStream(await Ok(r)), PdfDocumentOpenMode.Import);
        Assert.Equal([0, 90, 0], doc.Pages.Cast<PdfSharp.Pdf.PdfPage>().Select(p => p.Rotate).ToList());
    }

    [Fact]
    public async Task Reorder_and_remove()
    {
        var r = await Ok(await Run("reorder", "a.pdf", MakePdf(3), ("order", "3,1,2")));
        Assert.Contains("page 3", Text(r, 1));
        Assert.Contains("page 1", Text(r, 2));
        r = await Ok(await Run("remove-pages", "a.pdf", MakePdf(4), ("pages", "2-3")));
        Assert.Equal(2, Pages(r));
    }

    [Fact]
    public async Task Page_numbers_and_watermark()
    {
        var r = await Ok(await Run("page-numbers", "a.pdf", MakePdf(2), ("template", "Page {n} of {total}")));
        Assert.Contains("Page 2 of 2", Text(r, 2));
        r = await Ok(await Run("watermark", "a.pdf", MakePdf(2), ("text", "DRAFT")));
        Assert.Contains("DRAFT", Text(r, 1));
    }

    [Fact]
    public async Task Compress_shrinks()
    {
        var src = MakePdf(2, withImage: true);
        var r = await Ok(await Run("compress", "big.pdf", src, ("level", "extreme")));
        Assert.True(r.Length < src.Length * 0.8, $"{r.Length} vs {src.Length}");
        Assert.Equal(2, Pages(r));
    }

    [Fact]
    public async Task Protect_unlock_roundtrip()
    {
        var locked = await Ok(await Run("protect", "a.pdf", MakePdf(1), ("password", "s3cret!")));
        Assert.Contains("/Encrypt", System.Text.Encoding.Latin1.GetString(locked));
        Assert.Contains("/V 5", System.Text.Encoding.Latin1.GetString(locked)); // AES-256
        await Error(await Run("unlock", "a.pdf", locked, ("password", "nope")), 400);
        var open = await Ok(await Run("unlock", "a.pdf", locked, ("password", "s3cret!")));
        Assert.DoesNotContain("/Encrypt", System.Text.Encoding.Latin1.GetString(open));
        Assert.Contains("Hello page 1", Text(open, 1));
        // other tools refuse locked files with a friendly message
        var msg = await Error(await Run("rotate", "a.pdf", locked), 400);
        Assert.Contains("password", msg);
    }

    [Fact]
    public async Task Pdf_to_jpg()
    {
        var r = await Run("pdf-to-jpg", "a.pdf", MakePdf(1), ("fmt", "jpg"), ("dpi", "72"));
        await Ok(r);
        Assert.Equal("image/jpeg", r.Content.Headers.ContentType?.MediaType);
        r = await Run("pdf-to-jpg", "a.pdf", MakePdf(3), ("fmt", "png"));
        var entries = ZipEntries(await Ok(r));
        Assert.Equal(3, entries.Count);
        using var bmp = SKBitmap.Decode(entries[0]);
        Assert.InRange(bmp.Width, 1239, 1240); // 595pt at 150 dpi
    }

    [Fact]
    public async Task Jpg_to_pdf()
    {
        var r = await Run("jpg-to-pdf", [("a.jpg", MakeImage()), ("b.png", MakeImage(SKEncodedImageFormat.Png, 300, 900))],
            ("page_size", "a4"));
        Assert.Equal(2, Pages(await Ok(r)));
    }

    [Fact]
    public async Task Pdf_to_text()
    {
        var r = await Ok(await Run("pdf-to-text", "a.pdf", MakePdf(2)));
        Assert.Contains("Hello page 2", System.Text.Encoding.UTF8.GetString(r));
    }

    [Fact]
    public async Task Image_tools()
    {
        byte[] noisy;
        using (var bmp = new SKBitmap(1200, 900, SKColorType.Rgba8888, SKAlphaType.Opaque))
        {
            var rng = new Random(3);
            var px = bmp.GetPixelSpan();
            for (var i = 0; i < px.Length; i++) px[i] = (i & 3) == 3 ? (byte)255 : (byte)rng.Next(256);
            using var img = SKImage.FromBitmap(bmp);
            noisy = img.Encode(SKEncodedImageFormat.Jpeg, 98).ToArray();
        }
        var r = await Ok(await Run("compress-image", "p.jpg", noisy, ("quality", "50")));
        Assert.True(r.Length < noisy.Length);

        var png = MakeImage(SKEncodedImageFormat.Png, 640, 480);
        r = await Ok(await Run("compress-image", "p.png", png, ("quality", "50")));
        Assert.True(r.Length <= png.Length);
        using (var decoded = SKBitmap.Decode(r)) Assert.Equal(640, decoded.Width);

        r = await Ok(await Run("resize-image", "p.jpg", MakeImage(), ("by", "percent"), ("percent", "50")));
        using (var b = SKBitmap.Decode(r)) Assert.Equal((400, 300), (b.Width, b.Height));
        r = await Ok(await Run("resize-image", "p.jpg", MakeImage(), ("by", "pixels"), ("width", "200")));
        using (var b = SKBitmap.Decode(r)) Assert.Equal((200, 150), (b.Width, b.Height));
        r = await Ok(await Run("convert-image", "p.jpg", MakeImage(), ("to", "webp")));
        using (var codec = SKCodec.Create(new MemoryStream(r))) Assert.Equal(SKEncodedImageFormat.Webp, codec.EncodedFormat);
    }

    [Fact]
    public async Task Rejects_wrong_type_and_garbage()
    {
        await Error(await Run("merge", [("a.exe", "MZ"u8.ToArray()), ("b.pdf", MakePdf(1))]), 400);
        await Error(await Run("rotate", "a.pdf", "not a pdf"u8.ToArray()), 400);
        await Error(await Run("rotate", [], ("angle", "90")), 400);
        Assert.Equal(404, (int)(await Run("no-such-tool", "a.pdf", MakePdf(1))).StatusCode);
    }

    [Fact]
    public async Task Temp_files_cleaned_up()
    {
        await Ok(await Run("merge", [("a.pdf", MakePdf(1)), ("b.pdf", MakePdf(1))]));
        await Run("rotate", "a.pdf", "broken"u8.ToArray());
        await Task.Delay(300); // cleanup runs once the response has been sent
        Assert.Empty(Directory.EnumerateDirectories(Factory.JobsDir));
    }
}

/// <summary>The upload limit is read at start-up, so it gets an app of its own.</summary>
public class UploadLimitTests
{
    [Fact]
    public async Task Upload_limit()
    {
        Environment.SetEnvironmentVariable("MAX_UPLOAD_MB", "0");
        try
        {
            using var factory = new AppFactory();
            var client = factory.CreateClient();
            using var form = new MultipartFormDataContent();
            form.Add(new ByteArrayContent(ApiTest.MakePdf(1)), "files", "a.pdf");
            var r = await client.PostAsync("/api/tools/rotate", form);
            Assert.Equal(413, (int)r.StatusCode);
        }
        finally { Environment.SetEnvironmentVariable("MAX_UPLOAD_MB", null); }
    }
}
