using PdfSharp.Drawing;
using PdfSharp.Pdf;

namespace AnysolSuite.Tools;

/// <summary>Plain text to a paginated PDF: word wrap, page numbers, optional line numbers.</summary>
public static class TextPdf
{
    public static string Run(ToolContext c)
    {
        var text = c.Required("text", "some text", 2_000_000).Replace("\r\n", "\n").Replace('\r', '\n').Replace("\t", "    ");
        var mono = c.Str("font", "sans") == "mono";
        var family = mono ? "Mono" : c.Str("font") == "serif" ? "Serif" : "Sans";
        var size = c.Num("font_size", 11, 6, 32);
        var page = Organize.Sizes.GetValueOrDefault(c.Str("size", "a4"), Organize.Sizes["a4"]);
        if (c.Str("orientation", "portrait") == "landscape") page = new XSize(page.Height, page.Width);
        var numbers = c.Str("line_numbers", "no") == "yes";
        var title = c.Str("title").Trim();
        const double M = 54;
        var font = new XFont(family, size);
        var small = new XFont("Sans", 8);
        var bold = new XFont("Sans", 15, XFontStyleEx.Bold);
        var gutter = numbers ? 34 : 0;
        var width = page.Width - 2 * M - gutter;
        var lineH = size * 1.4;

        using var doc = new PdfDocument();
        if (title.Length > 0) doc.Info.Title = title.Length > 120 ? title[..120] : title;
        PdfPage? pg = null;
        XGraphics? gfx = null;
        double y = 0;
        var pageNo = 0;
        void NewPage()
        {
            gfx?.Dispose();
            pg = doc.AddPage();
            pg.Width = XUnit.FromPoint(page.Width);
            pg.Height = XUnit.FromPoint(page.Height);
            gfx = XGraphics.FromPdfPage(pg);
            pageNo++;
            y = M;
            if (pageNo == 1 && title.Length > 0) { gfx.DrawString(title, bold, XBrushes.Black, M, y + 15); y += 34; }
            gfx.DrawString(pageNo.ToString(System.Globalization.CultureInfo.InvariantCulture), small, XBrushes.Gray,
                new XRect(0, page.Height - M / 2 - 8, page.Width, 10), XStringFormats.TopCenter);
        }
        NewPage();
        var src = text.Split('\n');
        if (src.Length > 100_000) throw new ToolException("That's more than 100,000 lines. Split the text into smaller parts.");
        for (var li = 0; li < src.Length; li++)
        {
            var wrapped = Wrap(gfx!, src[li], font, width);
            for (var k = 0; k < wrapped.Count; k++)
            {
                if (y + lineH > page.Height - M) NewPage();
                if (numbers && k == 0)
                    gfx!.DrawString((li + 1).ToString(System.Globalization.CultureInfo.InvariantCulture), small, XBrushes.Gray,
                        new XRect(M, y + lineH * 0.15, gutter - 8, lineH), XStringFormats.TopRight);
                if (wrapped[k].Length > 0) gfx!.DrawString(wrapped[k], font, XBrushes.Black, M + gutter, y + size);
                y += lineH;
            }
            if (doc.PageCount > 2000) throw new ToolException("That would make more than 2,000 pages.");
        }
        gfx?.Dispose();
        var name = Safe(title) ?? "text";
        return Pdf.Save(doc, c.Out($"{name}.pdf"));
    }

    private static string? Safe(string t)
    {
        var s = new string(t.Take(60).Select(ch => char.IsLetterOrDigit(ch) || ch is '-' or '_' or ' ' ? ch : '_').ToArray()).Trim();
        return s.Length == 0 ? null : s;
    }

    /// <summary>Word wrap; a word wider than the line is broken by characters.</summary>
    public static List<string> Wrap(XGraphics g, string line, XFont f, double width)
    {
        var res = new List<string>();
        if (line.Length == 0 || g.MeasureString(line, f).Width <= width) { res.Add(line); return res; }
        var cur = "";
        foreach (var word in System.Text.RegularExpressions.Regex.Split(line, @"(?<= )"))
        {
            if (g.MeasureString(cur + word, f).Width <= width) { cur += word; continue; }
            if (cur.Length > 0) { res.Add(cur.TrimEnd()); cur = ""; }
            var w = word;
            while (g.MeasureString(w, f).Width > width && w.Length > 1)
            {
                int lo = 1, hi = w.Length - 1; // longest prefix that fits, by binary search
                while (lo < hi) { var mid = (lo + hi + 1) / 2; if (g.MeasureString(w[..mid], f).Width <= width) lo = mid; else hi = mid - 1; }
                var cut = lo;
                res.Add(w[..cut]);
                w = w[cut..];
            }
            cur = w;
        }
        if (cur.Length > 0) res.Add(cur.TrimEnd());
        return res;
    }
}
