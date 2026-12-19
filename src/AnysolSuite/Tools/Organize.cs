using System.Text.Json;
using System.Text.RegularExpressions;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;

namespace AnysolSuite.Tools;

/// <summary>Merge, split, reorder, rotate, mix and page-layout tools.</summary>
public static class Organize
{
    public static string Merge(ToolContext c)
    {
        if (c.Files.Count < 2) throw new ToolException("Add at least two PDFs to merge.");
        using var output = new PdfDocument();
        foreach (var f in c.Files)
        {
            using var src = Pdf.Open(f);
            foreach (var p in src.Pages) output.AddPage(p);
        }
        return Pdf.Save(output, c.Out("merged.pdf"));
    }

    private static string WritePages(PdfDocument src, IEnumerable<int> pages, string path)
    {
        using var w = new PdfDocument();
        foreach (var i in pages) w.AddPage(src.Pages[i]);
        return Pdf.Save(w, path);
    }

    public static string Split(ToolContext c)
    {
        var path = c.First;
        using var src = Pdf.Open(path);
        var total = src.PageCount;
        var stem = Pdf.Stem(path);
        var mode = c.Str("mode", "ranges");
        List<List<int>> groups;
        switch (mode)
        {
            case "bookmarks":
                return Pdf.SingleOrZip(SplitBookmarks(src, c), c.Out($"{stem}_split.zip"));
            case "size":
                return Pdf.SingleOrZip(SplitSize(src, path, c, c.Num("max_mb", 5, 0.1)), c.Out($"{stem}_split.zip"));
            case "every":
                groups = Enumerable.Range(0, total).Select(i => new List<int> { i }).ToList();
                break;
            case "every_n":
                var n = c.Int("every_n", 2, 1);
                groups = Enumerable.Range(0, (total + n - 1) / n)
                    .Select(k => Enumerable.Range(k * n, Math.Min(n, total - k * n)).ToList()).ToList();
                break;
            case "extract":
                groups = [Pdf.FlatPages(c.Str("ranges"), total)];
                break;
            default:
                groups = Pdf.ParseRanges(c.Str("ranges"), total);
                break;
        }
        var outputs = new List<string>();
        foreach (var g in groups)
        {
            var label = g.Count == 1 ? $"{g[0] + 1}" : $"{g[0] + 1}-{g[^1] + 1}";
            outputs.Add(WritePages(src, g, c.Out($"{stem}_pages_{label}.pdf")));
        }
        return Pdf.SingleOrZip(outputs, c.Out($"{stem}_split.zip"));
    }

    private static List<string> SplitBookmarks(PdfDocument src, ToolContext c)
    {
        var marks = new SortedDictionary<int, string>();
        foreach (var o in src.Outlines)
        {
            if (o.DestinationPage is not { } page) continue;
            var idx = IndexOf(src, page);
            if (idx >= 0) marks.TryAdd(idx, o.Title);
        }
        if (marks.Count == 0) throw new ToolException("This PDF has no bookmarks to split by.");
        if (!marks.ContainsKey(0)) marks[0] = "Start";
        var list = marks.ToList();
        var outputs = new List<string>();
        for (var k = 0; k < list.Count; k++)
        {
            var start = list[k].Key;
            var end = k + 1 < list.Count ? list[k + 1].Key : src.PageCount;
            var safe = Regex.Replace(list[k].Value, @"[^\w\- ]+", "_").Trim();
            if (safe.Length > 50) safe = safe[..50];
            if (safe.Length == 0) safe = $"part{k + 1}";
            outputs.Add(WritePages(src, Enumerable.Range(start, end - start), c.Out($"{k + 1:00}_{safe}.pdf")));
        }
        return outputs;
    }

    private static int IndexOf(PdfDocument doc, PdfPage page)
    {
        for (var i = 0; i < doc.PageCount; i++)
            if (ReferenceEquals(doc.Pages[i], page) || doc.Pages[i].Reference == page.Reference) return i;
        return -1;
    }

    private static List<string> SplitSize(PdfDocument src, string path, ToolContext c, double maxMb)
    {
        var limit = (long)(maxMb * 1024 * 1024);
        long SizeOf(List<int> idx)
        {
            using var w = new PdfDocument();
            foreach (var i in idx) w.AddPage(src.Pages[i]);
            using var ms = new MemoryStream();
            w.Save(ms, false);
            return ms.Length;
        }
        var parts = new List<List<int>>();
        var cur = new List<int>();
        for (var i = 0; i < src.PageCount; i++)
        {
            if (cur.Count > 0 && SizeOf([.. cur, i]) > limit)
            {
                parts.Add(cur);
                cur = [];
            }
            cur.Add(i);
        }
        if (cur.Count > 0) parts.Add(cur);
        var stem = Pdf.Stem(path);
        return parts.Select((p, k) => WritePages(src, p, c.Out($"{stem}_part{k + 1:00}.pdf"))).ToList();
    }

    public static string Rotate(ToolContext c)
    {
        var deg = c.Int("angle", 90);
        if (deg is not (90 or 180 or 270)) throw new ToolException("Angle must be 90, 180 or 270.");
        using var doc = Pdf.Open(c.First, PdfDocumentOpenMode.Modify);
        var targets = Pdf.FlatPages(c.Str("pages", "all"), doc.PageCount).ToHashSet();
        for (var i = 0; i < doc.PageCount; i++)
            if (targets.Contains(i)) doc.Pages[i].Rotate = (doc.Pages[i].Rotate + deg) % 360;
        return Pdf.Save(doc, c.Out($"{Pdf.Stem(c.First)}_rotated.pdf"));
    }

    public static string Reorder(ToolContext c)
    {
        using var src = Pdf.Open(c.First);
        var seq = Pdf.ParseRanges(c.Str("order"), src.PageCount).SelectMany(g => g);
        return WritePages(src, seq, c.Out($"{Pdf.Stem(c.First)}_reordered.pdf"));
    }

    public static string RemovePages(ToolContext c)
    {
        using var src = Pdf.Open(c.First);
        if (string.IsNullOrWhiteSpace(c.Str("pages"))) throw new ToolException("Enter the pages to remove.");
        var drop = Pdf.FlatPages(c.Str("pages"), src.PageCount).ToHashSet();
        if (drop.Count >= src.PageCount) throw new ToolException("You can't remove every page.");
        return WritePages(src, Enumerable.Range(0, src.PageCount).Where(i => !drop.Contains(i)),
            c.Out($"{Pdf.Stem(c.First)}_trimmed.pdf"));
    }

    public static string AlternateMix(ToolContext c)
    {
        if (c.Files.Count < 2) throw new ToolException("Add at least two PDFs to mix.");
        var docs = c.Files.Select(f => Pdf.Open(f)).ToList();
        try
        {
            var seqs = docs.Select(d => Enumerable.Range(0, d.PageCount).ToList()).ToList();
            if (c.Str("reverse_second") == "yes") seqs[1].Reverse();
            using var w = new PdfDocument();
            for (var i = 0; i < seqs.Max(s => s.Count); i++)
                for (var d = 0; d < docs.Count; d++)
                    if (i < seqs[d].Count) w.AddPage(docs[d].Pages[seqs[d][i]]);
            return Pdf.Save(w, c.Out("mixed.pdf"));
        }
        finally { docs.ForEach(d => d.Dispose()); }
    }

    /// <summary>Visual organizer: spec is [{f: file index, p: page index or -1 for blank, r: rotation}].</summary>
    public static string OrganizePages(ToolContext c)
    {
        List<JsonElement> items;
        try
        {
            items = JsonSerializer.Deserialize<List<JsonElement>>(c.Str("spec", "[]")) ?? [];
        }
        catch { items = []; }
        if (items.Count == 0) throw new ToolException("Nothing to save: add at least one page.");
        var docs = c.Files.Select(f => Pdf.Open(f)).ToList();
        try
        {
            using var w = new PdfDocument();
            XSize last = new(595.28, 841.89);
            foreach (var it in items.Take(5000))
            {
                int Get(string k) => it.TryGetProperty(k, out var v) && v.TryGetInt32(out var n) ? n : 0;
                int f = Get("f"), p = Get("p"), r = ((Get("r") % 360) + 360) % 360;
                if (p == -1)
                {
                    var blank = w.AddPage();
                    blank.Width = XUnit.FromPoint(last.Width);
                    blank.Height = XUnit.FromPoint(last.Height);
                    continue;
                }
                if (f < 0 || f >= docs.Count || p < 0 || p >= docs[f].PageCount)
                    throw new ToolException("The page list refers to a page that doesn't exist.");
                var added = w.AddPage(docs[f].Pages[p]);
                if (r is 90 or 180 or 270) added.Rotate = (added.Rotate + r) % 360;
                var box = added.MediaBoxReadOnly;
                last = new XSize(box.Width, box.Height);
            }
            var name = c.Files.Count > 1 ? "organized.pdf" : $"{Pdf.Stem(c.First)}_organized.pdf";
            return Pdf.Save(w, c.Out(name));
        }
        finally { docs.ForEach(d => d.Dispose()); }
    }

    // ------------------------------------------------------------ page layout

    public static readonly Dictionary<string, XSize> Sizes = new()
    {
        ["a3"] = new(841.89, 1190.55), ["a4"] = new(595.28, 841.89), ["a5"] = new(419.53, 595.28),
        ["letter"] = new(612, 792), ["legal"] = new(612, 1008),
    };

    private static XSize Target(string size, string orientation, double srcW, double srcH)
    {
        var t = Sizes.GetValueOrDefault(size, Sizes["a4"]);
        var landscape = orientation == "landscape" || (orientation == "auto" && srcW > srcH);
        return landscape ? new XSize(t.Height, t.Width) : t;
    }

    /// <summary>Draws page <paramref name="index"/> of <paramref name="form"/> (as displayed) into a rectangle.</summary>
    private static void DrawPage(XGraphics gfx, XPdfForm form, int index, XRect rect)
    {
        form.PageIndex = index;
        gfx.DrawImage(form, rect);
    }

    public static string ResizePages(ToolContext c)
    {
        var size = c.Str("size", "a4");
        var orientation = c.Str("orientation", "auto");
        using var check = Pdf.Open(c.First);
        using var form = XPdfForm.FromFile(c.First);
        using var w = new PdfDocument();
        for (var i = 0; i < check.PageCount; i++)
        {
            form.PageIndex = i;
            double sw = form.PointWidth, sh = form.PointHeight;
            var t = Target(size, orientation, sw, sh);
            var page = w.AddPage();
            page.Width = XUnit.FromPoint(t.Width);
            page.Height = XUnit.FromPoint(t.Height);
            var s = Math.Min(t.Width / sw, t.Height / sh);
            using var gfx = XGraphics.FromPdfPage(page);
            DrawPage(gfx, form, i, new XRect((t.Width - sw * s) / 2, (t.Height - sh * s) / 2, sw * s, sh * s));
        }
        return Pdf.Save(w, c.Out($"{Pdf.Stem(c.First)}_{size}.pdf"));
    }

    public static string NUp(ToolContext c)
    {
        var n = c.Str("per_sheet", "2") switch { "4" => 4, "6" => 6, "9" => 9, _ => 2 };
        var (cols, rows) = n switch { 4 => (2, 2), 6 => (3, 2), 9 => (3, 3), _ => (2, 1) };
        using var check = Pdf.Open(c.First);
        using var form = XPdfForm.FromFile(c.First);
        form.PageIndex = 0;
        double pw = form.PointWidth, ph = form.PointHeight;
        var portrait = Sizes.GetValueOrDefault(c.Str("size", "a4"), Sizes["a4"]);
        double SW, SH;
        var orientation = c.Str("orientation", "auto");
        if (orientation == "auto")
        {
            (double cell, double sw, double sh, int c2, int r2) best = (-1, 0, 0, cols, rows);
            foreach (var (sw, sh) in new[] { (portrait.Width, portrait.Height), (portrait.Height, portrait.Width) })
                foreach (var (cc, rr) in new[] { (cols, rows), (rows, cols) })
                {
                    var cell = Math.Min(sw / cc / pw, sh / rr / ph);
                    if (cell > best.cell) best = (cell, sw, sh, cc, rr);
                }
            (_, SW, SH, cols, rows) = best;
        }
        else
        {
            var landscape = orientation == "landscape";
            (SW, SH) = landscape ? (portrait.Height, portrait.Width) : (portrait.Width, portrait.Height);
            if (SW > SH && rows > cols) (cols, rows) = (rows, cols);
        }
        const double margin = 18, gap = 10;
        var cw = (SW - 2 * margin - gap * (cols - 1)) / cols;
        var ch = (SH - 2 * margin - gap * (rows - 1)) / rows;
        var border = c.Str("border") == "yes";
        using var w = new PdfDocument();
        for (var start = 0; start < check.PageCount; start += n)
        {
            var sheet = w.AddPage();
            sheet.Width = XUnit.FromPoint(SW);
            sheet.Height = XUnit.FromPoint(SH);
            using var gfx = XGraphics.FromPdfPage(sheet);
            for (var k = 0; k < n && start + k < check.PageCount; k++)
            {
                form.PageIndex = start + k;
                double bw = form.PointWidth, bh = form.PointHeight;
                var s = Math.Min(cw / bw, ch / bh);
                int col = k % cols, row = k / cols;
                var x0 = margin + col * (cw + gap) + (cw - bw * s) / 2;
                var y0 = margin + row * (ch + gap) + (ch - bh * s) / 2;
                var rect = new XRect(x0, y0, bw * s, bh * s);
                DrawPage(gfx, form, start + k, rect);
                if (border) gfx.DrawRectangle(new XPen(XColor.FromArgb(153, 153, 153), 0.5), rect);
            }
        }
        return Pdf.Save(w, c.Out($"{Pdf.Stem(c.First)}_{n}-up.pdf"));
    }

    /// <summary>Booklet: pages arranged two to a side so the printed, folded stack reads in order.
    /// Sheet i (0-based) carries pages [n-1-2i | 2i] on the front and [2i+1 | n-2-2i] on the back.</summary>
    public static string Booklet(ToolContext c)
    {
        using var check = Pdf.Open(c.First);
        using var form = XPdfForm.FromFile(c.First);
        var count = check.PageCount;
        var n = (count + 3) / 4 * 4;
        var portrait = Sizes.GetValueOrDefault(c.Str("size", "a4"), Sizes["a4"]);
        double SW = portrait.Height, SH = portrait.Width, half = SW / 2;
        var rtl = c.Str("binding", "left") == "right";
        var margin = c.Str("margin", "small") switch { "none" => 0.0, "large" => 28.0, _ => 12.0 };
        var marks = c.Str("fold_line", "no") == "yes";
        using var w = new PdfDocument();
        void Side(int left, int right)
        {
            if (rtl) (left, right) = (right, left);
            var sheet = w.AddPage();
            sheet.Width = XUnit.FromPoint(SW);
            sheet.Height = XUnit.FromPoint(SH);
            using var gfx = XGraphics.FromPdfPage(sheet);
            foreach (var (page, x) in new[] { (left, 0.0), (right, half) })
            {
                if (page >= count) continue; // padding pages stay blank
                form.PageIndex = page;
                double bw = form.PointWidth, bh = form.PointHeight;
                double cw = half - 2 * margin, ch = SH - 2 * margin;
                var s = Math.Min(cw / bw, ch / bh);
                // pages sit against the fold, so the spread looks like a bound book
                var x0 = x == 0 ? half - margin - bw * s : half + margin;
                DrawPage(gfx, form, page, new XRect(x0, (SH - bh * s) / 2, bw * s, bh * s));
            }
            if (marks) gfx.DrawLine(new XPen(XColor.FromArgb(170, 170, 170), 0.4) { DashStyle = XDashStyle.Dash }, half, 0, half, 14);
        }
        for (var i = 0; i < n / 4; i++)
        {
            Side(n - 1 - 2 * i, 2 * i);
            Side(2 * i + 1, n - 2 - 2 * i);
        }
        return Pdf.Save(w, c.Out($"{Pdf.Stem(c.First)}_booklet.pdf"));
    }

    public static string SplitHalf(ToolContext c)
    {
        var vertical = c.Str("direction", "vertical") != "horizontal";
        using var src = Pdf.Open(c.First);
        using var w = new PdfDocument();
        for (var i = 0; i < src.PageCount; i++)
        {
            var page = src.Pages[i];
            var (W, H) = Pdf.DisplaySize(page);
            _ = W; _ = H;
            // halves in display fractions, mapped to user space so rotation is respected
            var halves = vertical
                ? new[] { (0.0, 0.0, 0.5, 1.0), (0.5, 0.0, 1.0, 1.0) }
                : new[] { (0.0, 0.0, 1.0, 0.5), (0.0, 0.5, 1.0, 1.0) };
            foreach (var (x0, y0, x1, y1) in halves)
            {
                var added = w.AddPage(page);
                var rect = Pdf.DisplayToUser(page, x0, y0, x1, y1);
                added.MediaBox = rect;
                added.CropBox = rect;
                added.Elements.Remove("/TrimBox");
                added.Elements.Remove("/BleedBox");
                added.Elements.Remove("/ArtBox");
            }
        }
        return Pdf.Save(w, c.Out($"{Pdf.Stem(c.First)}_halves.pdf"));
    }

    public static string Crop(ToolContext c)
    {
        const double mm = 72 / 25.4;
        var auto = c.Str("mode", "auto") == "auto";
        using var doc = Pdf.Open(c.First, PdfDocumentOpenMode.Modify);
        var targets = Pdf.FlatPages(c.Str("pages", "all"), doc.PageCount).ToHashSet();
        var bytes = auto ? File.ReadAllBytes(c.First) : null;
        for (var i = 0; i < doc.PageCount; i++)
        {
            if (!targets.Contains(i)) continue;
            var page = doc.Pages[i];
            PdfRectangle rect;
            if (auto)
            {
                var bb = Render.ContentBounds(bytes!, i);
                if (bb is null) continue;
                var (W, H) = Pdf.DisplaySize(page);
                const double pad = 6;
                var (fx0, fy0, fx1, fy1) = bb.Value;
                fx0 = Math.Max(0, fx0 - pad / W); fx1 = Math.Min(1, fx1 + pad / W);
                fy0 = Math.Max(0, fy0 - pad / H); fy1 = Math.Min(1, fy1 + pad / H);
                rect = Pdf.DisplayToUser(page, fx0, fy0, fx1, fy1);
            }
            else
            {
                var (W, H) = Pdf.DisplaySize(page);
                double t = c.Num("top", 0, 0) * mm, r = c.Num("right", 0, 0) * mm,
                    b = c.Num("bottom", 0, 0) * mm, l = c.Num("left", 0, 0) * mm;
                if (W - l - r < 20 || H - t - b < 20) throw new ToolException("Those margins would crop away the whole page.");
                rect = Pdf.DisplayToUser(page, l / W, t / H, 1 - r / W, 1 - b / H);
            }
            page.CropBox = rect;
            page.MediaBox = rect;
            page.Elements.Remove("/TrimBox");
            page.Elements.Remove("/BleedBox");
        }
        return Pdf.Save(doc, c.Out($"{Pdf.Stem(c.First)}_cropped.pdf"));
    }
}
