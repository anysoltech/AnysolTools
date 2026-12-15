using System.Globalization;
using System.IO.Compression;
using System.Text;
using ClosedXML.Excel;
using Markdig;

namespace AnysolSuite.Tools;

/// <summary>Archives, spreadsheets and documents.</summary>
public static class FileTools
{
    public static string Zip(ToolContext c)
    {
        var level = c.Str("level", "optimal") switch
        {
            "fastest" => CompressionLevel.Fastest, "store" => CompressionLevel.NoCompression, "smallest" => CompressionLevel.SmallestSize,
            _ => CompressionLevel.Optimal,
        };
        var name = string.Concat(c.Str("name", "archive").Trim().Split(Path.GetInvalidFileNameChars()));
        if (name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) name = name[..^4];
        if (name.Length == 0) name = "archive";
        if (name.Length > 80) name = name[..80];
        var path = c.Out(name + ".zip");
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var f in c.Files)
        {
            var entry = Path.GetFileName(f);
            for (var k = 2; !used.Add(entry); k++)
                entry = $"{Path.GetFileNameWithoutExtension(f)} ({k}){Path.GetExtension(f)}";
            zip.CreateEntryFromFile(f, entry, level);
        }
        return path;
    }

    public static string ListZip(ToolContext c)
    {
        using var zip = OpenZip(c.First);
        var sb = new StringBuilder();
        long total = 0, packed = 0;
        foreach (var e in zip.Entries.OrderBy(e => e.FullName, StringComparer.OrdinalIgnoreCase))
        {
            if (e.FullName.EndsWith('/')) continue;
            total += e.Length;
            packed += e.CompressedLength;
            sb.AppendLine($"{e.Length,14:N0}  {e.LastWriteTime:yyyy-MM-dd HH:mm}  {e.FullName}");
        }
        var count = zip.Entries.Count(e => !e.FullName.EndsWith('/'));
        sb.Insert(0, $"{count:N0} files, {total:N0} bytes uncompressed ({(total > 0 ? 100 - packed * 100 / total : 0)}% saved)\n\n");
        return c.WriteText("zip_contents.txt", sb.ToString());
    }

    /// <summary>Takes the files out of a ZIP and hands back a cleaned archive or the single file inside.</summary>
    public static string Unzip(ToolContext c)
    {
        using var zip = OpenZip(c.First);
        var files = zip.Entries.Where(e => !e.FullName.EndsWith('/')).ToList();
        if (files.Count == 0) throw new ToolException("This ZIP is empty.");
        if (files.Sum(e => e.Length) > 500L * 1024 * 1024 || files.Count > 2000)
            throw new ToolException("This ZIP expands to more than 500 MB or 2,000 files, which is over the limit here.");
        var outDir = Path.Combine(c.OutDir, "unzipped");
        Directory.CreateDirectory(outDir);
        var root = Path.GetFullPath(outDir) + Path.DirectorySeparatorChar;
        var written = new List<string>();
        var left = 500L * 1024 * 1024;
        foreach (var e in files)
        {
            var dest = Path.GetFullPath(Path.Combine(outDir, e.FullName.Replace('\\', '/')));
            if (!dest.StartsWith(root, StringComparison.Ordinal)) continue; // skip entries that try to escape the folder
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            // Copy with a hard cap: the sizes a ZIP declares can lie, so count what actually comes out.
            using (var src = e.Open())
            using (var fs = File.Create(dest))
            {
                var buf = new byte[81920];
                int n;
                while ((n = src.Read(buf, 0, buf.Length)) > 0)
                {
                    left -= n;
                    if (left < 0) throw new ToolException("This ZIP expands to more than 500 MB, which is over the limit here.");
                    fs.Write(buf, 0, n);
                }
            }
            written.Add(dest);
        }
        if (written.Count == 1)
        {
            var single = c.Out(Path.GetFileName(written[0]));
            File.Move(written[0], single);
            return single;
        }
        // Several files: browsers download one file at a time, so they come back as a fresh, flattened-safe ZIP.
        var path = c.Out($"{Pdf.Stem(c.First)}_extracted.zip");
        ZipFile.CreateFromDirectory(outDir, path, CompressionLevel.Fastest, includeBaseDirectory: false);
        return path;
    }

    /// <summary>Refuses Office files (which are ZIPs) that would expand to an unreasonable size when opened.</summary>
    public static void CheckExpandedSize(string path, long max)
    {
        ZipArchive zip;
        try { zip = ZipFile.OpenRead(path); }
        catch (Exception ex) when (ex is InvalidDataException or IOException) { return; } // the reader reports it
        using var _ = zip;
        long total = 0;
        foreach (var e in zip.Entries)
        {
            total += e.Length;
            if (total > max || zip.Entries.Count > 20_000 || (e.CompressedLength > 0 && e.Length / e.CompressedLength > 1000))
                throw new ToolException($"'{Path.GetFileName(path)}' expands to too much data to process here.");
        }
    }

    private static ZipArchive OpenZip(string path)
    {
        try { return ZipFile.OpenRead(path); }
        catch (Exception ex) when (ex is InvalidDataException or IOException)
        {
            throw new ToolException($"'{Path.GetFileName(path)}' is not a readable ZIP file (password-protected ZIPs aren't supported).");
        }
    }

    public static string CsvToExcel(ToolContext c)
    {
        using var wb = new XLWorkbook();
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var f in c.Files)
        {
            var text = ReadText(f);
            var rows = DevTools.ParseCsv(text, Path.GetExtension(f).Equals(".tsv", StringComparison.OrdinalIgnoreCase) ? '\t' : null);
            var sheetName = SheetName(Pdf.Stem(f), used);
            var ws = wb.Worksheets.Add(sheetName);
            for (var r = 0; r < rows.Count && r < 1_048_576; r++)
                for (var col = 0; col < rows[r].Count && col < 16_384; col++)
                {
                    var v = rows[r][col];
                    var cell = ws.Cell(r + 1, col + 1);
                    if (v.Length > 0 && v.Length < 16 && !(v.Length > 1 && v[0] == '0' && v[1] != '.')
                        && double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) && double.IsFinite(d))
                        cell.Value = d;
                    else cell.Value = v.Length > 32_000 ? v[..32_000] : v;
                }
            if (rows.Count > 0 && c.Str("header", "yes") == "yes")
            {
                var head = ws.Row(1);
                head.Style.Font.Bold = true;
                head.Style.Fill.BackgroundColor = XLColor.FromHtml("#E8EEF9");
                ws.SheetView.FreezeRows(1);
                ws.Range(1, 1, Math.Max(1, rows.Count), Math.Max(1, rows.Max(r => r.Count))).SetAutoFilter();
            }
            ws.Columns().AdjustToContents(1, Math.Min(rows.Count, 500), 6, 60);
        }
        var path = c.Out(c.Files.Count == 1 ? $"{Pdf.Stem(c.First)}.xlsx" : "converted.xlsx");
        wb.SaveAs(path);
        return path;
    }

    private static string SheetName(string s, HashSet<string> used)
    {
        var name = string.Concat(s.Where(ch => !"[]:*?/\\".Contains(ch)));
        if (name.Length == 0) name = "Sheet";
        if (name.Length > 28) name = name[..28];
        var n = name;
        for (var k = 2; !used.Add(n); k++) n = $"{name} {k}";
        return n;
    }

    private static string ReadText(string path)
    {
        var bytes = File.ReadAllBytes(path);
        try { return new UTF8Encoding(false, true).GetString(bytes); }
        catch (DecoderFallbackException) { return Encoding.Latin1.GetString(bytes); }
    }

    public static string ExcelToCsv(ToolContext c)
    {
        CheckExpandedSize(c.First, 400L * 1024 * 1024);
        XLWorkbook wb;
        try { wb = new XLWorkbook(c.First); }
        catch (Exception) { throw new ToolException($"'{Path.GetFileName(c.First)}' is not a readable Excel workbook."); }
        using (wb)
        {
            var d = c.Str("delimiter", "comma") switch { "semicolon" => ';', "tab" => '\t', _ => ',' };
            var outputs = new List<string>();
            foreach (var ws in wb.Worksheets)
            {
                var range = ws.RangeUsed();
                var sb = new StringBuilder();
                if (range is not null)
                    foreach (var row in range.Rows())
                        sb.AppendLine(string.Join(d, row.Cells().Select(cell => DevTools.CsvCell(cell.GetFormattedString(), d))));
                var path = c.Out($"{Pdf.Stem(c.First)}_{string.Concat(ws.Name.Split(Path.GetInvalidFileNameChars()))}.{(d == '\t' ? "tsv" : "csv")}");
                File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true)); // BOM so Excel reopens it as UTF-8
                outputs.Add(path);
            }
            if (outputs.Count == 0) throw new ToolException("This workbook has no sheets.");
            return Pdf.SingleOrZip(outputs, c.Out($"{Pdf.Stem(c.First)}_csv.zip"));
        }
    }

    private const string HtmlShell = """
        <!DOCTYPE html>
        <html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">
        <title>{0}</title>
        <style>
        body{{font:16px/1.65 system-ui,-apple-system,"Segoe UI",Roboto,sans-serif;max-width:780px;margin:40px auto;padding:0 20px;color:#1d2733}}
        h1,h2,h3{{line-height:1.25}} a{{color:#0d3582}} img{{max-width:100%}}
        pre{{background:#f4f6f9;padding:14px;border-radius:8px;overflow:auto}} code{{font-family:Consolas,Menlo,monospace;font-size:.92em}}
        :not(pre)>code{{background:#f4f6f9;padding:2px 5px;border-radius:4px}}
        table{{border-collapse:collapse}} th,td{{border:1px solid #d7dde5;padding:6px 10px}} th{{background:#f4f6f9}}
        blockquote{{margin:0;padding-left:16px;border-left:4px solid #d7dde5;color:#55606e}}
        </style></head><body>
        {1}
        </body></html>
        """;

    public static string MarkdownToHtml(ToolContext c)
    {
        var md = c.Files.Count > 0 ? ReadText(c.First) : c.Required("text", "some Markdown");
        var pipeline = new MarkdownPipelineBuilder().UseAdvancedExtensions().DisableHtml().Build();
        var body = Markdown.ToHtml(md, pipeline);
        var title = md.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.StartsWith("# "))?[2..].Trim() ?? "Document";
        var html = string.Format(CultureInfo.InvariantCulture, HtmlShell, System.Net.WebUtility.HtmlEncode(title), body);
        var stem = c.Files.Count > 0 ? Pdf.Stem(c.First) : "document";
        return c.WriteText($"{stem}.html", html);
    }
}
