using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using ClosedXML.Excel;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using SkiaSharp;
using Tabula;
using Tabula.Extractors;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;
using A = DocumentFormat.OpenXml.Drawing;
using DW = DocumentFormat.OpenXml.Drawing.Wordprocessing;
using P = DocumentFormat.OpenXml.Presentation;
using PIC = DocumentFormat.OpenXml.Drawing.Pictures;
using PigDocument = UglyToad.PdfPig.PdfDocument;
using W = DocumentFormat.OpenXml.Wordprocessing;

namespace AnysolSuite.Tools;

/// <summary>Conversions between PDF, images and Office formats.</summary>
public static partial class Converters
{
    private static PigDocument OpenPig(string path)
    {
        Pdf.Open(path).Dispose(); // friendly errors for encrypted / broken files
        try { return PigDocument.Open(path); }
        catch (Exception) { throw new ToolException($"'{Path.GetFileName(path)}' is not a readable PDF."); }
    }

    // ------------------------------------------------------------ PDF -> images / text

    public static string PdfToImage(ToolContext c)
    {
        var src = c.First;
        Pdf.Open(src).Dispose();
        var bytes = File.ReadAllBytes(src);
        Render.CheckPageLimit(bytes);
        var dpi = c.Int("dpi", 150, 36, 300);
        var png = c.Str("fmt", "jpg") == "png";
        var outputs = new List<string>();
        for (var i = 0; i < Render.PageCount(bytes); i++)
        {
            using var bmp = Render.Page(bytes, i, dpi);
            var path = c.Out($"{Pdf.Stem(src)}_page_{i + 1:000}.{(png ? "png" : "jpg")}");
            File.WriteAllBytes(path, png ? Render.Encode(bmp, SKEncodedImageFormat.Png, 100) : Render.Jpeg(bmp, 88));
            outputs.Add(path);
        }
        return Pdf.SingleOrZip(outputs, c.Out($"{Pdf.Stem(src)}_images.zip"));
    }

    public static string PdfToText(ToolContext c)
    {
        using var doc = OpenPig(c.First);
        var path = c.Out($"{Pdf.Stem(c.First)}.txt");
        using var w = new StreamWriter(path, false, new UTF8Encoding(false));
        foreach (var page in doc.GetPages())
        {
            w.Write($"----- Page {page.Number} -----\n");
            string text;
            try { text = ContentOrderTextExtractor.GetText(page); }
            catch (Exception) { text = page.Text; }
            w.Write(text.Trim() + "\n\n");
        }
        return path;
    }

    // ------------------------------------------------------------ images -> PDF

    private static readonly Dictionary<string, XSize> PageSizes = new()
    {
        ["a4"] = new(595.28, 841.89), ["letter"] = new(612, 792),
    };

    public static string ImageToPdf(ToolContext c)
    {
        if (c.Files.Count == 0) throw new ToolException("Add at least one image.");
        var margin = c.Str("margin", "none") switch { "small" => 18.0, "large" => 48.0, _ => 0.0 };
        var pageSize = c.Str("page_size", "fit");
        var orientation = c.Str("orientation", "auto");
        using var w = new PdfDocument();
        foreach (var f in c.Files)
        {
            using var img = Images.Load(f);
            double iw = img.Width, ih = img.Height, pw, ph;
            if (PageSizes.TryGetValue(pageSize, out var size))
            {
                (pw, ph) = (size.Width, size.Height);
                var landscape = orientation == "landscape" || (orientation == "auto" && iw > ih);
                if (landscape) (pw, ph) = (ph, pw);
            }
            else
            {
                // 'fit': the page is the image at 96 dpi plus margins
                (pw, ph) = (iw * 72 / 96 + 2 * margin, ih * 72 / 96 + 2 * margin);
            }
            var page = w.AddPage();
            page.Width = XUnit.FromPoint(pw);
            page.Height = XUnit.FromPoint(ph);
            double aw = pw - 2 * margin, ah = ph - 2 * margin, s = Math.Min(aw / iw, ah / ih);
            double dw = iw * s, dh = ih * s;
            using var gfx = XGraphics.FromPdfPage(page);
            using var x = XImage.FromStream(new MemoryStream(Render.Jpeg(img, 92)));
            gfx.DrawImage(x, (pw - dw) / 2, (ph - dh) / 2, dw, dh);
        }
        var name = c.Files.Count > 1 ? "images.pdf" : $"{Pdf.Stem(c.First)}.pdf";
        return Pdf.Save(w, c.Out(name));
    }

    // ------------------------------------------------------------ extract images

    public static string ExtractImages(ToolContext c)
    {
        var floor = c.Int("min_size", 50, 0);
        using var doc = OpenPig(c.First);
        var dir = c.Out("images");
        Directory.CreateDirectory(dir);
        var outputs = new List<string>();
        var seen = new HashSet<string>();
        foreach (var page in doc.GetPages())
        {
            IEnumerable<IPdfImage> images;
            try { images = page.GetImages().ToList(); }
            catch (Exception) { continue; }
            foreach (var img in images)
            {
                try
                {
                    if (img.WidthInSamples < floor || img.HeightInSamples < floor) continue;
                    var raw = img.RawMemory.ToArray();
                    if (!seen.Add(System.Convert.ToHexString(SHA256.HashData(raw)))) continue;
                    var baseName = Path.Combine(dir, $"page{page.Number:000}_{outputs.Count + 1:000}");
                    var filter = img.ImageDictionary.Data.TryGetValue("Filter", out var fv) ? fv.ToString() ?? "" : "";
                    if (filter.Contains("DCTDecode") && !filter.Contains("Flate"))
                    {
                        File.WriteAllBytes(baseName + ".jpg", raw);
                        outputs.Add(baseName + ".jpg");
                    }
                    else if (filter.Contains("JPXDecode"))
                    {
                        File.WriteAllBytes(baseName + ".jp2", raw);
                        outputs.Add(baseName + ".jp2");
                    }
                    else if (img.TryGetPng(out var pngBytes))
                    {
                        File.WriteAllBytes(baseName + ".png", pngBytes);
                        outputs.Add(baseName + ".png");
                    }
                }
                catch (Exception) { /* unsupported image types are skipped */ }
            }
        }
        if (outputs.Count == 0) throw new ToolException("No images were found in this PDF.");
        return Pdf.Zip(outputs, c.Out($"{Pdf.Stem(c.First)}_images.zip"));
    }

    // ------------------------------------------------------------ PDF -> Excel

    private static List<Table> FindTables(PigDocument doc, int pageNumber, bool allowStream)
    {
        PageArea area;
        try { area = ObjectExtractor.Extract(doc, pageNumber); }
        catch (Exception) { return []; }
        var tables = new SpreadsheetExtractionAlgorithm().Extract(area)
            .Where(t => t.RowCount > 0 && t.ColumnCount > 0).ToList();
        if (tables.Count == 0 && allowStream)
            tables = new BasicExtractionAlgorithm().Extract(area).Where(t => t.RowCount > 1 && t.ColumnCount > 1).ToList();
        return tables;
    }

    private static List<List<string>> Rows(Table t) =>
        t.Rows.Select(r => r.Select(cell => Regex.Replace(cell.GetText() ?? "", @"\s*\r?\n\s*", " ").Trim()).ToList())
            .Where(r => r.Any(v => v.Length > 0)).ToList();

    public static string PdfToExcel(ToolContext c)
    {
        using var doc = OpenPig(c.First);
        if (doc.NumberOfPages > Pdf.MaxRenderPages)
            throw new ToolException($"This PDF has more than {Pdf.MaxRenderPages} pages.");
        var single = c.Str("layout", "per_page") == "single";
        using var wb = new XLWorkbook();
        IXLWorksheet? one = single ? wb.AddWorksheet("Tables") : null;
        var found = 0;
        var nextRow = new Dictionary<IXLWorksheet, int>();
        for (var p = 1; p <= doc.NumberOfPages; p++)
        {
            var tables = FindTables(doc, p, allowStream: true);
            if (tables.Count == 0) continue;
            var ws = one ?? wb.AddWorksheet($"Page {p}");
            foreach (var t in tables)
            {
                var rows = Rows(t);
                if (rows.Count == 0) continue;
                found++;
                var r = nextRow.GetValueOrDefault(ws, 1);
                if (r > 1) r++; // blank row between tables
                if (one is not null)
                {
                    ws.Cell(r, 1).Value = $"Page {p}";
                    ws.Cell(r, 1).Style.Font.Bold = true;
                    r++;
                }
                foreach (var row in rows)
                {
                    for (var k = 0; k < row.Count; k++) SetCell(ws.Cell(r, k + 1), row[k]);
                    r++;
                }
                nextRow[ws] = r;
            }
        }
        if (found == 0) throw new ToolException("No tables were found in this PDF.");
        foreach (var ws in wb.Worksheets)
            foreach (var col in ws.ColumnsUsed())
            {
                var width = col.CellsUsed().Select(x => x.GetString().Length).DefaultIfEmpty(8).Max();
                col.Width = Math.Min(60, Math.Max(8, width + 2));
            }
        var path = c.Out($"{Pdf.Stem(c.First)}.xlsx");
        wb.SaveAs(path);
        return path;
    }

    private static void SetCell(IXLCell cell, string s)
    {
        if (s.Length == 0) return;
        var n = s.Replace(",", "");
        if (IntRx().IsMatch(n) && n.Length < 16) cell.Value = long.Parse(n, CultureInfo.InvariantCulture);
        else if (DecRx().IsMatch(n)) cell.Value = double.Parse(n, CultureInfo.InvariantCulture);
        else cell.Value = s;
    }

    [GeneratedRegex(@"^-?\d+$")]
    private static partial Regex IntRx();

    [GeneratedRegex(@"^-?\d*\.\d+$")]
    private static partial Regex DecRx();

    // ------------------------------------------------------------ PDF -> Word

    private abstract record Block(double Top);
    private sealed record TextBlock(double Top, string Text, double Size, bool Bold) : Block(Top);
    private sealed record TableBlock(double Top, List<List<string>> Rows) : Block(Top);
    private sealed record ImageBlock(double Top, double X0, double Y0, double X1, double Y1) : Block(Top);

    public static string PdfToWord(ToolContext c)
    {
        var src = c.First;
        using var doc = OpenPig(src);
        if (doc.NumberOfPages > Pdf.MaxRenderPages)
            throw new ToolException($"This PDF has more than {Pdf.MaxRenderPages} pages.");
        var bytes = File.ReadAllBytes(src);
        var sizes = new List<double>();
        for (var p = 1; p <= Math.Min(20, doc.NumberOfPages); p++)
            sizes.AddRange(doc.GetPage(p).Letters.Select(l => l.PointSize).Where(s => s > 0));
        sizes.Sort();
        var body = sizes.Count > 0 ? sizes[sizes.Count / 2] : 11;

        var path = c.Out($"{Pdf.Stem(src)}.docx");
        using var wd = WordprocessingDocument.Create(path, WordprocessingDocumentType.Document);
        var main = wd.AddMainDocumentPart();
        AddWordStyles(main);
        var bodyEl = new W.Body();
        main.Document = new W.Document(bodyEl);
        uint picId = 1;
        for (var p = 1; p <= doc.NumberOfPages; p++)
        {
            var page = doc.GetPage(p);
            if (p > 1) bodyEl.Append(new W.Paragraph(new W.Run(new W.Break { Type = W.BreakValues.Page })));
            SKBitmap? render = null;
            try
            {
                foreach (var block in PageBlocks(doc, page, body).OrderBy(b => b.Top))
                {
                    switch (block)
                    {
                        case TableBlock t:
                            bodyEl.Append(WordTable(t.Rows));
                            bodyEl.Append(new W.Paragraph());
                            break;
                        case ImageBlock im:
                            render ??= Render.Page(bytes, p - 1, 144);
                            var picture = CropPicture(render, page, im);
                            if (picture is null) break;
                            var widthIn = Math.Min(6.5, (im.X1 - im.X0) / 72);
                            if (widthIn > 0.3)
                                bodyEl.Append(WordPicture(main, picture.Value.Jpeg, widthIn,
                                    widthIn * picture.Value.H / picture.Value.W, picId++));
                            break;
                        case TextBlock tb:
                            bodyEl.Append(WordParagraph(tb, body));
                            break;
                    }
                }
            }
            finally { render?.Dispose(); }
        }
        bodyEl.Append(new W.SectionProperties(
            new W.PageSize { Width = 11906, Height = 16838 },
            new W.PageMargin { Top = 1152, Bottom = 1152, Left = 1152, Right = 1152, Header = 708, Footer = 708, Gutter = 0 }));
        main.Document.Save();
        return path;
    }

    private static IEnumerable<Block> PageBlocks(PigDocument doc, Page page, double body)
    {
        var blocks = new List<Block>();
        double H = page.Height;
        var tableBoxes = new List<(double X0, double Top, double X1, double Bottom)>();
        foreach (var t in FindTables(doc, page.Number, allowStream: false))
        {
            var rows = Rows(t);
            if (rows.Count == 0) continue;
            var cells = t.Cells.Where(x => x.BoundingBox.Width > 0).ToList();
            if (cells.Count == 0) continue;
            double x0 = cells.Min(x => x.BoundingBox.Left), x1 = cells.Max(x => x.BoundingBox.Right);
            double top = H - cells.Max(x => x.BoundingBox.Top), bottom = H - cells.Min(x => x.BoundingBox.Bottom);
            tableBoxes.Add((x0, top, x1, bottom));
            blocks.Add(new TableBlock(top, rows));
        }
        try
        {
            foreach (var im in page.GetImages())
            {
                var b = im.Bounds;
                double x0 = Math.Max(0, b.Left), x1 = Math.Min(page.Width, b.Right);
                double top = Math.Max(0, H - b.Top), bottom = Math.Min(H, H - b.Bottom);
                if (x1 - x0 > 20 && bottom - top > 20) blocks.Add(new ImageBlock(top, x0, top, x1, bottom));
            }
        }
        catch (Exception) { /* pages whose images can't be read keep their text */ }

        bool InTable(Word w)
        {
            double top = H - w.BoundingBox.Top, bottom = H - w.BoundingBox.Bottom;
            return tableBoxes.Any(b => b.X0 - 1 <= w.BoundingBox.Left && w.BoundingBox.Right <= b.X1 + 1 &&
                                       b.Top - 1 <= top && bottom <= b.Bottom + 1);
        }

        var words = page.GetWords().Where(w => !string.IsNullOrWhiteSpace(w.Text) && !InTable(w))
            .Select(w => (Word: w, Top: H - w.BoundingBox.Top, Bottom: H - w.BoundingBox.Bottom,
                Size: w.Letters.Count > 0 ? w.Letters.Average(l => l.PointSize) : body,
                Bold: w.Letters.Count > 0 && w.Letters.All(l => (l.FontName ?? "").Contains("bold", StringComparison.OrdinalIgnoreCase))))
            .OrderBy(w => Math.Round(w.Top)).ThenBy(w => w.Word.BoundingBox.Left).ToList();

        // words -> lines
        var lines = new List<(double Top, double Bottom, List<(Word Word, double Top, double Bottom, double Size, bool Bold)> Words)>();
        foreach (var wd in words)
        {
            if (lines.Count > 0 && Math.Abs(wd.Top - lines[^1].Top) < Math.Max(2, wd.Size * 0.4))
            {
                var ln = lines[^1];
                ln.Words.Add(wd);
                lines[^1] = (ln.Top, Math.Max(ln.Bottom, wd.Bottom), ln.Words);
            }
            else lines.Add((wd.Top, wd.Bottom, [wd]));
        }
        // lines -> paragraphs
        string? text = null;
        double pTop = 0, pBottom = 0, pSize = 0;
        var pBold = false;
        foreach (var ln in lines)
        {
            var t = string.Join(' ', ln.Words.OrderBy(w => w.Word.BoundingBox.Left).Select(w => w.Word.Text));
            var size = ln.Words.Average(w => w.Size);
            var bold = ln.Words.All(w => w.Bold);
            if (text is not null && Math.Abs(size - pSize) < 0.8 && bold == pBold && ln.Top - pBottom < size * 0.9)
            {
                text = (text.EndsWith('-') ? text[..^1] : text + " ") + t;
                pBottom = ln.Bottom;
            }
            else
            {
                if (text is not null) blocks.Add(new TextBlock(pTop, text, pSize, pBold));
                (text, pTop, pBottom, pSize, pBold) = (t, ln.Top, ln.Bottom, size, bold);
            }
        }
        if (text is not null) blocks.Add(new TextBlock(pTop, text, pSize, pBold));
        return blocks;
    }

    private static (byte[] Jpeg, int W, int H)? CropPicture(SKBitmap render, Page page, ImageBlock im)
    {
        double sx = render.Width / page.Width, sy = render.Height / page.Height;
        var rect = SKRectI.Create((int)(im.X0 * sx), (int)(im.Y0 * sy), (int)((im.X1 - im.X0) * sx), (int)((im.Y1 - im.Y0) * sy));
        rect.Intersect(SKRectI.Create(0, 0, render.Width, render.Height));
        if (rect.Width < 2 || rect.Height < 2) return null;
        using var sub = new SKBitmap();
        if (!render.ExtractSubset(sub, rect)) return null;
        return (Render.Jpeg(sub, 85), rect.Width, rect.Height);
    }

    private static W.Paragraph WordParagraph(TextBlock tb, double body)
    {
        if (tb.Size >= body * 1.6 || tb.Size >= body * 1.25)
        {
            var style = tb.Size >= body * 1.6 ? "Heading1" : "Heading2";
            return new W.Paragraph(new W.ParagraphProperties(new W.ParagraphStyleId { Val = style }),
                new W.Run(new W.Text(tb.Text) { Space = SpaceProcessingModeValues.Preserve }));
        }
        var half = Math.Clamp((int)Math.Round(tb.Size), 8, 14) * 2;
        var rp = new W.RunProperties();
        if (tb.Bold) rp.Append(new W.Bold());
        rp.Append(new W.FontSize { Val = half.ToString(CultureInfo.InvariantCulture) });
        return new W.Paragraph(new W.Run(rp, new W.Text(tb.Text) { Space = SpaceProcessingModeValues.Preserve }));
    }

    private static W.Table WordTable(List<List<string>> rows)
    {
        var cols = rows.Max(r => r.Count);
        var border = () => new W.TableBorders(
            new W.TopBorder { Val = W.BorderValues.Single, Size = 4 }, new W.BottomBorder { Val = W.BorderValues.Single, Size = 4 },
            new W.LeftBorder { Val = W.BorderValues.Single, Size = 4 }, new W.RightBorder { Val = W.BorderValues.Single, Size = 4 },
            new W.InsideHorizontalBorder { Val = W.BorderValues.Single, Size = 4 },
            new W.InsideVerticalBorder { Val = W.BorderValues.Single, Size = 4 });
        var table = new W.Table(new W.TableProperties(
            new W.TableStyle { Val = "TableGrid" }, new W.TableWidth { Type = W.TableWidthUnitValues.Pct, Width = "5000" }, border()));
        var grid = new W.TableGrid();
        for (var k = 0; k < cols; k++) grid.Append(new W.GridColumn { Width = (9600 / cols).ToString(CultureInfo.InvariantCulture) });
        table.Append(grid);
        foreach (var r in rows)
        {
            var tr = new W.TableRow();
            for (var k = 0; k < cols; k++)
                tr.Append(new W.TableCell(new W.Paragraph(new W.Run(new W.Text(k < r.Count ? r[k] : "") { Space = SpaceProcessingModeValues.Preserve }))));
            table.Append(tr);
        }
        return table;
    }

    private static W.Paragraph WordPicture(MainDocumentPart main, byte[] jpeg, double widthIn, double heightIn, uint id)
    {
        var part = main.AddImagePart(ImagePartType.Jpeg);
        using (var ms = new MemoryStream(jpeg)) part.FeedData(ms);
        var rel = main.GetIdOfPart(part);
        long cx = (long)(widthIn * 914400), cy = (long)(heightIn * 914400);
        var inline = new DW.Inline(
            new DW.Extent { Cx = cx, Cy = cy },
            new DW.EffectExtent { LeftEdge = 0, TopEdge = 0, RightEdge = 0, BottomEdge = 0 },
            new DW.DocProperties { Id = id, Name = $"Picture {id}" },
            new DW.NonVisualGraphicFrameDrawingProperties(new A.GraphicFrameLocks { NoChangeAspect = true }),
            new A.Graphic(new A.GraphicData(
                new PIC.Picture(
                    new PIC.NonVisualPictureProperties(
                        new PIC.NonVisualDrawingProperties { Id = 0, Name = $"image{id}.jpg" },
                        new PIC.NonVisualPictureDrawingProperties()),
                    new PIC.BlipFill(new A.Blip { Embed = rel }, new A.Stretch(new A.FillRectangle())),
                    new PIC.ShapeProperties(
                        new A.Transform2D(new A.Offset { X = 0, Y = 0 }, new A.Extents { Cx = cx, Cy = cy }),
                        new A.PresetGeometry(new A.AdjustValueList()) { Preset = A.ShapeTypeValues.Rectangle })))
            { Uri = "http://schemas.openxmlformats.org/drawingml/2006/picture" }))
        { DistanceFromTop = 0, DistanceFromBottom = 0, DistanceFromLeft = 0, DistanceFromRight = 0 };
        return new W.Paragraph(new W.Run(new W.Drawing(inline)));
    }

    private static void AddWordStyles(MainDocumentPart main)
    {
        var part = main.AddNewPart<StyleDefinitionsPart>();
        W.Style Heading(string id, string name, int halfPts) => new(
            new W.StyleName { Val = name }, new W.BasedOn { Val = "Normal" }, new W.NextParagraphStyle { Val = "Normal" },
            new W.PrimaryStyle(),
            new W.StyleParagraphProperties(new W.KeepNext(), new W.SpacingBetweenLines { Before = "240", After = "120" },
                new W.OutlineLevel { Val = id == "Heading1" ? 0 : 1 }),
            new W.StyleRunProperties(new W.Bold(), new W.Color { Val = "1F3864" }, new W.FontSize { Val = halfPts.ToString(CultureInfo.InvariantCulture) }))
        { Type = W.StyleValues.Paragraph, StyleId = id };
        part.Styles = new W.Styles(
            new W.DocDefaults(
                new W.RunPropertiesDefault(new W.RunPropertiesBaseStyle(
                    new W.RunFonts { Ascii = "Calibri", HighAnsi = "Calibri", ComplexScript = "Calibri" },
                    new W.FontSize { Val = "22" })),
                new W.ParagraphPropertiesDefault(new W.SpacingBetweenLines { After = "120", Line = "264", LineRule = W.LineSpacingRuleValues.Auto })),
            new W.Style(new W.StyleName { Val = "Normal" }, new W.PrimaryStyle()) { Type = W.StyleValues.Paragraph, StyleId = "Normal", Default = true },
            Heading("Heading1", "heading 1", 32),
            Heading("Heading2", "heading 2", 26),
            new W.Style(new W.StyleName { Val = "Table Grid" }, new W.BasedOn { Val = "TableNormal" },
                new W.StyleTableProperties(new W.TableBorders(
                    new W.TopBorder { Val = W.BorderValues.Single, Size = 4 }, new W.BottomBorder { Val = W.BorderValues.Single, Size = 4 },
                    new W.LeftBorder { Val = W.BorderValues.Single, Size = 4 }, new W.RightBorder { Val = W.BorderValues.Single, Size = 4 },
                    new W.InsideHorizontalBorder { Val = W.BorderValues.Single, Size = 4 },
                    new W.InsideVerticalBorder { Val = W.BorderValues.Single, Size = 4 })))
            { Type = W.StyleValues.Table, StyleId = "TableGrid" });
        part.Styles.Save();
    }

    // ------------------------------------------------------------ PDF -> PowerPoint

    public static string PdfToPpt(ToolContext c)
    {
        var src = c.First;
        Pdf.Open(src).Dispose();
        var bytes = File.ReadAllBytes(src);
        Render.CheckPageLimit(bytes);
        var n = Render.PageCount(bytes);
        var (w, h) = Render.PageSize(bytes, 0);
        var path = c.Out($"{Pdf.Stem(src)}.pptx");
        using (var template = typeof(Converters).Assembly.GetManifestResourceStream(
                   typeof(Converters).Assembly.GetManifestResourceNames().First(r => r.EndsWith("blank.pptx", StringComparison.Ordinal)))!)
        using (var fs = File.Create(path))
            template.CopyTo(fs);
        using var prs = PresentationDocument.Open(path, true);
        var pp = prs.PresentationPart!;
        var pres = pp.Presentation;
        long emu(double pt) => (long)(pt * 12700);
        pres.SlideSize = new P.SlideSize { Cx = (int)emu(w), Cy = (int)emu(h) };
        pres.NotesSize ??= new P.NotesSize { Cx = 6858000, Cy = 9144000 };
        var layout = pp.SlideMasterParts.First().SlideLayoutParts
            .FirstOrDefault(l => l.SlideLayout.CommonSlideData?.Name?.Value == "Blank")
            ?? pp.SlideMasterParts.First().SlideLayoutParts.First();
        pres.SlideIdList ??= new P.SlideIdList();
        uint nextId = 256;
        for (var i = 0; i < n; i++)
        {
            var (pw, ph) = Render.PageSize(bytes, i);
            byte[] jpeg;
            using (var bmp = Render.Page(bytes, i, 144)) jpeg = Render.Jpeg(bmp, 88);
            var slidePart = pp.AddNewPart<SlidePart>();
            slidePart.AddPart(layout);
            var img = slidePart.AddImagePart(ImagePartType.Jpeg);
            using (var ms = new MemoryStream(jpeg)) img.FeedData(ms);
            var rel = slidePart.GetIdOfPart(img);
            var s = Math.Min(w / pw, h / ph);
            double dw = pw * s, dh = ph * s;
            slidePart.Slide = new P.Slide(new P.CommonSlideData(new P.ShapeTree(
                new P.NonVisualGroupShapeProperties(
                    new P.NonVisualDrawingProperties { Id = 1, Name = "" },
                    new P.NonVisualGroupShapeDrawingProperties(), new P.ApplicationNonVisualDrawingProperties()),
                new P.GroupShapeProperties(new A.TransformGroup()),
                new P.Picture(
                    new P.NonVisualPictureProperties(
                        new P.NonVisualDrawingProperties { Id = 2, Name = $"Page {i + 1}" },
                        new P.NonVisualPictureDrawingProperties(new A.PictureLocks { NoChangeAspect = true }),
                        new P.ApplicationNonVisualDrawingProperties()),
                    new P.BlipFill(new A.Blip { Embed = rel }, new A.Stretch(new A.FillRectangle())),
                    new P.ShapeProperties(
                        new A.Transform2D(new A.Offset { X = emu((w - dw) / 2), Y = emu((h - dh) / 2) },
                            new A.Extents { Cx = emu(dw), Cy = emu(dh) }),
                        new A.PresetGeometry(new A.AdjustValueList()) { Preset = A.ShapeTypeValues.Rectangle })))),
                new P.ColorMapOverride(new A.MasterColorMapping()));
            slidePart.Slide.Save();
            pres.SlideIdList.Append(new P.SlideId { Id = nextId++, RelationshipId = pp.GetIdOfPart(slidePart) });
        }
        pres.Save();
        return path;
    }

    // ------------------------------------------------------------ make it look scanned

    public static string LookScanned(ToolContext c)
    {
        var src = c.First;
        Pdf.Open(src).Dispose();
        var bytes = File.ReadAllBytes(src);
        Render.CheckPageLimit(bytes);
        var color = c.Str("color", "gray");
        var dpi = c.Int("dpi", 150, 100, 300);
        var scale = dpi / 72.0;
        var tiltMax = c.Str("tilt", "slight") switch { "none" => 0.0, "more" => 2.0, _ => 0.8 };
        var noise = c.Str("noise", "medium") switch { "none" => 0, "low" => 8, "high" => 28, _ => 16 };
        var blurR = c.Str("blur", "slight") switch { "none" => 0.0, "more" => 1.2, _ => 0.6 };
        var paper = c.Str("paper", "off-white") switch
        {
            "white" => new SKColor(255, 255, 255),
            "yellowed" => new SKColor(240, 230, 205),
            _ => new SKColor(246, 243, 234),
        };
        var border = c.Str("border", "yes") == "yes";
        var rng = new Random();
        using var w = new PdfDocument();
        for (var i = 0; i < Render.PageCount(bytes); i++)
        {
            var (pw, ph) = Render.PageSize(bytes, i);
            using var page = Render.Page(bytes, i, dpi, annotations: true, gray: color is "gray" or "bw");
            using var img = Scanned(page, rng, scale, tiltMax, noise, blurR, paper, border, color);
            byte[] data = color == "bw"
                ? Render.Encode(img, SKEncodedImageFormat.Png, 100)
                : Render.Encode(img, SKEncodedImageFormat.Jpeg, 72);
            Optimize.AddImagePage(w, data, pw, ph);
        }
        w.Info.Title = $"Scan {DateTime.Today:yyyy-MM-dd}";
        w.Info.Creator = "Scanner";
        return Pdf.Save(w, c.Out($"{Pdf.Stem(src)}_scanned.pdf"));
    }

    private static SKBitmap Scanned(SKBitmap page, Random rng, double scale, double tiltMax, int noise, double blurR,
        SKColor paper, bool border, string color)
    {
        int W = page.Width, H = page.Height;
        var info = new SKImageInfo(W, H, SKColorType.Rgba8888, SKAlphaType.Premul);
        var bmp = new SKBitmap(info);
        using (var cv = new SKCanvas(bmp))
        {
            cv.Clear(paper);
            // slight shift and tilt, as if the sheet lay crooked on the glass
            var angle = tiltMax > 0 ? (rng.NextDouble() * 2 - 1) * tiltMax : 0;
            var dx = rng.Next(-W / 120, W / 120 + 1);
            var dy = rng.Next(-H / 120, H / 120 + 1);
            cv.Save();
            cv.Translate(dx, dy);
            cv.RotateDegrees((float)-angle, W / 2f, H / 2f);
            using (var img = SKImage.FromBitmap(page))
            using (var p = new SKPaint())
            {
                if (blurR > 0) p.ImageFilter = SKImageFilter.CreateBlur((float)(blurR * scale / 2), (float)(blurR * scale / 2));
                cv.DrawImage(img, 0, 0, new SKSamplingOptions(SKCubicResampler.Mitchell), p);
            }
            cv.Restore();
            // paper tone: multiply white areas towards the paper colour
            using (var p = new SKPaint { Color = paper, BlendMode = SKBlendMode.Multiply })
                cv.DrawRect(0, 0, W, H, p);
            // uneven lighting: a soft gradient across the page
            var dir = rng.Next(4);
            var (start, end) = dir switch
            {
                0 => (new SKPoint(0, 0), new SKPoint(0, H)),
                1 => (new SKPoint(0, 0), new SKPoint(W, 0)),
                2 => (new SKPoint(0, H), new SKPoint(0, 0)),
                _ => (new SKPoint(W, 0), new SKPoint(0, 0)),
            };
            var dark = (byte)(255 - 255 / 14);
            using (var shader = SKShader.CreateLinearGradient(start, end,
                       [SKColors.White, new SKColor(dark, dark, dark)], SKShaderTileMode.Clamp))
            using (var p = new SKPaint { Shader = shader, BlendMode = SKBlendMode.Multiply })
                cv.DrawRect(0, 0, W, H, p);
            if (border)
            {
                // dark scanner-lid shadow along one edge
                var width = Math.Max(2, (int)((0.004 + rng.NextDouble() * 0.008) * W));
                var rect = rng.Next(3) switch
                {
                    0 => SKRect.Create(-width, 0, width * 2, H),
                    1 => SKRect.Create(W - width, 0, width * 2, H),
                    _ => SKRect.Create(0, -width, W, width * 2),
                };
                using var p = new SKPaint
                {
                    Color = new SKColor(70, 70, 70), BlendMode = SKBlendMode.Multiply,
                    MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, width / 2f + 1),
                };
                cv.DrawRect(rect, p);
            }
        }
        // grain, dust and a touch of contrast, on the pixels directly
        var px = bmp.GetPixelSpan();
        unsafe
        {
            fixed (byte* basePtr = px)
            {
                var gray = color is "gray" or "bw";
                for (var k = 0; k < W * H; k++)
                {
                    var o = basePtr + k * 4;
                    var n = noise > 0 ? Gauss(rng) * noise : 0;
                    for (var ch = 0; ch < 3; ch++)
                    {
                        var v = gray ? o[0] : o[ch];
                        var x = (v - 128) * 1.08 + 128 + n;
                        o[ch] = (byte)Math.Clamp((int)x, 0, 255);
                    }
                }
            }
        }
        using (var cv = new SKCanvas(bmp))
        {
            if (noise > 0)
                for (var k = rng.Next(3, 13); k > 0; k--)
                {
                    var g = (byte)rng.Next(60, 141);
                    using var p = new SKPaint { Color = new SKColor(g, g, g), IsAntialias = true };
                    cv.DrawCircle(rng.Next(W), rng.Next(H), (float)((0.5 + rng.NextDouble() * 1.1) * scale), p);
                }
        }
        if (color == "color") return bmp;
        var outBmp = new SKBitmap(new SKImageInfo(W, H, SKColorType.Gray8, SKAlphaType.Opaque));
        var src = bmp.GetPixelSpan();
        var dst = outBmp.GetPixelSpan();
        for (var k = 0; k < W * H; k++)
        {
            var lum = (src[k * 4] * 299 + src[k * 4 + 1] * 587 + src[k * 4 + 2] * 114) / 1000;
            dst[k] = color == "bw" ? (byte)(lum > 150 ? 255 : 0) : (byte)lum;
        }
        bmp.Dispose();
        return outBmp;
    }

    private static double Gauss(Random rng)
    {
        // Box-Muller
        var u1 = 1.0 - rng.NextDouble();
        var u2 = rng.NextDouble();
        return Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2 * Math.PI * u2);
    }
}
