using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using BitMiracle.LibTiff.Classic;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using SkiaSharp;
using PigDocument = UglyToad.PdfPig.PdfDocument;

namespace AnysolSuite.Tools;

/// <summary>Compare, redact, remove blank pages, sanitize, image stamp, PDF to TIFF and more image tools.</summary>
public static partial class Extras
{
    private static readonly string[] ImageExts = [".jpg", ".jpeg", ".png", ".webp", ".bmp", ".gif", ".tif", ".tiff"];

    private static bool IsPdf(string f) => Path.GetExtension(f).Equals(".pdf", StringComparison.OrdinalIgnoreCase);

    // ------------------------------------------------------------ Compare PDFs

    /// <summary>Renders both PDFs and marks what changed: red for content removed, green for content added.</summary>
    public static string Compare(ToolContext c)
    {
        if (c.Files.Count != 2 || !c.Files.All(IsPdf)) throw new ToolException("Add exactly two PDFs to compare.");
        foreach (var f in c.Files) Pdf.Open(f).Dispose();
        var a = File.ReadAllBytes(c.Files[0]);
        var b = File.ReadAllBytes(c.Files[1]);
        Render.CheckPageLimit(a);
        Render.CheckPageLimit(b);
        int na = Render.PageCount(a), nb = Render.PageCount(b), n = Math.Max(na, nb);
        var dpi = c.Int("dpi", 110, 72, 200);
        var changed = new List<int>();
        var pages = new List<(byte[] Jpeg, double W, double H)>();
        for (var i = 0; i < n; i++)
        {
            using var pa = i < na ? Render.Page(a, i, dpi) : null;
            using var pb = i < nb ? Render.Page(b, i, dpi) : null;
            var (pw, ph) = i < nb ? Render.PageSize(b, i) : Render.PageSize(a, i);
            var (img, diff) = DiffPage(pa, pb);
            using (img)
            {
                if (diff) changed.Add(i + 1);
                pages.Add((Render.Jpeg(img, 82), pw, ph));
            }
        }
        using var w = new PdfDocument();
        var cover = w.AddPage();
        using (var g = XGraphics.FromPdfPage(cover))
        {
            var title = new XFont("Sans", 20, XFontStyleEx.Bold);
            var body = new XFont("Sans", 11);
            double y = 72;
            g.DrawString("Comparison report", title, XBrushes.Black, 56, y);
            y += 34;
            void Line(string s, XBrush? br = null) { g.DrawString(s, body, br ?? XBrushes.Black, 56, y); y += 18; }
            Line($"Original: {Path.GetFileName(c.Files[0])} ({na} page{(na == 1 ? "" : "s")})");
            Line($"Changed:  {Path.GetFileName(c.Files[1])} ({nb} page{(nb == 1 ? "" : "s")})");
            y += 8;
            Line(changed.Count == 0
                ? "No visual differences found."
                : $"Differences on {changed.Count} of {n} page{(n == 1 ? "" : "s")}: {Ranges(changed)}");
            y += 8;
            g.DrawRectangle(new XSolidBrush(XColor.FromArgb(220, 40, 40)), 56, y - 10, 12, 12);
            g.DrawString("Red: in the original only (removed)", body, XBrushes.Black, 76, y); y += 20;
            g.DrawRectangle(new XSolidBrush(XColor.FromArgb(20, 150, 60)), 56, y - 10, 12, 12);
            g.DrawString("Green: in the changed file only (added)", body, XBrushes.Black, 76, y); y += 20;
            g.DrawString("Gray: unchanged content", body, XBrushes.Gray, 76, y);
        }
        foreach (var (jpeg, pw, ph) in pages) Optimize.AddImagePage(w, jpeg, pw, ph);
        w.Info.Title = "Comparison report";
        return Pdf.Save(w, c.Out($"compare_{Pdf.Stem(c.Files[0])}_vs_{Pdf.Stem(c.Files[1])}.pdf"));
    }

    private static (SKBitmap Image, bool Differs) DiffPage(SKBitmap? pa, SKBitmap? pb)
    {
        var refBmp = pb ?? pa!;
        int W = refBmp.Width, H = refBmp.Height;
        using var A = Fit(pa, W, H);
        using var B = Fit(pb, W, H);
        var outBmp = new SKBitmap(new SKImageInfo(W, H, SKColorType.Rgba8888, SKAlphaType.Premul));
        var sa = A.GetPixelSpan();
        var sb = B.GetPixelSpan();
        var so = outBmp.GetPixelSpan();
        long diffPx = 0;
        for (var k = 0; k < W * H; k++)
        {
            int o = k * 4;
            int la = (sa[o] * 299 + sa[o + 1] * 587 + sa[o + 2] * 114) / 1000;
            int lb = (sb[o] * 299 + sb[o + 1] * 587 + sb[o + 2] * 114) / 1000;
            var delta = Math.Abs(sa[o] - sb[o]) + Math.Abs(sa[o + 1] - sb[o + 1]) + Math.Abs(sa[o + 2] - sb[o + 2]);
            byte r, g, bl;
            if (delta > 60 && (la < 215 || lb < 215))
            {
                diffPx++;
                if (la < lb) (r, g, bl) = (220, 40, 40);       // ink only in the original
                else (r, g, bl) = (20, 150, 60);              // ink only in the changed file
            }
            else
            {
                var v = (byte)(255 - (255 - lb) * 35 / 100); // faded copy of the page
                (r, g, bl) = (v, v, v);
            }
            so[o] = r; so[o + 1] = g; so[o + 2] = bl; so[o + 3] = 255;
        }
        return (outBmp, diffPx > Math.Max(12, W * H / 200_000));
    }

    private static SKBitmap Fit(SKBitmap? src, int w, int h)
    {
        var bmp = new SKBitmap(new SKImageInfo(w, h, SKColorType.Rgba8888, SKAlphaType.Premul));
        using var cv = new SKCanvas(bmp);
        cv.Clear(SKColors.White);
        if (src is not null)
            cv.DrawBitmap(src, new SKRect(0, 0, w, h));
        return bmp;
    }

    private static string Ranges(List<int> pages)
    {
        var parts = new List<string>();
        for (var i = 0; i < pages.Count; i++)
        {
            var j = i;
            while (j + 1 < pages.Count && pages[j + 1] == pages[j] + 1) j++;
            parts.Add(j == i ? $"{pages[i]}" : $"{pages[i]}-{pages[j]}");
            i = j;
        }
        var s = "page " + string.Join(", ", parts);
        return s.Length > 90 ? s[..90] + "…" : s;
    }

    // ------------------------------------------------------------ Redact

    /// <summary>True redaction: pages with matches are flattened to an image with the matches blacked out,
    /// so the hidden text is gone from the file, not just covered.</summary>
    public static string Redact(ToolContext c)
    {
        var src = c.First;
        var patterns = new List<string>();
        foreach (var t in c.Str("terms").Split([',', '\n', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (t.Length == 0) continue;
            patterns.Add(string.Join(@"\s*", t.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Select(Regex.Escape)));
        }
        if (c.Str("emails", "no") == "yes") patterns.Add(@"[\w.+-]+@[\w-]+(?:\.[\w-]+)+");
        if (c.Str("numbers", "no") == "yes") patterns.Add(@"\+?\d(?:[\s().-]?\d){6,}");
        if (patterns.Count == 0) throw new ToolException("Enter the words to redact, or pick emails or numbers.");
        if (patterns.Count > 200) throw new ToolException("Enter at most 200 words to redact.");
        var opts = RegexOptions.CultureInvariant | (c.Str("match_case", "no") == "yes" ? 0 : RegexOptions.IgnoreCase);
        var rx = new Regex(string.Join("|", patterns.Select(p => $"(?:{p})")), opts, TimeSpan.FromSeconds(5));
        var dpi = c.Int("dpi", 200, 100, 300);
        var color = c.Str("color", "black") == "white" ? SKColors.White : SKColors.Black;

        var bytes = File.ReadAllBytes(src);
        using var doc = Pdf.Open(src, PdfDocumentOpenMode.Import);
        if (doc.PageCount > Pdf.MaxRenderPages) throw new ToolException($"This PDF has more than {Pdf.MaxRenderPages} pages.");
        var hits = new Dictionary<int, List<(double, double, double, double)>>();
        using (var pig = PigDocument.Open(src))
        {
            for (var i = 0; i < doc.PageCount; i++)
            {
                var boxes = FindBoxes(pig.GetPage(i + 1), rx);
                if (boxes.Count > 0) hits[i] = boxes;
            }
        }
        if (hits.Count == 0)
            throw new ToolException("None of those words were found. Scanned pages need OCR before they can be searched.");

        using var w = new PdfDocument();
        for (var i = 0; i < doc.PageCount; i++)
        {
            if (!hits.TryGetValue(i, out var boxes)) { w.AddPage(doc.Pages[i]); continue; }
            var (pw, ph) = Render.PageSize(bytes, i);
            using var bmp = Render.Page(bytes, i, dpi);
            using (var cv = new SKCanvas(bmp))
            using (var p = new SKPaint { Color = color })
                foreach (var (x0, y0, x1, y1) in boxes)
                    cv.DrawRect(SKRect.Create((float)(x0 * bmp.Width), (float)(y0 * bmp.Height),
                        (float)((x1 - x0) * bmp.Width), (float)((y1 - y0) * bmp.Height)), p);
            Optimize.AddImagePage(w, Render.Jpeg(bmp, 90), pw, ph);
        }
        return Pdf.Save(w, c.Out($"{Pdf.Stem(src)}_redacted.pdf"));
    }

    /// <summary>Boxes of every match on a page, as fractions of the displayed page (origin top-left).</summary>
    private static List<(double, double, double, double)> FindBoxes(UglyToad.PdfPig.Content.Page page, Regex rx)
    {
        var text = new StringBuilder();
        var owner = new List<int>(); // char index -> letter index (-1 for separators)
        var letters = new List<UglyToad.PdfPig.Content.Letter>();
        foreach (var word in page.GetWords())
        {
            if (text.Length > 0) { text.Append(' '); owner.Add(-1); }
            foreach (var l in word.Letters)
            {
                letters.Add(l);
                foreach (var ch in l.Value) { text.Append(ch); owner.Add(letters.Count - 1); }
            }
        }
        var result = new List<(double, double, double, double)>();
        if (letters.Count == 0) return result;
        // PdfPig reports positions as the page is displayed: crop box origin at the bottom left,
        // /Rotate already applied, y upwards.
        double W = page.Width, H = page.Height;
        if (W <= 0 || H <= 0) return result;
        foreach (Match m in rx.Matches(text.ToString()))
        {
            if (m.Length == 0) continue;
            foreach (var k in owner.Skip(m.Index).Take(m.Length).Where(k => k >= 0).Distinct())
            {
                var l = letters[k];
                var bb = l.BoundingBox;
                var xs = new[] { bb.BottomLeft.X, bb.BottomRight.X, bb.TopLeft.X, bb.TopRight.X, l.StartBaseLine.X, l.EndBaseLine.X };
                var ys = new[] { bb.BottomLeft.Y, bb.BottomRight.Y, bb.TopLeft.Y, bb.TopRight.Y, l.StartBaseLine.Y, l.EndBaseLine.Y };
                var pad = Math.Max(1, (l.PointSize > 0 ? l.PointSize : 10) * 0.22);
                double x0 = xs.Min() - pad, x1 = xs.Max() + pad, y0 = ys.Min() - pad, y1 = ys.Max() + pad;
                result.Add((Math.Clamp(x0 / W, 0, 1), Math.Clamp(1 - y1 / H, 0, 1),
                            Math.Clamp(x1 / W, 0, 1), Math.Clamp(1 - y0 / H, 0, 1)));
            }
        }
        return result;
    }

    // ------------------------------------------------------------ Remove blank pages

    public static string RemoveBlank(ToolContext c)
    {
        var src = c.First;
        var bytes = File.ReadAllBytes(src);
        using var doc = Pdf.Open(src);
        if (doc.PageCount > Pdf.MaxRenderPages) throw new ToolException($"This PDF has more than {Pdf.MaxRenderPages} pages.");
        var limit = c.Str("sensitivity", "normal") switch { "strict" => 0.00002, "loose" => 0.0008, _ => 0.00015 };
        var keep = new List<int>();
        for (var i = 0; i < doc.PageCount; i++)
            if (InkRatio(bytes, i) > limit) keep.Add(i);
        if (keep.Count == 0) throw new ToolException("Every page looks blank, so nothing would be left.");
        if (keep.Count == doc.PageCount) throw new ToolException("No blank pages were found.");
        using var w = new PdfDocument();
        foreach (var i in keep) w.AddPage(doc.Pages[i]);
        return Pdf.Save(w, c.Out($"{Pdf.Stem(src)}_no_blanks.pdf"));
    }

    /// <summary>Share of dark pixels on a page, ignoring a thin border where scanners leave shadows.</summary>
    public static double InkRatio(byte[] pdf, int index)
    {
        using var bmp = Render.Page(pdf, index, 60);
        int W = bmp.Width, H = bmp.Height, mx = W * 3 / 100, my = H * 3 / 100, bpp = bmp.BytesPerPixel;
        var px = bmp.GetPixelSpan();
        long dark = 0, total = 0;
        for (var y = my; y < H - my; y++)
            for (var x = mx; x < W - mx; x++)
            {
                var o = (y * W + x) * bpp;
                var lum = bpp == 1 ? px[o] : (px[o] * 299 + px[o + 1] * 587 + px[o + 2] * 114) / 1000;
                total++;
                if (lum < 180) dark++;
            }
        return total == 0 ? 0 : (double)dark / total;
    }

    // ------------------------------------------------------------ Sanitize

    public static string Sanitize(ToolContext c)
    {
        var src = c.First;
        using var doc = Pdf.Open(src, PdfDocumentOpenMode.Modify);
        bool scripts = c.Str("scripts", "yes") == "yes", files = c.Str("attachments", "yes") == "yes";
        bool meta = c.Str("metadata", "yes") == "yes";
        var annots = c.Str("annotations", "keep");
        var catalog = doc.Internals.Catalog;
        var names = catalog.Elements.GetDictionary("/Names");
        if (scripts)
        {
            catalog.Elements.Remove("/AA");
            if (catalog.Elements.GetDictionary("/OpenAction") is { } oa && IsActive(oa)) catalog.Elements.Remove("/OpenAction");
            names?.Elements.Remove("/JavaScript");
            catalog.Elements.GetDictionary("/AcroForm")?.Elements.Remove("/XFA");
        }
        if (files) names?.Elements.Remove("/EmbeddedFiles");
        if (meta)
        {
            catalog.Elements.Remove("/Metadata");
            catalog.Elements.Remove("/PieceInfo");
        }
        foreach (var page in doc.Pages)
        {
            if (scripts) page.Elements.Remove("/AA");
            if (meta) { page.Elements.Remove("/Metadata"); page.Elements.Remove("/PieceInfo"); }
            var arr = page.Elements.GetArray("/Annots");
            if (arr is null) continue;
            var kept = new List<PdfItem>();
            for (var i = 0; i < arr.Elements.Count; i++)
            {
                var a = arr.Elements.GetDictionary(i);
                if (a is null) continue;
                var sub = a.Elements.GetName("/Subtype");
                if (files && sub == "/FileAttachment") continue;
                if (annots == "comments" && sub is not ("/Link" or "/Widget")) continue;
                if (annots == "all" && sub != "/Widget") continue;
                if (scripts)
                {
                    a.Elements.Remove("/AA");
                    if (a.Elements.GetDictionary("/A") is { } act && IsActive(act)) a.Elements.Remove("/A");
                }
                kept.Add(arr.Elements[i]);
            }
            arr.Elements.Clear();
            foreach (var k in kept) arr.Elements.Add(k);
            if (kept.Count == 0) page.Elements.Remove("/Annots");
        }
        if (scripts && catalog.Elements.GetDictionary("/AcroForm") is { } form)
            foreach (var f in AllFields(form.Elements.GetArray("/Fields")))
                f.Elements.Remove("/AA");
        var path = c.Out($"{Pdf.Stem(src)}_sanitized.pdf");
        Pdf.Save(doc, path);
        if (meta) Security.AppendInfo(path, []);
        return path;
    }

    private static bool IsActive(PdfDictionary action) =>
        action.Elements.GetName("/S") is "/JavaScript" or "/Launch" or "/ImportData" or "/SubmitForm" or "/Rendition";

    private static IEnumerable<PdfDictionary> AllFields(PdfArray? fields, int depth = 0)
    {
        if (fields is null || depth > 20) yield break;
        for (var i = 0; i < fields.Elements.Count; i++)
        {
            if (fields.Elements.GetDictionary(i) is not { } f) continue;
            yield return f;
            foreach (var kid in AllFields(f.Elements.GetArray("/Kids"), depth + 1)) yield return kid;
        }
    }

    // ------------------------------------------------------------ Image / logo stamp on a PDF

    public static string StampImage(ToolContext c)
    {
        var pdfs = c.Files.Where(IsPdf).ToList();
        var imgs = c.Files.Where(f => ImageExts.Contains(Path.GetExtension(f).ToLowerInvariant())).ToList();
        if (pdfs.Count != 1 || imgs.Count != 1) throw new ToolException("Add one PDF and one image (your logo or stamp).");
        var opacity = c.Num("opacity", 0.5, 0.05, 1);
        var widthPct = c.Num("size", 25, 3, 100) / 100;
        var pos = c.Str("position", "center");
        using var doc = Pdf.Open(pdfs[0], PdfDocumentOpenMode.Modify);
        var pages = Pdf.FlatPages(c.Str("pages", "all"), doc.PageCount);
        using var images = new AlphaImages();
        XImage x;
        int iw, ih;
        using (var img = Images.Load(imgs[0]))
        {
            if (img.Width * (long)img.Height > 40_000_000) throw new ToolException("The image is too large.");
            iw = img.Width; ih = img.Height;
            using var faded = new SKBitmap(new SKImageInfo(iw, ih, SKColorType.Rgba8888, SKAlphaType.Premul));
            using (var cv = new SKCanvas(faded))
            using (var p = new SKPaint { Color = SKColors.White.WithAlpha((byte)Math.Round(opacity * 255)) })
            {
                cv.Clear(SKColors.Transparent);
                cv.DrawBitmap(img, 0, 0, p);
            }
            x = images.Add(faded);
        }
        foreach (var i in pages)
            Pdf.DrawOnPage(doc.Pages[i], (g, W, H) =>
            {
                var bw = W * widthPct;
                var bh = bw * ih / iw;
                if (bh > H * 0.95) { bh = H * 0.95; bw = bh * iw / ih; }
                var m = Math.Min(W, H) * 0.04;
                var (vx, vy) = pos switch
                {
                    "top-left" => (m, m),
                    "top-center" => ((W - bw) / 2, m),
                    "top-right" => (W - bw - m, m),
                    "bottom-left" => (m, H - bh - m),
                    "bottom-center" => ((W - bw) / 2, H - bh - m),
                    "bottom-right" => (W - bw - m, H - bh - m),
                    _ => ((W - bw) / 2, (H - bh) / 2),
                };
                g.DrawImage(x, vx, vy, bw, bh);
            }, images);
        return Pdf.Save(doc, c.Out($"{Pdf.Stem(pdfs[0])}_stamped.pdf"));
    }

    // ------------------------------------------------------------ PDF to TIFF

    public static string PdfToTiff(ToolContext c)
    {
        var src = c.First;
        Pdf.Open(src).Dispose();
        var bytes = File.ReadAllBytes(src);
        Render.CheckPageLimit(bytes);
        var dpi = c.Int("dpi", 200, 72, 300);
        var mode = c.Str("color", "color");
        var n = Render.PageCount(bytes);
        var path = c.Out($"{Pdf.Stem(src)}.tif");
        using (var tif = Tiff.Open(path, "w") ?? throw new ToolException("The TIFF file could not be written.", 500))
        {
            for (var i = 0; i < n; i++)
            {
                using var raw = Render.Page(bytes, i, dpi, gray: mode != "color");
                using var bmp = Render.Opaque(raw);
                int W = bmp.Width, H = bmp.Height;
                tif.SetField(TiffTag.IMAGEWIDTH, W);
                tif.SetField(TiffTag.IMAGELENGTH, H);
                tif.SetField(TiffTag.PLANARCONFIG, PlanarConfig.CONTIG);
                tif.SetField(TiffTag.XRESOLUTION, (float)dpi);
                tif.SetField(TiffTag.YRESOLUTION, (float)dpi);
                tif.SetField(TiffTag.RESOLUTIONUNIT, ResUnit.INCH);
                tif.SetField(TiffTag.SUBFILETYPE, FileType.PAGE);
                tif.SetField(TiffTag.PAGENUMBER, i, n);
                tif.SetField(TiffTag.SOFTWARE, "Anysol Suite");
                var px = bmp.GetPixelSpan();
                var bpp = bmp.BytesPerPixel;
                if (mode == "bw")
                {
                    tif.SetField(TiffTag.BITSPERSAMPLE, 1);
                    tif.SetField(TiffTag.SAMPLESPERPIXEL, 1);
                    tif.SetField(TiffTag.PHOTOMETRIC, Photometric.MINISWHITE);
                    tif.SetField(TiffTag.COMPRESSION, Compression.CCITTFAX4);
                    tif.SetField(TiffTag.ROWSPERSTRIP, H);
                    var row = new byte[(W + 7) / 8];
                    for (var y = 0; y < H; y++)
                    {
                        Array.Clear(row);
                        for (var x = 0; x < W; x++)
                            if (Lum(px, bpp, (y * W + x) * bpp) < 160) row[x >> 3] |= (byte)(0x80 >> (x & 7));
                        tif.WriteScanline(row, y);
                    }
                }
                else
                {
                    var color = mode == "color";
                    tif.SetField(TiffTag.BITSPERSAMPLE, 8);
                    tif.SetField(TiffTag.SAMPLESPERPIXEL, color ? 3 : 1);
                    tif.SetField(TiffTag.PHOTOMETRIC, color ? Photometric.RGB : Photometric.MINISBLACK);
                    tif.SetField(TiffTag.COMPRESSION, Compression.ADOBE_DEFLATE);
                    tif.SetField(TiffTag.ROWSPERSTRIP, tif.DefaultStripSize(0));
                    var row = new byte[W * (color ? 3 : 1)];
                    var bgra = bmp.ColorType == SKColorType.Bgra8888;
                    for (var y = 0; y < H; y++)
                    {
                        for (var x = 0; x < W; x++)
                        {
                            var o = (y * W + x) * bpp;
                            if (!color) row[x] = (byte)Lum(px, bpp, o);
                            else if (bpp == 1) row[x * 3] = row[x * 3 + 1] = row[x * 3 + 2] = px[o];
                            else
                            {
                                row[x * 3] = px[o + (bgra ? 2 : 0)];
                                row[x * 3 + 1] = px[o + 1];
                                row[x * 3 + 2] = px[o + (bgra ? 0 : 2)];
                            }
                        }
                        tif.WriteScanline(row, y);
                    }
                }
                tif.WriteDirectory();
            }
        }
        return path;
    }

    private static int Lum(ReadOnlySpan<byte> px, int bpp, int o) =>
        bpp == 1 ? px[o] : (px[o] * 299 + px[o + 1] * 587 + px[o + 2] * 114) / 1000;

    // ------------------------------------------------------------ Image tools

    public static string RotateImage(ToolContext c)
    {
        var angle = c.Int("angle", 90, 0, 270);
        var flip = c.Str("flip", "none");
        if (angle is not (0 or 90 or 180 or 270)) angle = 90;
        if (angle == 0 && flip == "none") throw new ToolException("Choose a rotation or a flip.");
        return ImageBatch(c, "rotated", img =>
        {
            var swap = angle is 90 or 270;
            var outBmp = new SKBitmap(new SKImageInfo(swap ? img.Height : img.Width, swap ? img.Width : img.Height,
                SKColorType.Rgba8888, img.AlphaType == SKAlphaType.Opaque ? SKAlphaType.Opaque : SKAlphaType.Premul));
            using var cv = new SKCanvas(outBmp);
            cv.Clear(SKColors.Transparent);
            cv.Translate(outBmp.Width / 2f, outBmp.Height / 2f);
            cv.RotateDegrees(angle);
            if (flip == "horizontal") cv.Scale(swap ? 1 : -1, swap ? -1 : 1);
            else if (flip == "vertical") cv.Scale(swap ? -1 : 1, swap ? 1 : -1);
            cv.DrawBitmap(img, -img.Width / 2f, -img.Height / 2f);
            return outBmp;
        });
    }

    public static string WatermarkImage(ToolContext c)
    {
        var text = c.Str("text").Trim();
        if (text.Length == 0) throw new ToolException("Enter watermark text.");
        if (text.Length > 80) text = text[..80];
        var alpha = (byte)Math.Round(c.Num("opacity", 0.35, 0.05, 1) * 255);
        var color = ParseColor(c.Str("color"), new SKColor(255, 255, 255)).WithAlpha(alpha);
        var layout = c.Str("layout", "center");
        var sizePct = c.Num("size", 8, 1, 40) / 100;
        using var typeface = SKTypeface.FromData(SKData.CreateCopy(new Fonts().GetFont("Sans#b")!));
        return ImageBatch(c, "watermarked", img =>
        {
            var outBmp = new SKBitmap(new SKImageInfo(img.Width, img.Height, SKColorType.Rgba8888,
                img.AlphaType == SKAlphaType.Opaque ? SKAlphaType.Opaque : SKAlphaType.Premul));
            using var cv = new SKCanvas(outBmp);
            cv.Clear(SKColors.Transparent);
            cv.DrawBitmap(img, 0, 0);
            var size = (float)Math.Max(8, Math.Min(img.Width, img.Height) * sizePct);
            using var font = new SKFont(typeface, size);
            using var paint = new SKPaint { Color = color, IsAntialias = true };
            using var shadow = new SKPaint { Color = SKColors.Black.WithAlpha((byte)(alpha / 3)), IsAntialias = true };
            var tw = font.MeasureText(text);
            void Draw(float x, float y)
            {
                cv.DrawText(text, x + size / 18, y + size / 18, SKTextAlign.Center, font, shadow);
                cv.DrawText(text, x, y, SKTextAlign.Center, font, paint);
            }
            switch (layout)
            {
                case "tile":
                    cv.RotateDegrees(-30, img.Width / 2f, img.Height / 2f);
                    var stepX = tw + size * 2;
                    var stepY = size * 4;
                    var diag = (float)Math.Sqrt((double)img.Width * img.Width + (double)img.Height * img.Height);
                    for (var y = -diag; y < diag * 1.5; y += stepY)
                        for (var x = -diag + (int)(y / stepY) % 2 * stepX / 2; x < diag * 1.5; x += stepX)
                            Draw(x, y);
                    break;
                case "bottom-right":
                    Draw(img.Width - tw / 2 - size * 0.6f, img.Height - size * 0.6f);
                    break;
                case "diagonal":
                    cv.RotateDegrees(-35, img.Width / 2f, img.Height / 2f);
                    Draw(img.Width / 2f, img.Height / 2f + size / 3);
                    break;
                default:
                    Draw(img.Width / 2f, img.Height / 2f + size / 3);
                    break;
            }
            return outBmp;
        });
    }

    public static string ImageToText(ToolContext c)
    {
        if (!Optimize.OcrAvailable()) throw new ToolException("OCR is not installed on this server.");
        var langs = Optimize.OcrLanguages();
        var lang = c.Str("lang", "eng");
        if (!langs.Contains(lang)) lang = langs.Contains("eng") ? "eng" : langs[0];
        var outputs = new List<string>();
        using var engine = new Tesseract.TesseractEngine(Optimize.TessDataDir, lang, Tesseract.EngineMode.LstmOnly);
        foreach (var f in c.Files)
        {
            var png = Path.Combine(c.OutDir, "ocr_input.png");
            using (var img = Images.Load(f))
            using (var flat = Render.Opaque(img))
                File.WriteAllBytes(png, Render.Encode(flat, SKEncodedImageFormat.Png, 100));
            string text;
            using (var pix = Tesseract.Pix.LoadFromFile(png))
            using (var page = engine.Process(pix))
                text = page.GetText() ?? "";
            File.Delete(png);
            var path = UniqueOut(c, $"{Pdf.Stem(f)}.txt");
            File.WriteAllText(path, text.Trim() + Environment.NewLine, new UTF8Encoding(false));
            outputs.Add(path);
        }
        return Pdf.SingleOrZip(outputs, c.Out("images_text.zip"));
    }

    private static string ImageBatch(ToolContext c, string suffix, Func<SKBitmap, SKBitmap> fn)
    {
        var outputs = new List<string>();
        foreach (var f in c.Files)
        {
            using var img = Images.Load(f);
            using var result = fn(img);
            var fmt = Path.GetExtension(f).ToLowerInvariant() switch { ".png" => "png", ".webp" => "webp", _ => "jpg" };
            var path = UniqueOut(c, $"{Pdf.Stem(f)}_{suffix}.{fmt}");
            var data = fmt switch
            {
                "png" => Render.Encode(result, SKEncodedImageFormat.Png, 100),
                "webp" => Render.Encode(result, SKEncodedImageFormat.Webp, 90),
                _ => Render.Jpeg(result, 90),
            };
            File.WriteAllBytes(path, data);
            outputs.Add(path);
        }
        return Pdf.SingleOrZip(outputs, c.Out($"images_{suffix}.zip"));
    }

    private static string UniqueOut(ToolContext c, string name)
    {
        var path = c.Out(name);
        for (var k = 2; File.Exists(path); k++)
            path = c.Out($"{Path.GetFileNameWithoutExtension(name)}_{k}{Path.GetExtension(name)}");
        return path;
    }

    private static SKColor ParseColor(string hex, SKColor fallback) =>
        HexRx().IsMatch(hex ?? "") ? new SKColor(
            byte.Parse(hex.AsSpan(1, 2), NumberStyles.HexNumber),
            byte.Parse(hex.AsSpan(3, 2), NumberStyles.HexNumber),
            byte.Parse(hex.AsSpan(5, 2), NumberStyles.HexNumber)) : fallback;

    [GeneratedRegex("^#[0-9a-fA-F]{6}$")]
    private static partial Regex HexRx();
}
