using System.Globalization;
using System.IO.Compression;
using System.Text;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.Advanced;
using PdfSharp.Pdf.IO;
using SkiaSharp;

namespace AnysolSuite.Tools;

/// <summary>Compress, grayscale, flatten, repair and OCR.</summary>
public static class Optimize
{
    private static PdfItem? Resolve(PdfItem? item) => item is PdfReference r ? r.Value : item;

    private static string NameOf(PdfItem? item) => Resolve(item) is PdfName n ? n.Value : "";

    private static IEnumerable<PdfDictionary> AllDicts(PdfDocument doc, string subtype) =>
        doc.Internals.GetAllObjects().OfType<PdfDictionary>()
            .Where(d => d.Stream is not null && NameOf(d.Elements["/Subtype"]) == subtype);

    // ------------------------------------------------------------ image samples

    /// <summary>Decodes an 8-bit Gray/RGB image XObject to a bitmap, or null when it isn't safe to touch.</summary>
    private static SKBitmap? DecodeImage(PdfDictionary img, out bool wasJpeg)
    {
        wasJpeg = false;
        var e = img.Elements;
        if (e.GetBoolean("/ImageMask") || e.ContainsKey("/SMask") || e.ContainsKey("/Mask") || e.ContainsKey("/Decode"))
            return null;
        if (e.GetInteger("/BitsPerComponent") != 8) return null;
        int w = e.GetInteger("/Width"), h = e.GetInteger("/Height");
        if (w <= 0 || h <= 0 || (long)w * h > 60_000_000) return null;
        var cs = ColorComponents(e["/ColorSpace"]);
        if (cs is not (1 or 3)) return null;
        var filter = Resolve(e["/Filter"]);
        var filters = filter switch
        {
            PdfName n => [n.Value],
            PdfArray a => a.Elements.Select(NameOf).ToList(),
            _ => new List<string>(),
        };
        try
        {
            if (filters is ["/DCTDecode"])
            {
                wasJpeg = true;
                return Images.Decode(img.Stream.Value, 60_000_000);
            }
            string[] lossless = ["/FlateDecode", "/ASCII85Decode", "/ASCIIHexDecode", "/LZWDecode", "/RunLengthDecode"];
            if (filters.All(f => lossless.Contains(f)))
            {
                var raw = filters.Count == 0 ? img.Stream.Value : img.Stream.UnfilteredValue;
                // still encoded (unknown filter or predictor PDFsharp didn't undo): leave the image alone
                if (raw.Length != (long)w * h * cs) return null;
                var bmp = new SKBitmap(new SKImageInfo(w, h, cs == 1 ? SKColorType.Gray8 : SKColorType.Rgba8888, SKAlphaType.Opaque));
                var px = new byte[cs == 1 ? w * h : w * h * 4];
                if (cs == 1) Buffer.BlockCopy(raw, 0, px, 0, w * h);
                else
                    for (int i = 0, j = 0; i < w * h; i++, j += 3)
                    {
                        px[i * 4] = raw[j];
                        px[i * 4 + 1] = raw[j + 1];
                        px[i * 4 + 2] = raw[j + 2];
                        px[i * 4 + 3] = 255;
                    }
                System.Runtime.InteropServices.Marshal.Copy(px, 0, bmp.GetPixels(), px.Length);
                return bmp;
            }
        }
        catch (Exception) { return null; }
        return null;
    }

    /// <summary>Number of colour components of a colour space (1 gray, 3 RGB, 4 CMYK), or 0 for anything else.</summary>
    private static int ColorComponents(PdfItem? cs)
    {
        switch (Resolve(cs))
        {
            case PdfName n:
                return n.Value switch { "/DeviceGray" or "/CalGray" => 1, "/DeviceRGB" or "/CalRGB" => 3, "/DeviceCMYK" => 4, _ => 0 };
            case PdfArray a when a.Elements.Count > 0:
                var kind = NameOf(a.Elements[0]);
                if (kind == "/ICCBased" && a.Elements.Count > 1 && Resolve(a.Elements[1]) is PdfDictionary icc)
                    return icc.Elements.GetInteger("/N");
                return kind switch { "/CalGray" => 1, "/CalRGB" => 3, _ => 0 };
            default:
                return 0;
        }
    }

    private static void ReplaceImage(PdfDictionary img, byte[] data, string filter, int w, int h, bool gray)
    {
        img.Stream.Value = data;
        img.Elements["/Filter"] = new PdfName(filter);
        img.Elements.Remove("/DecodeParms");
        img.Elements.Remove("/Decode");
        img.Elements["/Width"] = new PdfInteger(w);
        img.Elements["/Height"] = new PdfInteger(h);
        img.Elements["/ColorSpace"] = new PdfName(gray ? "/DeviceGray" : "/DeviceRGB");
        img.Elements["/BitsPerComponent"] = new PdfInteger(8);
        img.Elements["/Length"] = new PdfInteger(data.Length);
    }

    private static byte[] Zlib(byte[] data)
    {
        using var ms = new MemoryStream();
        using (var z = new ZLibStream(ms, CompressionLevel.Optimal, leaveOpen: true)) z.Write(data);
        return ms.ToArray();
    }

    // ------------------------------------------------------------ compress

    public static string Compress(ToolContext c)
    {
        var (quality, maxDim) = c.Str("level", "recommended") switch
        {
            "low" => (85, 2400),
            "extreme" => (45, 1000),
            _ => (70, 1600),
        };
        var src = c.First;
        var output = c.Out($"{Pdf.Stem(src)}_compressed.pdf");
        using (var doc = Pdf.Open(src, PdfDocumentOpenMode.Modify))
        {
            foreach (var img in AllDicts(doc, "/Image").ToList())
            {
                using var bmp = DecodeImage(img, out _);
                if (bmp is null) continue;
                var cur = bmp;
                SKBitmap? scaled = null;
                if (Math.Max(bmp.Width, bmp.Height) > maxDim)
                {
                    var s = (double)maxDim / Math.Max(bmp.Width, bmp.Height);
                    scaled = Render.Resize(bmp, Math.Max(1, (int)(bmp.Width * s)), Math.Max(1, (int)(bmp.Height * s)));
                    cur = scaled;
                }
                try
                {
                    var gray = cur.ColorType == SKColorType.Gray8;
                    var data = Render.Encode(cur, SKEncodedImageFormat.Jpeg, quality);
                    if (data.Length >= img.Stream.Value.Length) continue;
                    ReplaceImage(img, data, "/DCTDecode", cur.Width, cur.Height, gray);
                }
                finally { scaled?.Dispose(); }
            }
            doc.Options.UseFlateDecoderForJpegImages = PdfSharp.Pdf.PdfUseFlateDecoderForJpegImages.Never;
            Pdf.Save(doc, output);
        }
        // Never hand back something bigger than what came in.
        if (new FileInfo(output).Length >= new FileInfo(src).Length) File.Copy(src, output, overwrite: true);
        return output;
    }

    // ------------------------------------------------------------ grayscale

    public static string Grayscale(ToolContext c)
    {
        using var doc = Pdf.Open(c.First, PdfDocumentOpenMode.Modify);
        // Colour spaces by resource name, from every page, as a fallback for forms without their own.
        var global = new Dictionary<string, int>();
        foreach (var page in doc.Pages)
            foreach (var (k, v) in ColorSpaces(page.Elements["/Resources"]))
                global.TryAdd(k, v);

        foreach (var page in doc.Pages)
        {
            var spaces = ColorSpaces(page.Elements["/Resources"]);
            var single = page.Contents.CreateSingleContent();
            var data = single.Stream?.UnfilteredValue;
            if (data is null) continue;
            var gray = GrayContent.Rewrite(data, n => spaces.TryGetValue(n, out var k) ? k : global.GetValueOrDefault(n));
            var stream = new PdfDictionary(doc);
            stream.CreateStream(Zlib(gray));
            stream.Elements["/Filter"] = new PdfName("/FlateDecode");
            doc.Internals.AddObject(stream);
            page.Elements["/Contents"] = stream.Reference!;
        }
        foreach (var form in AllDicts(doc, "/Form").ToList())
        {
            var spaces = ColorSpaces(form.Elements["/Resources"]);
            byte[] data;
            try { data = form.Stream.UnfilteredValue; }
            catch (Exception) { continue; }
            var gray = GrayContent.Rewrite(data, n => spaces.TryGetValue(n, out var k) ? k : global.GetValueOrDefault(n));
            form.Stream.Value = Zlib(gray);
            form.Elements["/Filter"] = new PdfName("/FlateDecode");
            form.Elements.Remove("/DecodeParms");
            form.Elements["/Length"] = new PdfInteger(form.Stream.Value.Length);
        }
        foreach (var img in AllDicts(doc, "/Image").ToList())
        {
            if (ColorComponents(img.Elements["/ColorSpace"]) != 3) continue;
            using var bmp = DecodeImage(img, out var wasJpeg);
            if (bmp is null) continue;
            using var g = Render.ToGray(bmp);
            if (wasJpeg) ReplaceImage(img, Render.Encode(g, SKEncodedImageFormat.Jpeg, 85), "/DCTDecode", g.Width, g.Height, true);
            else ReplaceImage(img, Zlib(g.Bytes), "/FlateDecode", g.Width, g.Height, true);
        }
        return Pdf.Save(doc, c.Out($"{Pdf.Stem(c.First)}_grayscale.pdf"));
    }

    private static Dictionary<string, int> ColorSpaces(PdfItem? resources)
    {
        var map = new Dictionary<string, int>();
        if (Resolve(resources) is not PdfDictionary res) return map;
        if (Resolve(res.Elements["/ColorSpace"]) is not PdfDictionary cs) return map;
        foreach (var k in cs.Elements.Keys)
        {
            var item = Resolve(cs.Elements[k]);
            var n = ColorComponents(item);
            map[k] = n;
        }
        return map;
    }

    // ------------------------------------------------------------ flatten / repair

    public static string Flatten(ToolContext c)
    {
        using var doc = Pdf.Open(c.First, PdfDocumentOpenMode.Modify);
        Forms.FlattenDocument(doc);
        return Pdf.Save(doc, c.Out($"{Pdf.Stem(c.First)}_flattened.pdf"));
    }

    public static string Repair(ToolContext c)
    {
        var src = c.First;
        var output = c.Out($"{Pdf.Stem(src)}_repaired.pdf");
        try
        {
            using var doc = PdfReader.Open(src, PdfDocumentOpenMode.Modify);
            return Pdf.Save(doc, output);
        }
        catch (Exception ex) when (ex.Message.Contains("password", StringComparison.OrdinalIgnoreCase))
        {
            throw new ToolException("This PDF is password protected. Unlock it first.");
        }
        catch (Exception) { /* fall through to rebuilding from what PDFium can still render */ }

        var bytes = File.ReadAllBytes(src);
        int n;
        try { n = PDFtoImage.Conversion.GetPageCount(bytes); }
        catch (Exception) { throw new ToolException("This file is too damaged to repair."); }
        if (n == 0) throw new ToolException("This file is too damaged to repair.");
        using var w = new PdfDocument();
        for (var i = 0; i < Math.Min(n, Pdf.MaxRenderPages); i++)
        {
            var (pw, ph) = Render.PageSize(bytes, i);
            using var bmp = Render.Page(bytes, i, 144);
            AddImagePage(w, Render.Jpeg(bmp, 90), pw, ph);
        }
        return Pdf.Save(w, output);
    }

    /// <summary>Appends a page of the given size filled by one image.</summary>
    public static void AddImagePage(PdfDocument w, byte[] image, double pw, double ph)
    {
        var page = w.AddPage();
        page.Width = XUnit.FromPoint(pw);
        page.Height = XUnit.FromPoint(ph);
        using var gfx = XGraphics.FromPdfPage(page);
        using var x = XImage.FromStream(new MemoryStream(image));
        gfx.DrawImage(x, 0, 0, pw, ph);
    }

    // ------------------------------------------------------------ OCR (Tesseract, Windows)

    public static readonly Dictionary<string, string> LangNames = new()
    {
        ["eng"] = "English", ["hin"] = "Hindi", ["tel"] = "Telugu", ["tam"] = "Tamil", ["kan"] = "Kannada",
        ["mar"] = "Marathi", ["ben"] = "Bengali", ["fra"] = "French", ["deu"] = "German", ["spa"] = "Spanish",
        ["ara"] = "Arabic", ["por"] = "Portuguese", ["ita"] = "Italian", ["chi_sim"] = "Chinese (Simplified)",
        ["jpn"] = "Japanese",
    };

    public static string TessDataDir =>
        Environment.GetEnvironmentVariable("TESSDATA_DIR") is { Length: > 0 } d ? d : Path.Combine(AppContext.BaseDirectory, "tessdata");

    private static bool? _ocrOk;

    public static List<string> OcrLanguages()
    {
        if (!Directory.Exists(TessDataDir)) return [];
        return Directory.EnumerateFiles(TessDataDir, "*.traineddata")
            .Select(Path.GetFileNameWithoutExtension).OfType<string>()
            .Where(l => l != "osd").OrderBy(l => l != "eng").ThenBy(l => LangNames.GetValueOrDefault(l, l)).ToList();
    }

    /// <summary>OCR needs the Tesseract native libraries (shipped for Windows x86/x64) and language data.</summary>
    public static bool OcrAvailable()
    {
        if (_ocrOk is bool ok) return ok;
        if (!OperatingSystem.IsWindows() || OcrLanguages().Count == 0 || !File.Exists(Path.Combine(TessDataDir, "pdf.ttf")))
            return (_ocrOk = false).Value;
        try
        {
            using var engine = new Tesseract.TesseractEngine(TessDataDir, OcrLanguages()[0], Tesseract.EngineMode.LstmOnly);
            _ocrOk = true;
        }
        catch (Exception) { _ocrOk = false; }
        return _ocrOk.Value;
    }

    public static string Ocr(ToolContext c)
    {
        if (!OcrAvailable()) throw new ToolException("OCR is not installed on this server.");
        var langs = OcrLanguages();
        var lang = c.Str("lang", "eng");
        if (!langs.Contains(lang)) lang = langs.Contains("eng") ? "eng" : langs[0];
        var dpi = c.Int("dpi", 300, 150, 400);
        var bytes = File.ReadAllBytes(c.First);
        using var doc = Pdf.Open(c.First, PdfDocumentOpenMode.Modify);
        if (doc.PageCount > Pdf.MaxRenderPages)
            throw new ToolException($"This PDF has more than {Pdf.MaxRenderPages} pages.");
        var work = Path.Combine(c.OutDir, "ocr");
        Directory.CreateDirectory(work);
        var layerBase = Path.Combine(work, "layer");
        using (var engine = new Tesseract.TesseractEngine(TessDataDir, lang, Tesseract.EngineMode.LstmOnly))
        {
            engine.SetVariable("user_defined_dpi", dpi.ToString(CultureInfo.InvariantCulture));
            using var renderer = Tesseract.ResultRenderer.CreatePdfRenderer(layerBase, TessDataDir, true);
            using (renderer.BeginDocument("OCR"))
            {
                for (var i = 0; i < doc.PageCount; i++)
                {
                    var png = Path.Combine(work, $"p{i}.png");
                    using (var bmp = Render.Page(bytes, i, dpi, gray: true))
                        File.WriteAllBytes(png, Render.Encode(bmp, SKEncodedImageFormat.Png, 100));
                    using var pix = Tesseract.Pix.LoadFromFile(png);
                    using var page = engine.Process(pix);
                    renderer.AddPage(page);
                    File.Delete(png);
                }
            }
        }
        var layerPath = layerBase + ".pdf";
        if (!File.Exists(layerPath)) throw new ToolException("The text could not be recognized.", 500);
        using (var layer = XPdfForm.FromFile(layerPath))
        {
            for (var i = 0; i < doc.PageCount && i < layer.PageCount; i++)
            {
                var index = i;
                Pdf.DrawOnPage(doc.Pages[i], (g, W, H) =>
                {
                    layer.PageIndex = index;
                    g.DrawImage(layer, new XRect(0, 0, W, H));
                });
            }
        }
        return Pdf.Save(doc, c.Out($"{Pdf.Stem(c.First)}_searchable.pdf"));
    }
}

/// <summary>Rewrites colour operators of a content stream to gray, copying everything else byte for byte.</summary>
public static class GrayContent
{
    private enum Kind { Number, Name, Other }

    private readonly record struct Tok(int Start, int End, Kind Kind, string Text);

    private static bool IsWs(byte b) => b is 0 or 9 or 10 or 12 or 13 or 32;
    private static bool IsDelim(byte b) => b is (byte)'(' or (byte)')' or (byte)'<' or (byte)'>' or (byte)'[' or (byte)']'
        or (byte)'{' or (byte)'}' or (byte)'/' or (byte)'%';

    private static string Num(double v) => Math.Round(Math.Clamp(v, 0, 1), 4).ToString("0.####", CultureInfo.InvariantCulture);

    private static double Lum(IReadOnlyList<double> v) => v.Count switch
    {
        3 => 0.299 * v[0] + 0.587 * v[1] + 0.114 * v[2],
        4 => 0.299 * (1 - v[0]) * (1 - v[3]) + 0.587 * (1 - v[1]) * (1 - v[3]) + 0.114 * (1 - v[2]) * (1 - v[3]),
        _ => v.Count > 0 ? v[0] : 0,
    };

    /// <param name="components">Colour components of a named colour space resource (0 = leave alone).</param>
    public static byte[] Rewrite(byte[] s, Func<string, int> components)
    {
        var output = new MemoryStream(s.Length + 64);
        var copied = 0;
        var operands = new List<Tok>();
        // Current fill / stroke colour space components; 1 = gray, 3/4 converted to gray, 0 = untouched.
        int fill = 1, stroke = 1;
        var stack = new Stack<(int, int)>();
        var i = 0;

        void Replace(int start, int end, string text)
        {
            output.Write(s, copied, start - copied);
            output.Write(Encoding.ASCII.GetBytes(text));
            copied = end;
        }

        while (i < s.Length)
        {
            var b = s[i];
            if (IsWs(b)) { i++; continue; }
            if (b == '%') { while (i < s.Length && s[i] != '\n' && s[i] != '\r') i++; continue; }
            var start = i;
            if (b == '(')
            {
                var depth = 0;
                for (; i < s.Length; i++)
                {
                    if (s[i] == '\\') { i++; continue; }
                    if (s[i] == '(') depth++;
                    else if (s[i] == ')' && --depth == 0) { i++; break; }
                }
                operands.Add(new Tok(start, i, Kind.Other, ""));
                continue;
            }
            if (b == '<' && i + 1 < s.Length && s[i + 1] == '<' || b == '[')
            {
                // dictionary or array: skip to the matching close, as one operand
                var depth = 0;
                while (i < s.Length)
                {
                    if (s[i] == '(')
                    {
                        var d2 = 0;
                        for (; i < s.Length; i++)
                        {
                            if (s[i] == '\\') { i++; continue; }
                            if (s[i] == '(') d2++;
                            else if (s[i] == ')' && --d2 == 0) break;
                        }
                        i++;
                        continue;
                    }
                    if (s[i] == '[' || (s[i] == '<' && i + 1 < s.Length && s[i + 1] == '<')) { depth++; i += s[i] == '[' ? 1 : 2; continue; }
                    if (s[i] == ']' || (s[i] == '>' && i + 1 < s.Length && s[i + 1] == '>')) { depth--; i += s[i] == ']' ? 1 : 2; if (depth == 0) break; continue; }
                    i++;
                }
                operands.Add(new Tok(start, i, Kind.Other, ""));
                continue;
            }
            if (b == '<')
            {
                while (i < s.Length && s[i] != '>') i++;
                i++;
                operands.Add(new Tok(start, i, Kind.Other, ""));
                continue;
            }
            if (b == '/')
            {
                i++;
                while (i < s.Length && !IsWs(s[i]) && !IsDelim(s[i])) i++;
                operands.Add(new Tok(start, i, Kind.Name, Encoding.Latin1.GetString(s, start, i - start)));
                continue;
            }
            if (IsDelim(b)) { i++; continue; } // stray delimiter
            while (i < s.Length && !IsWs(s[i]) && !IsDelim(s[i])) i++;
            var word = Encoding.Latin1.GetString(s, start, i - start);
            if (double.TryParse(word, NumberStyles.Float, CultureInfo.InvariantCulture, out _) && word.IndexOfAny(['e', 'E']) < 0)
            {
                operands.Add(new Tok(start, i, Kind.Number, word));
                continue;
            }
            if (word is "true" or "false" or "null") { operands.Add(new Tok(start, i, Kind.Other, word)); continue; }

            // operator
            var nums = operands.Count > 0 && operands.All(o => o.Kind == Kind.Number)
                ? operands.Select(o => double.Parse(o.Text, CultureInfo.InvariantCulture)).ToList() : null;
            var opStart = operands.Count > 0 ? operands[0].Start : start;
            switch (word)
            {
                case "BI":
                    // inline image: copy through to "EI"
                    var id = IndexOf(s, "ID", i);
                    if (id < 0) { i = s.Length; break; }
                    var j = id + 3;
                    while (j + 2 < s.Length && !(IsWs(s[j - 1]) && s[j] == 'E' && s[j + 1] == 'I' && (j + 2 >= s.Length || IsWs(s[j + 2])))) j++;
                    i = Math.Min(s.Length, j + 2);
                    break;
                case "q": stack.Push((fill, stroke)); break;
                case "Q": if (stack.Count > 0) (fill, stroke) = stack.Pop(); break;
                case "g": fill = 1; break;
                case "G": stroke = 1; break;
                case "rg" or "k" when nums is { Count: 3 or 4 }:
                    Replace(opStart, i, Num(Lum(nums)) + " g"); fill = 1; break;
                case "RG" or "K" when nums is { Count: 3 or 4 }:
                    Replace(opStart, i, Num(Lum(nums)) + " G"); stroke = 1; break;
                case "cs" or "CS" when operands.Count == 1 && operands[0].Kind == Kind.Name:
                {
                    var name = operands[0].Text;
                    var n = name switch
                    {
                        "/DeviceGray" => 1, "/DeviceRGB" => 3, "/DeviceCMYK" => 4, "/Pattern" => 0,
                        _ => components(name),
                    };
                    if (n is 3 or 4) Replace(opStart, i, "/DeviceGray " + word);
                    if (word == "cs") fill = n; else stroke = n;
                    break;
                }
                case "sc" or "scn" or "SC" or "SCN" when nums is not null:
                {
                    var space = char.IsUpper(word[0]) ? stroke : fill;
                    if (space is 3 or 4 && nums.Count == space)
                        Replace(opStart, i, Num(Lum(nums)) + (char.IsUpper(word[0]) ? " SC" : " sc"));
                    break;
                }
            }
            operands.Clear();
        }
        output.Write(s, copied, s.Length - copied);
        return output.ToArray();
    }

    private static int IndexOf(byte[] s, string token, int from)
    {
        for (var i = from; i + token.Length <= s.Length; i++)
        {
            if (s[i] != token[0] || s[i + 1] != token[1]) continue;
            var before = i == 0 || IsWs(s[i - 1]);
            var after = i + 2 >= s.Length || IsWs(s[i + 2]);
            if (before && after) return i;
        }
        return -1;
    }
}
