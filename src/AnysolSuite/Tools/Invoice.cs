using System.Globalization;
using System.Text.Json;
using PdfSharp.Drawing;
using PdfSharp.Pdf;

namespace AnysolSuite.Tools;

/// <summary>GST tax invoice as a PDF, from the details typed into the Invoice Generator page.
/// Totals are always recalculated here, so the PDF never trusts figures sent by the browser.</summary>
public static class Invoice
{
    public sealed record Party(string Name = "", string Address = "", string Gstin = "", string State = "");
    public sealed record Item(string Description = "", string Hsn = "", decimal Qty = 1, string Unit = "", decimal Rate = 0, decimal Gst = 18);
    public sealed record Data(
        Party? Seller = null, Party? Buyer = null, string Number = "", string Date = "", string Due = "",
        bool Interstate = false, Item[]? Items = null, string Notes = "", string Bank = "", string Title = "Tax Invoice");

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { MaxDepth = 8 };
    // The app runs with invariant globalization, so Indian digit grouping (12,34,567.00) is done by hand.
    private static readonly CultureInfo In = CultureInfo.InvariantCulture;

    public static string Run(ToolContext c)
    {
        Data d;
        try { d = JsonSerializer.Deserialize<Data>(c.Required("invoice", "the invoice details", 200_000), Json) ?? new(); }
        catch (JsonException) { throw new ToolException("The invoice details couldn't be read."); }
        var items = (d.Items ?? []).Where(i => !string.IsNullOrWhiteSpace(i.Description)).Take(200).ToArray();
        if (items.Length == 0) throw new ToolException("Add at least one item.");
        if (string.IsNullOrWhiteSpace(d.Seller?.Name)) throw new ToolException("Add your business name.");
        foreach (var i in items)
            if (i.Qty < 0 || i.Qty > 1_000_000_000 || i.Rate < 0 || i.Rate > 1_000_000_000_000m || i.Gst < 0 || i.Gst > 100)
                throw new ToolException("An item has an amount or rate that is out of range.");
        var path = c.Out($"invoice-{Safe(d.Number, "draft")}.pdf");
        using var doc = new PdfDocument();
        doc.Info.Title = $"{Clip(d.Title, 40)} {d.Number}".Trim();
        doc.Info.Author = Clip(d.Seller!.Name, 120);
        Draw(doc, d, items);
        return Pdf.Save(doc, path);
    }

    public static (decimal Taxable, decimal Tax, decimal Total) Totals(IEnumerable<Item> items)
    {
        decimal taxable = 0, tax = 0;
        foreach (var i in items)
        {
            var amt = Math.Round(i.Qty * i.Rate, 2, MidpointRounding.AwayFromZero);
            taxable += amt;
            tax += Math.Round(amt * i.Gst / 100, 2, MidpointRounding.AwayFromZero);
        }
        return (taxable, tax, taxable + tax);
    }

    private static string Day(string? s) =>
        DateOnly.TryParseExact(s, "yyyy-MM-dd", In, DateTimeStyles.None, out var dt) ? dt.ToString("dd-MM-yyyy", In) : Clip(s, 20);

    public static string Money(decimal v)
    {
        var s = Math.Abs(v).ToString("0.00", In);
        var whole = s[..^3];
        if (whole.Length > 3)
        {
            var head = whole[..^3];
            var parts = new List<string>();
            for (var i = head.Length; i > 0; i -= 2) parts.Insert(0, head[Math.Max(0, i - 2)..i]);
            whole = string.Join(",", parts) + "," + whole[^3..];
        }
        return (v < 0 ? "-" : "") + whole + s[^3..];
    }
    private static string Clip(string? s, int max) { s = (s ?? "").Replace("\r", "").Trim(); return s.Length > max ? s[..max] : s; }
    private static string Safe(string? s, string def)
    {
        var t = new string(Clip(s, 40).Select(ch => char.IsLetterOrDigit(ch) || ch is '-' or '_' ? ch : '-').ToArray()).Trim('-');
        return t.Length == 0 ? def : t;
    }

    private static void Draw(PdfDocument doc, Data d, Item[] items)
    {
        const double L = 40, R = 555, W = R - L;
        var page = doc.AddPage();
        page.Size = PdfSharp.PageSize.A4;
        var g = XGraphics.FromPdfPage(page);
        var h1 = new XFont("Sans", 18, XFontStyleEx.Bold);
        var b = new XFont("Sans", 9, XFontStyleEx.Bold);
        var f = new XFont("Sans", 9);
        var small = new XFont("Sans", 7.5);
        var ink = new XSolidBrush(XColor.FromArgb(20, 33, 46));
        var grey = new XSolidBrush(XColor.FromArgb(90, 100, 110));
        var brand = new XSolidBrush(XColor.FromArgb(13, 53, 130));
        var line = new XPen(XColor.FromArgb(210, 218, 226), 0.6);
        double y = 50;

        void Text(string s, XFont font, XBrush br, double x, double yy, XStringFormat? fmt = null, double w = 0)
        {
            if (fmt is null) g.DrawString(s, font, br, x, yy);
            else g.DrawString(s, font, br, new XRect(x, yy - font.Size, w, font.Size * 1.3), fmt);
        }
        // fits text into a width, cutting it with "…" if needed
        string Fit(string s, XFont font, double w)
        {
            if (g.MeasureString(s, font).Width <= w) return s;
            while (s.Length > 1 && g.MeasureString(s + "…", font).Width > w) s = s[..^1];
            return s + "…";
        }
        List<string> Wrap(string s, XFont font, double w, int maxLines)
        {
            var lines = new List<string>();
            foreach (var para in Clip(s, 600).Split('\n'))
            {
                var cur = "";
                foreach (var word in para.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                {
                    var next = cur.Length == 0 ? word : cur + " " + word;
                    if (g.MeasureString(next, font).Width > w && cur.Length > 0) { lines.Add(cur); cur = word; }
                    else cur = next;
                }
                lines.Add(cur);
            }
            return lines.Take(maxLines).Select(l => Fit(l, font, w)).ToList();
        }

        // ---- header
        var seller = d.Seller!;
        Text(Fit(Clip(seller.Name, 120), h1, W * 0.6), h1, brand, L, y);
        Text(Clip(d.Title, 40).ToUpperInvariant(), new XFont("Sans", 13, XFontStyleEx.Bold), ink, L, y, XStringFormats.TopRight, W);
        y += 14;
        foreach (var l in Wrap(seller.Address, f, W * 0.6, 4)) { Text(l, f, grey, L, y); y += 12; }
        if (seller.Gstin.Length > 0) { Text($"GSTIN: {Clip(seller.Gstin, 20).ToUpperInvariant()}", b, ink, L, y); y += 12; }
        if (seller.State.Length > 0) { Text($"State: {Clip(seller.State, 40)}", f, grey, L, y); y += 12; }
        double ry = 70;
        foreach (var (k, v) in new[] { ("Invoice no.", d.Number), ("Date", Day(d.Date)), ("Due date", Day(d.Due)) })
        {
            if (string.IsNullOrWhiteSpace(v)) continue;
            Text($"{k}: {Clip(v, 40)}", f, ink, L, ry, XStringFormats.TopRight, W); ry += 12;
        }
        y = Math.Max(y, ry) + 10;
        g.DrawLine(line, L, y, R, y);
        y += 16;

        // ---- bill to
        var buyer = d.Buyer ?? new Party();
        Text("BILL TO", small, grey, L, y); y += 12;
        Text(Fit(Clip(buyer.Name, 120), b, W), b, ink, L, y); y += 12;
        foreach (var l in Wrap(buyer.Address, f, W * 0.6, 4)) { Text(l, f, grey, L, y); y += 12; }
        if (buyer.Gstin.Length > 0) { Text($"GSTIN: {Clip(buyer.Gstin, 20).ToUpperInvariant()}", f, ink, L, y); y += 12; }
        var pos = buyer.State.Length > 0 ? buyer.State : seller.State;
        if (pos.Length > 0) { Text($"Place of supply: {Clip(pos, 40)}", f, ink, L, y); y += 12; }
        y += 10;

        // ---- items table
        double[] cx = [L, L + 22, L + 232, L + 282, L + 332, L + 402, L + 440];
        string[] heads = ["#", "Item", "HSN/SAC", "Qty", "Rate", "GST", "Amount"];
        void Header()
        {
            g.DrawRectangle(new XSolidBrush(XColor.FromArgb(232, 238, 249)), L, y - 11, W, 16);
            for (var k = 0; k < heads.Length; k++)
            {
                var right = k >= 3;
                var w = (k + 1 < cx.Length ? cx[k + 1] : R) - cx[k] - 4;
                Text(heads[k], b, ink, cx[k] + 2, y, right ? XStringFormats.TopRight : XStringFormats.TopLeft, w);
            }
            y += 16;
        }
        Header();
        var n = 0;
        foreach (var i in items)
        {
            if (y > 740)
            {
                g.Dispose();
                page = doc.AddPage(); page.Size = PdfSharp.PageSize.A4;
                g = XGraphics.FromPdfPage(page);
                y = 50; Header();
            }
            n++;
            var amt = Math.Round(i.Qty * i.Rate, 2, MidpointRounding.AwayFromZero);
            var desc = Wrap(i.Description, f, cx[2] - cx[1] - 6, 3);
            string[] cells = [n.ToString(In), "", Clip(i.Hsn, 10), $"{i.Qty.ToString("0.###", In)} {Clip(i.Unit, 6)}".Trim(), Money(i.Rate), $"{i.Gst.ToString("0.##", In)}%", Money(amt)];
            for (var k = 0; k < cells.Length; k++)
            {
                if (k == 1) continue;
                var w = (k + 1 < cx.Length ? cx[k + 1] : R) - cx[k] - 4;
                Text(Fit(cells[k], f, w), f, ink, cx[k] + 2, y, k >= 3 ? XStringFormats.TopRight : XStringFormats.TopLeft, w);
            }
            for (var l = 0; l < desc.Count; l++) Text(desc[l], f, ink, cx[1] + 2, y + l * 11);
            y += Math.Max(1, desc.Count) * 11 + 5;
            g.DrawLine(line, L, y - 9, R, y - 9);
        }

        // ---- totals
        var (taxable, tax, total) = Totals(items);
        var rounded = Math.Round(total, 0, MidpointRounding.AwayFromZero);
        if (y > 640) { g.Dispose(); page = doc.AddPage(); page.Size = PdfSharp.PageSize.A4; g = XGraphics.FromPdfPage(page); y = 60; }
        y += 6;
        var rows = new List<(string, string, bool)> { ("Taxable value", Money(taxable), false) };
        if (d.Interstate) rows.Add(("IGST", Money(tax), false));
        else
        {
            var half = Math.Round(tax / 2, 2, MidpointRounding.AwayFromZero);
            rows.Add(("CGST", Money(half), false));
            rows.Add(("SGST / UTGST", Money(tax - half), false));
        }
        if (rounded != total) rows.Add(("Round off", Money(rounded - total), false));
        rows.Add(("Total (Rs.)", Money(rounded), true));
        foreach (var (k, v, bold) in rows)
        {
            if (bold) { g.DrawRectangle(new XSolidBrush(XColor.FromArgb(232, 238, 249)), L + 300, y - 11, W - 300, 17); }
            Text(k, bold ? b : f, ink, L + 306, y);
            Text(v, bold ? b : f, ink, L + 300, y, XStringFormats.TopRight, W - 304);
            y += bold ? 18 : 13;
        }
        y += 4;
        foreach (var l in Wrap($"Amount in words: {Words(rounded)}", f, W, 3)) { Text(l, f, ink, L, y); y += 12; }
        y += 8;
        if (!string.IsNullOrWhiteSpace(d.Bank))
        {
            Text("BANK DETAILS", small, grey, L, y); y += 11;
            foreach (var l in Wrap(d.Bank, f, W * 0.6, 5)) { Text(l, f, ink, L, y); y += 12; }
            y += 6;
        }
        if (!string.IsNullOrWhiteSpace(d.Notes))
        {
            Text("NOTES", small, grey, L, y); y += 11;
            foreach (var l in Wrap(d.Notes, f, W, 6)) { Text(l, f, ink, L, y); y += 12; }
        }
        Text($"For {Fit(Clip(seller.Name, 120), b, 200)}", b, ink, L, 770, XStringFormats.TopRight, W);
        Text("Authorised signatory", small, grey, L, 800, XStringFormats.TopRight, W);
        Text("This is a computer-generated invoice.", small, grey, L, 800);
        g.Dispose();
    }

    /// <summary>Rupees and paise in words, Indian system (lakh, crore).</summary>
    public static string Words(decimal amount)
    {
        string[] ones = ["", "One", "Two", "Three", "Four", "Five", "Six", "Seven", "Eight", "Nine", "Ten", "Eleven", "Twelve",
            "Thirteen", "Fourteen", "Fifteen", "Sixteen", "Seventeen", "Eighteen", "Nineteen"];
        string[] tens = ["", "", "Twenty", "Thirty", "Forty", "Fifty", "Sixty", "Seventy", "Eighty", "Ninety"];
        static string Join(params string[] p) => string.Join(" ", p.Where(x => x.Length > 0));
        string Two(long n) => n < 20 ? ones[n] : Join(tens[n / 10], ones[n % 10]);
        string Three(long n) => Join(n >= 100 ? ones[n / 100] + " Hundred" : "", Two(n % 100));
        string Indian(long n)
        {
            if (n == 0) return "Zero";
            var parts = new List<string>();
            if (n >= 10_000_000) { parts.Add(Indian(n / 10_000_000) + " Crore"); n %= 10_000_000; }
            if (n >= 100_000) { parts.Add(Two(n / 100_000) + " Lakh"); n %= 100_000; }
            if (n >= 1000) { parts.Add(Two(n / 1000) + " Thousand"); n %= 1000; }
            if (n > 0) parts.Add(Three(n));
            return string.Join(" ", parts);
        }
        amount = Math.Abs(amount);
        var rupees = (long)Math.Floor(amount);
        var paise = (long)Math.Round((amount - rupees) * 100, MidpointRounding.AwayFromZero);
        return $"Rupees {Indian(rupees)}" + (paise > 0 ? $" and {Two(paise)} Paise" : "") + " Only";
    }
}
