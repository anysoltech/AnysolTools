using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using SkiaSharp;

namespace AnysolSuite.Tools;

/// <summary>Stamping tools (page numbers, watermark, header and footer) and the visual editor.</summary>
public static partial class Edit
{
    private static XFont Font(string family, double size, bool bold = false, bool italic = false) =>
        new(family, size, (bold, italic) switch
        {
            (true, true) => XFontStyleEx.BoldItalic,
            (true, false) => XFontStyleEx.Bold,
            (false, true) => XFontStyleEx.Italic,
            _ => XFontStyleEx.Regular,
        });

    private static void DrawAligned(XGraphics g, string text, XFont font, XBrush brush, string horiz, double W, double y)
    {
        var (x, fmt) = horiz switch
        {
            "left" => (36.0, XStringFormats.BaseLineLeft),
            "right" => (W - 36, XStringFormats.BaseLineRight),
            _ => (W / 2, XStringFormats.BaseLineCenter),
        };
        g.DrawString(text, font, brush, x, y, fmt);
    }

    public static string PageNumbers(ToolContext c)
    {
        using var doc = Pdf.Open(c.First, PdfDocumentOpenMode.Modify);
        var total = doc.PageCount;
        var first = c.Int("start", 1, 0, 1_000_000);
        var size = c.Int("font_size", 11, 6, 48);
        var template = c.Str("template", "{n}");
        if (template.Length == 0) template = "{n}";
        if (template.Length > 60) template = template[..60];
        var parts = (c.Str("position", "bottom-center") + "-center").Split('-');
        var (vert, horiz) = (parts[0], parts[1]);
        var font = Font("Sans", size);
        var brush = new XSolidBrush(XColor.FromArgb(0x33, 0x33, 0x33));
        for (var i = 0; i < total; i++)
        {
            var text = template.Replace("{n}", (first + i).ToString(CultureInfo.InvariantCulture))
                .Replace("{total}", (total + first - 1).ToString(CultureInfo.InvariantCulture));
            Pdf.DrawOnPage(doc.Pages[i], (g, W, H) =>
                DrawAligned(g, text, font, brush, horiz, W, vert == "top" ? 24 + size : H - 24));
        }
        return Pdf.Save(doc, c.Out($"{Pdf.Stem(c.First)}_numbered.pdf"));
    }

    public static string Watermark(ToolContext c)
    {
        var text = c.Str("text").Trim();
        if (text.Length > 80) text = text[..80];
        if (text.Length == 0) throw new ToolException("Enter watermark text.");
        var alpha = c.Num("opacity", 0.15, 0.02, 1);
        var size = c.Int("font_size", 60, 8, 200);
        var angle = c.Num("angle", 45, -360, 360);
        var color = Pdf.Color(c.Str("color"), XColor.FromArgb(0xd3, 0x2f, 0x2f), alpha);
        using var doc = Pdf.Open(c.First, PdfDocumentOpenMode.Modify);
        var font = Font("Sans", size, bold: true);
        var brush = new XSolidBrush(color);
        foreach (var page in doc.Pages)
            Pdf.DrawOnPage(page, (g, W, H) =>
            {
                var state = g.Save();
                g.TranslateTransform(W / 2, H / 2);
                g.RotateTransform(-angle); // counter-clockwise on screen, like the preview
                g.DrawString(text, font, brush, 0, size / 3.0, XStringFormats.BaseLineCenter);
                g.Restore(state);
            });
        return Pdf.Save(doc, c.Out($"{Pdf.Stem(c.First)}_watermarked.pdf"));
    }

    public static string HeaderFooter(ToolContext c)
    {
        var name = Path.GetFileName(c.First);
        using var doc = Pdf.Open(c.First, PdfDocumentOpenMode.Modify);
        var total = doc.PageCount;
        var size = c.Num("font_size", 10, 6, 36);
        var first = c.Int("start", 1, 0);
        var b0 = c.Int("bates_start", 1, 0);
        var digits = c.Int("bates_digits", 6, 1, 12);
        var prefix = c.Str("bates_prefix");
        var color = Pdf.Color(c.Str("color"), XColor.FromArgb(0x33, 0x33, 0x33));
        var slots = new (string Vert, string Horiz, string Key)[]
        {
            ("top", "left", "header_left"), ("top", "center", "header_center"), ("top", "right", "header_right"),
            ("bottom", "left", "footer_left"), ("bottom", "center", "footer_center"), ("bottom", "right", "footer_right"),
        };
        var filled = slots.Where(s => c.Str(s.Key).Trim().Length > 0).ToList();
        if (filled.Count == 0) throw new ToolException("Enter some header or footer text.");
        var targets = Pdf.FlatPages(c.Str("pages", "all"), total).ToHashSet();
        var font = Font("Sans", size);
        var brush = new XSolidBrush(color);
        var today = DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        for (var i = 0; i < total; i++)
        {
            if (!targets.Contains(i)) continue;
            var bates = prefix + (b0 + i).ToString(CultureInfo.InvariantCulture).PadLeft(digits, '0');
            var n = first + i;
            Pdf.DrawOnPage(doc.Pages[i], (g, W, H) =>
            {
                foreach (var s in filled)
                {
                    var raw = c.Str(s.Key);
                    if (raw.Length > 120) raw = raw[..120];
                    var txt = raw.Replace("{n}", n.ToString(CultureInfo.InvariantCulture))
                        .Replace("{total}", (total + first - 1).ToString(CultureInfo.InvariantCulture))
                        .Replace("{date}", today).Replace("{filename}", name).Replace("{bates}", bates);
                    DrawAligned(g, txt, font, brush, s.Horiz, W, s.Vert == "top" ? 22 + size : H - 22);
                }
            });
        }
        return Pdf.Save(doc, c.Out($"{Pdf.Stem(c.First)}_header_footer.pdf"));
    }

    // ------------------------------------------------------------ visual editor

    private static readonly Dictionary<string, (string Family, bool Bold)> Fonts = new()
    {
        ["helvetica"] = ("Sans", false), ["helvetica-bold"] = ("Sans", true),
        ["times"] = ("Serif", false), ["times-bold"] = ("Serif", true), ["courier"] = ("Mono", false),
    };

    private static double N(JsonElement it, string key, double def, double lo = double.MinValue, double hi = double.MaxValue)
    {
        if (!it.TryGetProperty(key, out var v)) return def;
        double x = def;
        if (v.ValueKind == JsonValueKind.Number) x = v.GetDouble();
        else if (v.ValueKind == JsonValueKind.String &&
                 double.TryParse(v.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var p)) x = p;
        if (double.IsNaN(x) || double.IsInfinity(x)) x = def;
        return Math.Clamp(x, lo, hi);
    }

    private static string? S(JsonElement it, string key) =>
        it.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    /// <summary>Applies the edits drawn in the browser editor. Each edit has a page index and a box
    /// in fractions of the displayed page (0..1, origin top-left), so zoom doesn't matter.</summary>
    public static string EditPdf(ToolContext c)
    {
        List<JsonElement> items;
        try
        {
            items = JsonSerializer.Deserialize<List<JsonElement>>(c.Str("edits", "[]")) ?? [];
        }
        catch (JsonException) { throw new ToolException("Your edits could not be read."); }
        if (items.Count == 0) throw new ToolException("Add at least one edit first.");
        using var doc = Pdf.Open(c.First, PdfDocumentOpenMode.Modify);
        var byPage = items.Take(2000)
            .Where(it => it.ValueKind == JsonValueKind.Object)
            .Select(it => (Page: (int)N(it, "page", -1), It: it))
            .Where(x => x.Page >= 0 && x.Page < doc.PageCount)
            .GroupBy(x => x.Page);
        using var images = new AlphaImages();
        foreach (var group in byPage)
        {
            var page = doc.Pages[group.Key];
            var list = group.Select(x => x.It).ToList();
            var (pw, ph) = Pdf.DisplaySize(page);
            var plans = new Dictionary<int, TextPlan>();
            for (var i = 0; i < list.Count; i++)
                if (S(list[i], "type") == "textedit") plans[i] = PlanText(page, list[i], pw, ph);
            Pdf.DrawOnPage(page, (g, W, H) =>
            {
                for (var i = 0; i < list.Count; i++)
                    DrawItem(g, list[i], W, H, images, plans.GetValueOrDefault(i));
            }, images);
            var raw = plans.Where(p => p.Value.Font is not null && p.Value.Embedded.Count > 0).ToList();
            if (raw.Count == 0) continue;
            var crop = page.EffectiveCropBoxReadOnly;
            var ops = new System.Text.StringBuilder();
            foreach (var (i, plan) in raw)
            {
                var col = Pdf.Color(S(list[i], "color"), XColors.Black);
                ops.Append(plan.Font!.Operators(plan.Embedded.Select(e => (e.Tj, crop.X1 + e.X, crop.Y2 - e.Y)),
                    plan.Size, (col.R / 255.0, col.G / 255.0, col.B / 255.0)));
            }
            // Isolate the page's own graphics state, then draw on top in plain user space.
            page.Contents.PrependContent().CreateStream(System.Text.Encoding.ASCII.GetBytes("q\n"));
            page.Contents.AppendContent().CreateStream(System.Text.Encoding.ASCII.GetBytes("Q\n" + ops));
        }
        return Pdf.Save(doc, c.Out($"{Pdf.Stem(c.First)}_edited.pdf"));
    }

    /// <summary>How a replaced line will be written: pieces in the PDF's own embedded font where it has
    /// the glyphs (so the typeface is unchanged), and pieces in a matching bundled font where it doesn't.
    /// Positions are in display points from the top-left; Y is the baseline.</summary>
    private sealed record TextPlan(EmbeddedFont? Font, double Size, XFont Fallback, double Width,
        List<(string Tj, double X, double Y)> Embedded, List<(string Text, double X, double Y)> Other);

    private static TextPlan PlanText(PdfPage page, JsonElement it, double W, double H)
    {
        var size = N(it, "size", 0.02, 0.003, 0.5) * H;
        var (fam, bold) = Fonts.GetValueOrDefault(S(it, "font") ?? "", ("Sans", false));
        var italic = it.TryGetProperty("italic", out var iv) && iv.ValueKind == JsonValueKind.True;
        var fallback = Font(fam, size, bold, italic);
        // Our own drawing maps display space straight onto the crop box only when the page isn't rotated.
        var font = ((page.Rotate % 360) + 360) % 360 == 0 ? EmbeddedFont.Find(page, S(it, "pdffont")) : null;
        var x0 = N(it, "x", 0, -1, 2) * W;
        var baseline = N(it, "base", 0, -1, 2) * H;
        var measure = XGraphics.CreateMeasureContext(new XSize(W, H), XGraphicsUnit.Point, XPageDirection.Downwards);
        var embedded = new List<(string, double, double)>();
        var other = new List<(string, double, double)>();
        double width = 0;
        var lines = Lines(it);
        for (var k = 0; k < lines.Length; k++)
        {
            var y = baseline + size * 1.2 * k;
            var x = x0;
            var segs = font?.Split(lines[k]) ?? [new EmbeddedFont.Segment(lines[k], false, "", 0)];
            foreach (var seg in segs)
            {
                if (seg.Text.Length == 0) continue;
                if (seg.Embedded) { embedded.Add((seg.Tj, x, y)); x += seg.Width / 1000 * size; }
                else { other.Add((seg.Text, x, y)); x += measure.MeasureString(seg.Text, fallback).Width; }
            }
            width = Math.Max(width, x - x0);
        }
        return new TextPlan(font, size, fallback, width, embedded, other);
    }

    private static string[] Lines(JsonElement it)
    {
        var text = S(it, "text") ?? "";
        if (text.Length > 5000) text = text[..5000];
        return text.Replace("\r", "").Split('\n');
    }

    private static void DrawItem(XGraphics g, JsonElement it, double W, double H, AlphaImages images, TextPlan? plan = null)
    {
        var x = N(it, "x", 0, -1, 2) * W;
        var y = N(it, "y", 0, -1, 2) * H;
        var bw = N(it, "w", 0, 0, 2) * W;
        var bh = N(it, "h", 0, 0, 2) * H;
        var opacity = N(it, "opacity", 1, 0, 1);
        var kind = S(it, "type");
        switch (kind)
        {
            case "text":
            {
                var size = N(it, "size", 0.02, 0.003, 0.5) * H;
                var (fam, bold) = Fonts.GetValueOrDefault(S(it, "font") ?? "", ("Sans", false));
                var font = Font(fam, size, bold);
                var brush = new XSolidBrush(Pdf.Color(S(it, "color"), XColors.Black, opacity));
                var text = S(it, "text") ?? "";
                if (text.Length > 5000) text = text[..5000];
                var lines = text.Replace("\r", "").Split('\n');
                for (var k = 0; k < lines.Length; k++)
                    if (lines[k].Length > 0)
                        g.DrawString(lines[k], font, brush, x, y + size * (0.95 + k * 1.2), XStringFormats.BaseLineLeft);
                break;
            }
            case "textedit" when plan is not null:
            {
                // Replace a line of existing text: cover the original with its own background colour.
                // Pieces in the PDF's own font are written after this (see EditPdf); the rest here.
                var lines = Lines(it).Length;
                var pad = Math.Max(0.6, plan.Size * 0.06);
                var cover = new XRect(x - pad, y - pad, Math.Max(bw, plan.Width) + 2 * pad,
                    bh + plan.Size * 1.2 * (lines - 1) + 2 * pad);
                g.DrawRectangle(new XSolidBrush(Pdf.Color(S(it, "bg"), XColors.White)), cover);
                var brush = new XSolidBrush(Pdf.Color(S(it, "color"), XColors.Black, opacity));
                foreach (var (text, tx, ty) in plan.Other)
                    if (text.Trim().Length > 0) g.DrawString(text, plan.Fallback, brush, tx, ty, XStringFormats.BaseLineLeft);
                break;
            }
            case "rect" or "whiteout" or "ellipse" or "highlight":
            {
                string? fill = S(it, "fill"), stroke = S(it, "stroke");
                if (kind == "whiteout") { fill = "#ffffff"; stroke = null; opacity = 1; }
                if (kind == "highlight") { fill ??= "#ffeb3b"; stroke = null; opacity = Math.Min(opacity, 0.4); }
                XBrush? brush = fill is null ? null : new XSolidBrush(Pdf.Color(fill, XColors.White, opacity));
                XPen? pen = stroke is null ? null
                    : new XPen(Pdf.Color(stroke, XColors.Black, opacity), N(it, "lw", 0.002, 0.0005, 0.05) * W);
                if (brush is null && pen is null) break;
                var r = new XRect(x, y, bw, bh);
                if (kind == "ellipse")
                {
                    if (pen is not null && brush is not null) g.DrawEllipse(pen, brush, r);
                    else if (pen is not null) g.DrawEllipse(pen, r);
                    else g.DrawEllipse(brush!, r);
                }
                else
                {
                    if (pen is not null && brush is not null) g.DrawRectangle(pen, brush, r);
                    else if (pen is not null) g.DrawRectangle(pen, r);
                    else g.DrawRectangle(brush!, r);
                }
                break;
            }
            case "line" or "ink":
            {
                if (!it.TryGetProperty("points", out var pts) || pts.ValueKind != JsonValueKind.Array) break;
                var points = new List<XPoint>();
                foreach (var p in pts.EnumerateArray().Take(2000))
                {
                    if (p.ValueKind != JsonValueKind.Array || p.GetArrayLength() < 2) continue;
                    double px = p[0].ValueKind == JsonValueKind.Number ? p[0].GetDouble() : 0;
                    double py = p[1].ValueKind == JsonValueKind.Number ? p[1].GetDouble() : 0;
                    points.Add(new XPoint(Math.Clamp(px, -1, 2) * W, Math.Clamp(py, -1, 2) * H));
                }
                if (points.Count < 2) break;
                var pen = new XPen(Pdf.Color(S(it, "stroke") ?? S(it, "color"), XColors.Black, opacity),
                    N(it, "lw", 0.003, 0.0005, 0.05) * W)
                { LineCap = XLineCap.Round, LineJoin = XLineJoin.Round };
                g.DrawLines(pen, points.ToArray());
                break;
            }
            case "image":
            {
                var img = DecodeDataUrl(S(it, "src"), images);
                g.DrawImage(img, new XRect(x, y, bw, bh));
                break;
            }
        }
    }

    /// <summary>Decodes a data: URL from the editor (png, jpeg or webp) into an image PDFsharp can embed.</summary>
    private static XImage DecodeDataUrl(string? s, AlphaImages images)
    {
        var m = DataUrlRx().Match(s ?? "");
        if (!m.Success) throw new ToolException("An image in your edits couldn't be read.");
        byte[] raw;
        try { raw = Convert.FromBase64String(m.Groups[2].Value); }
        catch (FormatException) { throw new ToolException("An image in your edits couldn't be read."); }
        if (raw.Length > 15 * 1024 * 1024) throw new ToolException("An image in your edits is too large.");
        using var bmp = Images.Decode(raw, 40_000_000) ?? throw new ToolException("An image in your edits couldn't be read.");
        // JPEG stays JPEG (small); anything else keeps its transparency as a soft mask.
        var isJpeg = m.Groups[1].Value is "jpeg" or "jpg";
        return images.Add(bmp, isJpeg ? raw : null);
    }

    [GeneratedRegex(@"^data:image/(png|jpeg|jpg|webp);base64,(.+)$", RegexOptions.Singleline)]
    private static partial Regex DataUrlRx();
}
