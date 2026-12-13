using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using PdfSharp.Pdf;
using PdfSharp.Pdf.Advanced;

namespace AnysolSuite.Tools;

/// <summary>Writes edited text with the font already embedded in the PDF, so a replaced line keeps
/// its exact typeface. Works when every character of the new text exists in that (often subset)
/// font; otherwise the caller falls back to a bundled font.</summary>
public sealed partial class EmbeddedFont
{
    private readonly string _resName;
    private readonly bool _twoByte;
    private readonly Dictionary<string, byte[]> _codes = new(StringComparer.Ordinal);
    private readonly Dictionary<int, double> _widths = new();
    private readonly double _defaultWidth;
    /// <summary>Whether the embedded font program really has a glyph for (code, character).</summary>
    private Func<int, string, bool> _hasGlyph = (_, _) => true;

    private EmbeddedFont(string resName, bool twoByte, double defaultWidth)
    {
        _resName = resName;
        _twoByte = twoByte;
        _defaultWidth = defaultWidth;
    }

    private static PdfItem? Deref(PdfItem? i) => i is PdfReference r ? r.Value : i;
    private static double Num(PdfItem? i) => Deref(i) switch
    {
        PdfInteger n => n.Value,
        PdfReal r => r.Value,
        PdfLongInteger l => l.Value,
        _ => 0,
    };

    /// <summary>Finds the page font whose /BaseFont matches the name pdf.js reported.</summary>
    public static EmbeddedFont? Find(PdfPage page, string? baseFont)
    {
        if (string.IsNullOrWhiteSpace(baseFont)) return null;
        var want = baseFont.TrimStart('/');
        var fonts = Deref(page.Resources?.Elements["/Font"]) as PdfDictionary;
        if (fonts is null) return null;
        foreach (var key in fonts.Elements.Keys)
        {
            if (Deref(fonts.Elements[key]) is not PdfDictionary f) continue;
            var bf = f.Elements.GetName("/BaseFont").TrimStart('/');
            if (bf != want && !bf.StartsWith(want + "-", StringComparison.Ordinal)) continue;
            try { return Build(key, f); } catch { return null; }
        }
        return null;
    }

    private static EmbeddedFont? Build(string resName, PdfDictionary f)
    {
        var subtype = f.Elements.GetName("/Subtype");
        var toUni = (Deref(f.Elements["/ToUnicode"]) as PdfDictionary)?.Stream?.UnfilteredValue;
        if (subtype == "/Type0")
        {
            var enc = Deref(f.Elements["/Encoding"]);
            if (enc is not PdfName { Value: "/Identity-H" }) return null;
            if (toUni is null) return null;
            var desc = (Deref(f.Elements["/DescendantFonts"]) as PdfArray)?.Elements;
            if (desc is null || desc.Count == 0 || Deref(desc[0]) is not PdfDictionary cid) return null;
            var dw = cid.Elements.ContainsKey("/DW") ? Num(cid.Elements["/DW"]) : 1000;
            var font = new EmbeddedFont(resName, true, dw);
            if (Deref(cid.Elements["/W"]) is PdfArray w)
            {
                var items = w.Elements.Select(Deref).ToList();
                for (var i = 0; i + 1 < items.Count;)
                {
                    var first = (int)Num(items[i]);
                    if (items[i + 1] is PdfArray list)
                    {
                        var k = 0;
                        foreach (var x in list.Elements) font._widths[first + k++] = Num(x);
                        i += 2;
                    }
                    else if (i + 2 < items.Count)
                    {
                        int last = (int)Num(items[i + 1]); var width = Num(items[i + 2]);
                        for (var c = first; c <= last && c - first < 65536; c++) font._widths[c] = width;
                        i += 3;
                    }
                    else break;
                }
            }
            var ff2 = FontFile2(cid);
            if (ff2 is not null)
            {
                // CID -> glyph id is the identity unless a CIDToGIDMap stream says otherwise.
                var map = (Deref(cid.Elements["/CIDToGIDMap"]) as PdfDictionary)?.Stream?.UnfilteredValue;
                font._hasGlyph = (c, _) =>
                {
                    var gid = map is null ? c : c * 2 + 1 < map.Length ? (map[c * 2] << 8) | map[c * 2 + 1] : 0;
                    return ff2.HasGlyph(gid);
                };
            }
            font.ReadCMap(Encoding.Latin1.GetString(toUni));
            return font;
        }
        if (subtype is "/TrueType" or "/Type1")
        {
            var simple = new EmbeddedFont(resName, false, 0);
            var firstChar = (int)Num(f.Elements["/FirstChar"]);
            if (Deref(f.Elements["/Widths"]) is PdfArray widths)
                for (var i = 0; i < widths.Elements.Count; i++) simple._widths[firstChar + i] = Num(widths.Elements[i]);
            var desc = Deref(f.Elements["/FontDescriptor"]) as PdfDictionary;
            var ff2 = FontFile2(f);
            if (ff2 is not null) simple._hasGlyph = (c, u) => u.Length == 1 && ff2.HasGlyph(ff2.GlyphForChar(u[0], c));
            else if (desc is not null && (desc.Elements.ContainsKey("/FontFile") || desc.Elements.ContainsKey("/FontFile3")))
            {
                // Embedded Type1/CFF: trust only glyphs listed in the subset's /CharSet.
                var charset = desc.Elements.GetString("/CharSet");
                if (string.IsNullOrEmpty(charset)) return null;
                var names = charset.Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToHashSet();
                simple._hasGlyph = (_, u) => u.Length == 1 && GlyphName(u[0]) is { } n && names.Contains(n);
            }
            if (toUni is not null) simple.ReadCMap(Encoding.Latin1.GetString(toUni));
            else
            {
                var enc = Deref(f.Elements["/Encoding"]);
                if (enc is not null && enc is not PdfName { Value: "/WinAnsiEncoding" }) return null;
                for (var c = 0x20; c < 0x7f; c++)
                    if (simple._widths.GetValueOrDefault(c) > 0 && simple._hasGlyph(c, ((char)c).ToString()))
                        simple._codes[((char)c).ToString()] = [(byte)c];
            }
            return simple;
        }
        return null;
    }

    private void ReadCMap(string cmap)
    {
        foreach (Match sec in BfCharRx().Matches(cmap))
            foreach (Match m in PairRx().Matches(sec.Groups[1].Value))
                Add(m.Groups[1].Value, Uni(m.Groups[2].Value));
        foreach (Match sec in BfRangeRx().Matches(cmap))
            foreach (Match m in RangeRx().Matches(sec.Groups[1].Value))
            {
                var lo = Convert.ToInt32(m.Groups[1].Value, 16);
                var hi = Convert.ToInt32(m.Groups[2].Value, 16);
                var len = m.Groups[1].Value.Length;
                if (hi < lo || hi - lo > 65535) continue;
                if (m.Groups[3].Success)
                {
                    var dst = HexBytes(m.Groups[3].Value);
                    for (var c = lo; c <= hi; c++)
                    {
                        var d = (byte[])dst.Clone();
                        var add = c - lo;
                        for (var b = d.Length - 1; b >= 0 && add > 0; b--) { var s = d[b] + add; d[b] = (byte)s; add = s >> 8; }
                        Add(c.ToString("X" + len), Encoding.BigEndianUnicode.GetString(d));
                    }
                }
                else
                {
                    var c = lo;
                    foreach (Match d in HexRx().Matches(m.Groups[4].Value))
                        if (c <= hi) Add((c++).ToString("X" + len), Uni(d.Groups[1].Value));
                }
            }
    }

    private void Add(string codeHex, string uni)
    {
        if (uni.Length == 0 || _codes.ContainsKey(uni)) return;
        var code = HexBytes(codeHex);
        if (code.Length != (_twoByte ? 2 : 1)) return;
        var cid = _twoByte ? (code[0] << 8) | code[1] : code[0];
        if (!_twoByte && _widths.Count > 0 && _widths.GetValueOrDefault(cid) <= 0) return; // glyph not in subset
        if (!_hasGlyph(cid, uni)) return;
        _codes[uni] = code;
    }

    private static TrueTypeGlyphs? FontFile2(PdfDictionary font)
    {
        var desc = Deref(font.Elements["/FontDescriptor"]) as PdfDictionary;
        var file = Deref(desc?.Elements["/FontFile2"]) as PdfDictionary;
        return TrueTypeGlyphs.Parse(file?.Stream?.UnfilteredValue);
    }

    private static readonly string[] Digits = ["zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine"];
    private static readonly Dictionary<char, string> Punct = new()
    {
        [' '] = "space", ['.'] = "period", [','] = "comma", ['-'] = "hyphen", [':'] = "colon", [';'] = "semicolon",
        ['!'] = "exclam", ['?'] = "question", ['\''] = "quoteright", ['"'] = "quotedbl", ['('] = "parenleft",
        [')'] = "parenright", ['/'] = "slash", ['&'] = "ampersand", ['%'] = "percent", ['$'] = "dollar", ['@'] = "at",
        ['+'] = "plus", ['='] = "equal", ['#'] = "numbersign", ['*'] = "asterisk", ['_'] = "underscore",
    };

    private static string? GlyphName(char c) =>
        c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' ? c.ToString()
        : c is >= '0' and <= '9' ? Digits[c - '0']
        : Punct.GetValueOrDefault(c);

    private static byte[] HexBytes(string hex)
    {
        if (hex.Length % 2 == 1) hex += "0";
        return Convert.FromHexString(hex);
    }

    private static string Uni(string hex) => Encoding.BigEndianUnicode.GetString(HexBytes(hex));

    private double WidthOf(byte[] code)
    {
        var cid = _twoByte ? (code[0] << 8) | code[1] : code[0];
        return _widths.TryGetValue(cid, out var w) ? w : _defaultWidth;
    }

    /// <summary>A piece of a line: either written with this embedded font (Tj holds the hex glyph codes,
    /// width in thousandths of the font size) or left for a fallback font when the subset lacks a glyph.</summary>
    public sealed record Segment(string Text, bool Embedded, string Tj, double Width);

    /// <summary>Splits a line into runs this font can draw and runs it can't. A space the subset
    /// lacks is written as a gap, so it never forces a fallback.</summary>
    public List<Segment> Split(string line)
    {
        var segs = new List<Segment>();
        var text = new StringBuilder();
        var tj = new StringBuilder();
        double width = 0;
        bool? embedded = null;
        var open = false;
        void Flush()
        {
            if (embedded is null) return;
            if (open) { tj.Append('>'); open = false; }
            segs.Add(new Segment(text.ToString(), embedded.Value, embedded.Value ? "[" + tj + "] TJ" : "", width));
            text.Clear(); tj.Clear(); width = 0; embedded = null;
        }
        foreach (var rune in line.EnumerateRunes())
        {
            var ch = rune.ToString();
            var has = _codes.TryGetValue(ch, out var code);
            var gap = !has && (ch == " " || ch == "\u00a0");
            var mine = has || (gap && embedded != false);
            if (embedded is not null && embedded != mine) Flush();
            embedded = mine;
            text.Append(ch);
            if (!mine) continue;
            if (has)
            {
                if (!open) { tj.Append('<'); open = true; }
                tj.Append(Convert.ToHexString(code!));
                width += WidthOf(code!);
            }
            else
            {
                if (open) { tj.Append('>'); open = false; }
                tj.Append(" -278 ");
                width += 278;
            }
        }
        Flush();
        return segs;
    }

    /// <summary>Operators that draw pieces of text, each at its own start point in PDF user space (y up).</summary>
    public string Operators(IEnumerable<(string Tj, double X, double Y)> pieces, double size, (double R, double G, double B) rgb)
    {
        var ci = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        sb.Append(ci, $"q BT {_resName} {size:0.###} Tf {rgb.R:0.###} {rgb.G:0.###} {rgb.B:0.###} rg 0 Tr 0 Tc 0 Tw 100 Tz\n");
        foreach (var (tj, x, y) in pieces)
            sb.Append(ci, $"1 0 0 1 {x:0.###} {y:0.###} Tm {tj}\n");
        sb.Append("ET Q\n");
        return sb.ToString();
    }

    [GeneratedRegex(@"beginbfchar(.*?)endbfchar", RegexOptions.Singleline)] private static partial Regex BfCharRx();
    [GeneratedRegex(@"beginbfrange(.*?)endbfrange", RegexOptions.Singleline)] private static partial Regex BfRangeRx();
    [GeneratedRegex(@"<([0-9A-Fa-f]+)>\s*<([0-9A-Fa-f]*)>")] private static partial Regex PairRx();
    [GeneratedRegex(@"<([0-9A-Fa-f]+)>\s*<([0-9A-Fa-f]+)>\s*(?:<([0-9A-Fa-f]+)>|\[([^\]]*)\])")] private static partial Regex RangeRx();
    [GeneratedRegex(@"<([0-9A-Fa-f]*)>")] private static partial Regex HexRx();
}
