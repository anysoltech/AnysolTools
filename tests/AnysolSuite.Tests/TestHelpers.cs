using System.IO.Compression;
using System.Net.Http.Headers;
using Microsoft.AspNetCore.Mvc.Testing;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using SkiaSharp;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;

[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace AnysolSuite.Tests;

/// <summary>One app per test class, with its own temp folder so cleanup can be checked.</summary>
public sealed class AppFactory : WebApplicationFactory<Program>
{
    public string TempDir { get; } = Path.Combine(Path.GetTempPath(), "anysol-tests-" + Guid.NewGuid().ToString("N"));

    public AppFactory()
    {
        Directory.CreateDirectory(TempDir);
        Environment.SetEnvironmentVariable("TEMP_DIR", TempDir);
        Environment.SetEnvironmentVariable("RATE_LIMIT_PER_MINUTE", "100000");
    }

    public string JobsDir => Path.Combine(TempDir, "anysol-jobs");

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        try { Directory.Delete(TempDir, true); } catch { /* best effort */ }
    }
}

public abstract class ApiTest(AppFactory factory) : IClassFixture<AppFactory>
{
    protected readonly AppFactory Factory = factory;
    protected readonly HttpClient Client = factory.CreateClient();

    protected static string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", name);

    protected static byte[] FixtureBytes(string name) => File.ReadAllBytes(Fixture(name));

    protected async Task<HttpResponseMessage> Run(string tool, IEnumerable<(string Name, byte[] Data)> files,
        params (string Key, string Value)[] data)
    {
        using var form = new MultipartFormDataContent();
        foreach (var (name, bytes) in files)
        {
            var part = new ByteArrayContent(bytes);
            part.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
            form.Add(part, "files", name);
        }
        foreach (var (k, v) in data) form.Add(new StringContent(v), k);
        return await Client.PostAsync($"/api/tools/{tool}", form);
    }

    protected Task<HttpResponseMessage> Run(string tool, string name, byte[] file, params (string Key, string Value)[] data) =>
        Run(tool, [(name, file)], data);

    protected async Task<HttpResponseMessage> Inspect(string what, byte[] file)
    {
        using var form = new MultipartFormDataContent();
        form.Add(new ByteArrayContent(file), "file", "f.pdf");
        return await Client.PostAsync($"/api/inspect/{what}", form);
    }

    protected static async Task<byte[]> Ok(HttpResponseMessage r)
    {
        var body = await r.Content.ReadAsByteArrayAsync();
        Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode}: {System.Text.Encoding.UTF8.GetString(body)}");
        return body;
    }

    protected static async Task<string> Error(HttpResponseMessage r, int status)
    {
        Assert.Equal(status, (int)r.StatusCode);
        var json = System.Text.Json.JsonDocument.Parse(await r.Content.ReadAsStringAsync());
        return json.RootElement.GetProperty("error").GetString()!;
    }

    // ------------------------------------------------------------ documents

    public static byte[] MakePdf(int pages = 3, bool withImage = false)
    {
        Fonts.Register();
        using var doc = new PdfDocument();
        var font = new XFont("Sans", 12);
        byte[]? png = null;
        if (withImage)
        {
            using var bmp = new SKBitmap(1800, 1800, SKColorType.Rgba8888, SKAlphaType.Opaque);
            var rng = new Random(7);
            var px = bmp.GetPixelSpan();
            for (var i = 0; i < px.Length; i++) px[i] = (i & 3) == 3 ? (byte)255 : (byte)rng.Next(256);
            using var img = SKImage.FromBitmap(bmp);
            png = img.Encode(SKEncodedImageFormat.Png, 100).ToArray();
        }
        for (var i = 0; i < pages; i++)
        {
            var page = doc.AddPage();
            page.Width = XUnit.FromPoint(595);
            page.Height = XUnit.FromPoint(842);
            using var gfx = XGraphics.FromPdfPage(page);
            gfx.DrawString($"Hello page {i + 1}", font, XBrushes.Black, 72, 842 - 760);
            if (png is not null)
            {
                using var x = XImage.FromStream(new MemoryStream(png));
                gfx.DrawImage(x, 72, 842 - 600, 400, 400);
            }
        }
        using var ms = new MemoryStream();
        doc.Save(ms);
        return ms.ToArray();
    }

    public static byte[] MakeImage(SKEncodedImageFormat fmt = SKEncodedImageFormat.Jpeg, int w = 800, int h = 600, int quality = 90)
    {
        using var bmp = new SKBitmap(w, h, SKColorType.Rgba8888, SKAlphaType.Opaque);
        bmp.Erase(new SKColor(30, 120, 200));
        using var img = SKImage.FromBitmap(bmp);
        return img.Encode(fmt, quality).ToArray();
    }

    public static UglyToad.PdfPig.PdfDocument Pig(byte[] pdf) => UglyToad.PdfPig.PdfDocument.Open(pdf);

    public static int Pages(byte[] pdf)
    {
        using var d = Pig(pdf);
        return d.NumberOfPages;
    }

    public static string Text(byte[] pdf, int page)
    {
        using var d = Pig(pdf);
        return ContentOrderTextExtractor.GetText(d.GetPage(page));
    }

    public static ZipArchive Zip(byte[] data) => new(new MemoryStream(data), ZipArchiveMode.Read);

    public static List<byte[]> ZipEntries(byte[] data)
    {
        using var z = Zip(data);
        return z.Entries.Select(e =>
        {
            using var s = e.Open();
            using var ms = new MemoryStream();
            s.CopyTo(ms);
            return ms.ToArray();
        }).ToList();
    }
}
