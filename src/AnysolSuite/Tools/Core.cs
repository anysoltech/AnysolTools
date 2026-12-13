using System.Globalization;
using System.IO.Compression;
using System.Text.RegularExpressions;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;

namespace AnysolSuite.Tools;

/// <summary>An error caused by the user's input; its message is shown to them.</summary>
public sealed class ToolException(string message, int status = 400) : Exception(message)
{
    public int Status { get; } = status;
}

public sealed record Choice(string Value, string Label);

public sealed record ToolOption(
    string Name, string Label, string Type = "text", string Default = "", IReadOnlyList<Choice>? Choices = null,
    string? Help = null, IReadOnlyDictionary<string, string[]>? ShowIf = null);

public sealed class ToolDef
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string Group { get; init; }
    public required string Icon { get; init; }
    public required string Desc { get; init; }
    public required string[] Accept { get; init; }
    public bool Multiple { get; init; }
    public bool Sortable { get; init; }
    public string? Ui { get; init; }
    public string? Mode { get; init; }
    public string Cta { get; init; } = "Process";
    /// <summary>Show the result on the page instead of only downloading it: "text", "diff" or "image".</summary>
    public string? Inline { get; init; }
    /// <summary>Optional hint shown under the upload area.</summary>
    public string? Help { get; init; }
    public IReadOnlyList<ToolOption> Options { get; set; } = [];
    public required Func<ToolContext, string> Run { get; init; }
    public Func<bool>? Requires { get; init; }
    public bool IsAvailable => Requires?.Invoke() ?? true;
}

public sealed class ToolContext(IReadOnlyList<string> files, string outDir, IReadOnlyDictionary<string, string> opts)
{
    public IReadOnlyList<string> Files { get; } = files;
    public string OutDir { get; } = outDir;
    public string First => Files[0];

    public string Str(string name, string def = "") =>
        opts.TryGetValue(name, out var v) && v is not null ? v : def;

    public double Num(string name, double def, double lo = double.MinValue, double hi = double.MaxValue)
    {
        var s = Str(name).Trim();
        var v = double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var x) ? x : def;
        return Math.Clamp(v, lo, hi);
    }

    public int Int(string name, int def, int lo = int.MinValue, int hi = int.MaxValue) =>
        (int)Math.Round(Num(name, def, lo, hi));

    public string Out(string fileName) => Path.Combine(OutDir, fileName);

    /// <summary>Writes a UTF-8 text result and returns its path.</summary>
    public string WriteText(string fileName, string text)
    {
        var path = Out(fileName);
        File.WriteAllText(path, text, new System.Text.UTF8Encoding(false));
        return path;
    }

    /// <summary>A required text field, trimmed of trailing whitespace only when asked.</summary>
    public string Required(string name, string what, int max = 2_000_000)
    {
        var v = Str(name);
        if (string.IsNullOrWhiteSpace(v)) throw new ToolException($"Enter {what}.");
        if (v.Length > max) throw new ToolException($"That's too long: the limit is {max:N0} characters.");
        return v;
    }
}

public static partial class Pdf
{
    public const int MaxRenderPages = 300;

    public static string Stem(string path)
    {
        var s = Path.GetFileNameWithoutExtension(path);
        if (s.Length > 80) s = s[..80];
        return s.Length == 0 ? "file" : s;
    }

    /// <summary>Open for reading/importing pages, with friendly errors.</summary>
    public static PdfDocument Open(string path, PdfDocumentOpenMode mode = PdfDocumentOpenMode.Import, string? password = null)
    {
        try
        {
            return password is null ? PdfReader.Open(path, mode) : PdfReader.Open(path, password, mode);
        }
        catch (PdfReaderException ex) when (ex.Message.Contains("password", StringComparison.OrdinalIgnoreCase))
        {
            throw new ToolException(password is null
                ? $"'{Path.GetFileName(path)}' is password protected. Unlock it first with the Unlock PDF tool."
                : "That password is not correct.");
        }
        catch (ToolException) { throw; }
        catch (Exception)
        {
            throw new ToolException($"'{Path.GetFileName(path)}' is not a readable PDF.");
        }
    }

    public static string Save(PdfDocument doc, string path)
    {
        doc.Options.CompressContentStreams = true;
        doc.Options.NoCompression = false;
        doc.Options.FlateEncodeMode = PdfFlateEncodeMode.BestCompression;
        doc.Options.UseFlateDecoderForJpegImages = PdfUseFlateDecoderForJpegImages.Automatic;
        doc.Save(path);
        return path;
    }

    /// <summary>"1-3,5,8-" → [[0,1,2],[4],[7..total-1]] (zero-based, groups kept).</summary>
    public static List<List<int>> ParseRanges(string spec, int total)
    {
        spec = (spec ?? "").Replace(" ", "");
        if (spec.Length == 0) throw new ToolException("Enter the pages, for example 1-3,5.");
        var groups = new List<List<int>>();
        foreach (var part in spec.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            var m = RangeRx().Match(part);
            if (!m.Success) throw new ToolException($"'{part}' is not a valid page or range.");
            int a, b;
            if (m.Groups[3].Success) a = b = int.Parse(m.Groups[3].Value);
            else
            {
                a = m.Groups[1].Value.Length > 0 ? int.Parse(m.Groups[1].Value) : 1;
                b = m.Groups[2].Value.Length > 0 ? int.Parse(m.Groups[2].Value) : total;
            }
            if (a < 1 || b > total || a > b) throw new ToolException($"Range '{part}' is outside pages 1-{total}.");
            groups.Add(Enumerable.Range(a - 1, b - a + 1).ToList());
        }
        if (groups.Count == 0) throw new ToolException("No pages selected.");
        return groups;
    }

    public static List<int> FlatPages(string spec, int total)
    {
        if (string.IsNullOrWhiteSpace(spec) || spec.Trim().ToLowerInvariant() is "all" or "*")
            return Enumerable.Range(0, total).ToList();
        var seen = new List<int>();
        foreach (var p in ParseRanges(spec, total).SelectMany(g => g))
            if (!seen.Contains(p)) seen.Add(p);
        return seen;
    }

    public static string Zip(IEnumerable<string> files, string zipPath)
    {
        using var zip = ZipFile.Open(zipPath, ZipArchiveMode.Create);
        foreach (var f in files) zip.CreateEntryFromFile(f, Path.GetFileName(f), CompressionLevel.Optimal);
        return zipPath;
    }

    public static string SingleOrZip(List<string> outputs, string zipPath) =>
        outputs.Count == 1 ? outputs[0] : Zip(outputs, zipPath);

    /// <summary>The page as a viewer shows it: crop box, rotated by /Rotate.</summary>
    public static (double W, double H) DisplaySize(PdfPage page)
    {
        var box = page.EffectiveCropBoxReadOnly;
        var rot = ((page.Rotate % 360) + 360) % 360;
        return rot is 90 or 270 ? (box.Height, box.Width) : (box.Width, box.Height);
    }

    /// <summary>
    /// Draws on a page in the coordinate system a viewer shows: origin at the top-left of
    /// the visible (crop) area, y downwards, width/height as displayed, any /Rotate applied.
    /// </summary>
    public static void DrawOnPage(PdfPage page, Action<XGraphics, double, double> draw, AlphaImages? alpha = null)
    {
        var before = alpha?.Snapshot(page);
        var media = page.MediaBoxReadOnly;
        var crop = page.EffectiveCropBoxReadOnly;
        var rot = ((page.Rotate % 360) + 360) % 360;
        // Map display coordinates onto raw PDF user space ourselves; /Rotate is cleared
        // while drawing so that XGraphics doesn't apply its own rotation handling.
        var (w, h) = DisplaySize(page);
        var savedRotate = page.Rotate;
        page.Rotate = 0;
        using (var gfx = XGraphics.FromPdfPage(page, XGraphicsPdfPageOptions.Append, XGraphicsUnit.Point, XPageDirection.Downwards))
        {
            // PDFsharp maps gfx (x, y) to user space (x, mediaHeight - y), ignoring the media box
            // origin; this matrix takes user space coordinates to gfx coordinates.
            var toUser = new XMatrix(1, 0, 0, -1, 0, media.Height);
            // display(x, y) -> user space, for each rotation
            double cl = crop.X1, cb = crop.Y1, cr = crop.X2, ct = crop.Y2;
            XMatrix disp = rot switch
            {
                90 => new XMatrix(0, 1, 1, 0, cl, cb),
                180 => new XMatrix(-1, 0, 0, 1, cr, cb),
                270 => new XMatrix(0, -1, -1, 0, cr, ct),
                _ => new XMatrix(1, 0, 0, -1, cl, ct),
            };
            var m = disp;
            m.Append(toUser);
            gfx.MultiplyTransform(m);
            draw(gfx, w, h);
        }
        page.Rotate = savedRotate;
        if (alpha is not null) alpha.Apply(page, before!);
    }

    /// <summary>Converts a rectangle given in fractions of the displayed page
    /// (origin top-left) into PDF user space.</summary>
    public static PdfRectangle DisplayToUser(PdfPage page, double fx0, double fy0, double fx1, double fy1)
    {
        var c = page.EffectiveCropBoxReadOnly;
        double W = c.Width, H = c.Height;
        var rot = ((page.Rotate % 360) + 360) % 360;
        (double, double) Map(double fx, double fy) => rot switch
        {
            90 => (c.X1 + fy * W, c.Y1 + fx * H),
            180 => (c.X2 - fx * W, c.Y1 + fy * H),
            270 => (c.X2 - fy * W, c.Y2 - fx * H),
            _ => (c.X1 + fx * W, c.Y2 - fy * H),
        };
        var (ax, ay) = Map(fx0, fy0);
        var (bx, by) = Map(fx1, fy1);
        return new PdfRectangle(new XPoint(Math.Min(ax, bx), Math.Min(ay, by)), new XPoint(Math.Max(ax, bx), Math.Max(ay, by)));
    }

    public static XColor Color(string? hex, XColor fallback, double alpha = 1)
    {
        if (hex is null || !HexRx().IsMatch(hex)) return XColor.FromArgb((int)(alpha * 255), fallback);
        var r = Convert.ToInt32(hex.Substring(1, 2), 16);
        var g = Convert.ToInt32(hex.Substring(3, 2), 16);
        var b = Convert.ToInt32(hex.Substring(5, 2), 16);
        return XColor.FromArgb((int)Math.Round(Math.Clamp(alpha, 0, 1) * 255), r, g, b);
    }

    [GeneratedRegex(@"^(\d*)-(\d*)$|^(\d+)$")]
    private static partial Regex RangeRx();

    [GeneratedRegex("^#[0-9a-fA-F]{6}$")]
    private static partial Regex HexRx();
}

/// <summary>
/// Images with transparency for drawing with XGraphics. PDFsharp embeds PNG colour data but drops
/// the alpha channel (transparent areas turn black), so the alpha is attached afterwards as a soft mask.
/// Pass the same instance to <see cref="Pdf.DrawOnPage"/>.
/// </summary>
public sealed class AlphaImages : IDisposable
{
    private readonly List<(XImage Image, int W, int H, byte[]? Alpha)> _items = [];
    private readonly HashSet<PdfDictionary> _done = [];

    /// <summary>Wraps a bitmap as an image PDFsharp can draw, keeping its transparency.</summary>
    public XImage Add(SkiaSharp.SKBitmap bmp, byte[]? jpeg = null)
    {
        byte[]? alpha = null;
        if (bmp.AlphaType != SkiaSharp.SKAlphaType.Opaque)
        {
            // alpha is the same whether colours are premultiplied or not
            using var rgba = bmp.ColorType is SkiaSharp.SKColorType.Rgba8888 or SkiaSharp.SKColorType.Bgra8888
                ? null : bmp.Copy(SkiaSharp.SKColorType.Rgba8888);
            var px = (rgba ?? bmp).GetPixelSpan();
            alpha = new byte[bmp.Width * bmp.Height];
            var any = false;
            for (var i = 0; i < alpha.Length; i++) { alpha[i] = px[i * 4 + 3]; any |= alpha[i] != 255; }
            if (!any) alpha = null;
        }
        var data = jpeg ?? (alpha is null ? Render.Jpeg(bmp, 92) : Render.Encode(bmp, SkiaSharp.SKEncodedImageFormat.Png, 100));
        var img = XImage.FromStream(new MemoryStream(data));
        _items.Add((img, bmp.Width, bmp.Height, alpha));
        return img;
    }

    internal HashSet<PdfItem> Snapshot(PdfPage page)
    {
        var set = new HashSet<PdfItem>(ReferenceEqualityComparer.Instance);
        if (page.Elements.GetDictionary("/Resources")?.Elements.GetDictionary("/XObject") is { } xo)
            foreach (var k in xo.Elements.Keys) if (xo.Elements[k] is { } v) set.Add(v is PdfSharp.Pdf.Advanced.PdfReference r ? r.Value : v);
        return set;
    }

    internal void Apply(PdfPage page, HashSet<PdfItem> before)
    {
        if (page.Elements.GetDictionary("/Resources")?.Elements.GetDictionary("/XObject") is not { } xo) return;
        var pending = _items.Where(i => i.Alpha is not null).ToList();
        foreach (var k in xo.Elements.Keys.ToList())
        {
            if (xo.Elements.GetDictionary(k) is not { } img || before.Contains(img) || _done.Contains(img)) continue;
            if (img.Elements.GetName("/Subtype") != "/Image" || img.Elements.ContainsKey("/SMask")) continue;
            int w = img.Elements.GetInteger("/Width"), h = img.Elements.GetInteger("/Height");
            var match = pending.FirstOrDefault(i => i.W == w && i.H == h);
            if (match.Alpha is null) continue;
            pending.Remove(match);
            var doc = page.Owner;
            var mask = new PdfDictionary(doc);
            mask.Elements.SetName("/Type", "/XObject");
            mask.Elements.SetName("/Subtype", "/Image");
            mask.Elements.SetInteger("/Width", w);
            mask.Elements.SetInteger("/Height", h);
            mask.Elements.SetName("/ColorSpace", "/DeviceGray");
            mask.Elements.SetInteger("/BitsPerComponent", 8);
            using (var ms = new MemoryStream())
            {
                using (var z = new System.IO.Compression.ZLibStream(ms, System.IO.Compression.CompressionLevel.Optimal, leaveOpen: true))
                    z.Write(match.Alpha);
                mask.CreateStream(ms.ToArray());
            }
            mask.Elements.SetName("/Filter", "/FlateDecode");
            doc.Internals.AddObject(mask);
            img.Elements["/SMask"] = mask.Reference;
            _done.Add(img);
        }
    }

    public void Dispose()
    {
        foreach (var i in _items) i.Image.Dispose();
        _items.Clear();
    }
}
