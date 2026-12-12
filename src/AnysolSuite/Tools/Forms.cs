using System.Globalization;
using System.Text;
using System.Text.Json;
using PdfSharp.Pdf;
using PdfSharp.Pdf.Advanced;
using PdfSharp.Pdf.IO;

namespace AnysolSuite.Tools;

/// <summary>AcroForm reading, filling and flattening, done on the PDF dictionaries directly
/// so that forms from any producer work the same way.</summary>
public static class Forms
{
    private sealed record Field(string Name, PdfDictionary Dict, string Type, int Flags, List<PdfDictionary> Widgets);

    private static PdfDictionary? Deref(PdfItem? item) => item switch
    {
        PdfReference r => r.Value as PdfDictionary,
        PdfDictionary d => d,
        _ => null,
    };

    private static PdfItem? Resolve(PdfItem? item) => item is PdfReference r ? r.Value : item;

    private static PdfArray? Arr(PdfItem? item) => Resolve(item) as PdfArray;

    private static string Text(PdfItem? item) => Resolve(item) switch
    {
        PdfString s => s.Value,
        PdfName n => n.Value.TrimStart('/'),
        PdfInteger i => i.Value.ToString(CultureInfo.InvariantCulture),
        PdfReal r => r.Value.ToString(CultureInfo.InvariantCulture),
        _ => "",
    };

    private static List<Field> Collect(PdfDocument doc)
    {
        var result = new List<Field>();
        var acro = Deref(doc.Internals.Catalog.Elements["/AcroForm"]);
        var fields = Arr(acro?.Elements["/Fields"]);
        if (fields is null) return result;
        var seen = new HashSet<PdfDictionary>(ReferenceEqualityComparer.Instance);
        void Walk(PdfDictionary d, string parent, string? ft, int ff)
        {
            if (!seen.Add(d) || seen.Count > 20000) return;
            var partial = d.Elements.ContainsKey("/T") ? Text(d.Elements["/T"]) : null;
            var name = partial is null ? parent : parent.Length == 0 ? partial : parent + "." + partial;
            if (d.Elements.ContainsKey("/FT")) ft = Text(d.Elements["/FT"]);
            if (d.Elements.ContainsKey("/Ff")) ff = d.Elements.GetInteger("/Ff");
            var kids = Arr(d.Elements["/Kids"]);
            var fieldKids = kids?.Elements.Select(Deref).Where(k => k is not null && k.Elements.ContainsKey("/T")).ToList();
            if (fieldKids is { Count: > 0 })
            {
                foreach (var k in fieldKids) Walk(k!, name, ft, ff);
                return;
            }
            if (partial is null || ft is null) return;
            var widgets = kids is null ? [d] : kids.Elements.Select(Deref).OfType<PdfDictionary>().ToList();
            result.Add(new Field(name, d, ft, ff, widgets));
        }
        foreach (var f in fields.Elements.Select(Deref).OfType<PdfDictionary>()) Walk(f, "", null, 0);
        return result;
    }

    private static List<string> States(Field f)
    {
        var states = new List<string>();
        foreach (var w in f.Widgets)
        {
            var n = Deref(Deref(w.Elements["/AP"])?.Elements["/N"]);
            if (n is null || n.Stream is not null) continue;
            foreach (var k in n.Elements.Keys)
                if (k != "/Off" && !states.Contains(k.TrimStart('/'))) states.Add(k.TrimStart('/'));
        }
        return states;
    }

    public static List<Dictionary<string, object>> ReadFields(string path)
    {
        using var doc = Pdf.Open(path, PdfDocumentOpenMode.Import);
        return Describe(doc);
    }

    private static List<Dictionary<string, object>> Describe(PdfDocument doc)
    {
        var output = new List<Dictionary<string, object>>();
        foreach (var f in Collect(doc))
        {
            var label = f.Dict.Elements.ContainsKey("/TU") ? Text(f.Dict.Elements["/TU"]) : "";
            var entry = new Dictionary<string, object>
            {
                ["name"] = f.Name,
                ["label"] = label.Length > 0 ? label : f.Name,
                ["value"] = Text(f.Dict.Elements["/V"]),
            };
            switch (f.Type)
            {
                case "Tx":
                    entry["type"] = (f.Flags & (1 << 12)) != 0 ? "textarea" : "text";
                    break;
                case "Ch":
                    entry["type"] = "select";
                    var opts = Arr(f.Dict.Elements["/Opt"]);
                    entry["options"] = opts?.Elements.Select(o => Arr(o) is { } pair && pair.Elements.Count > 1
                        ? Text(pair.Elements[1]) : Text(o)).ToList() ?? [];
                    break;
                case "Btn":
                    if ((f.Flags & (1 << 16)) != 0) continue; // push button
                    var states = States(f);
                    if ((f.Flags & (1 << 15)) != 0)
                    {
                        entry["type"] = "radio";
                        entry["options"] = states;
                    }
                    else
                    {
                        entry["type"] = "checkbox";
                        entry["on"] = states.Count > 0 ? states[0] : "Yes";
                    }
                    break;
                default:
                    continue;
            }
            output.Add(entry);
        }
        return output;
    }

    public static string Fill(ToolContext c)
    {
        Dictionary<string, JsonElement> values;
        try
        {
            values = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(c.Str("fields", "{}")) ?? [];
        }
        catch (JsonException) { throw new ToolException("Form data was not valid."); }
        using var doc = Pdf.Open(c.First, PdfDocumentOpenMode.Modify);
        var fields = Collect(doc).Where(f => f.Type is "Tx" or "Ch" or "Btn").ToList();
        if (fields.Count == 0) throw new ToolException("This PDF has no fillable form fields.");
        foreach (var f in fields)
        {
            if (!values.TryGetValue(f.Name, out var raw)) continue;
            var v = raw.ValueKind switch
            {
                JsonValueKind.String => raw.GetString() ?? "",
                JsonValueKind.True => "Yes",
                JsonValueKind.False => "Off",
                JsonValueKind.Null => "",
                _ => raw.ToString(),
            };
            if (v.Length > 5000) v = v[..5000];
            if (f.Type == "Btn")
            {
                if ((f.Flags & (1 << 16)) != 0) continue;
                var state = v.Length == 0 || v == "Off" ? "Off" : v;
                f.Dict.Elements["/V"] = new PdfName("/" + state);
                foreach (var w in f.Widgets)
                {
                    var n = Deref(Deref(w.Elements["/AP"])?.Elements["/N"]);
                    var has = n is not null && n.Elements.ContainsKey("/" + state);
                    w.Elements["/AS"] = new PdfName(has ? "/" + state : "/Off");
                }
            }
            else
            {
                f.Dict.Elements["/V"] = new PdfString(v, PdfStringEncoding.Unicode);
                foreach (var w in f.Widgets) w.Elements["/AP"] = TextAppearance(doc, w, v, f);
            }
        }
        var acro = Deref(doc.Internals.Catalog.Elements["/AcroForm"]);
        // Our appearance streams cover Latin text; viewers that can regenerate (for other scripts) still will.
        acro?.Elements.SetBoolean("/NeedAppearances", true);
        if (c.Str("flatten_after") == "yes") FlattenDocument(doc);
        return Pdf.Save(doc, c.Out($"{Pdf.Stem(c.First)}_filled.pdf"));
    }

    // ------------------------------------------------------------ appearances

    private static (double W, double H) RectSize(PdfDictionary widget)
    {
        var r = Arr(widget.Elements["/Rect"]);
        if (r is null || r.Elements.Count < 4) return (0, 0);
        double V(int i) => Resolve(r.Elements[i]) switch { PdfInteger n => n.Value, PdfReal x => x.Value, _ => 0 };
        return (Math.Abs(V(2) - V(0)), Math.Abs(V(3) - V(1)));
    }

    private static readonly Encoding Latin1 = Encoding.Latin1;

    private static string Escape(string s)
    {
        var sb = new StringBuilder();
        foreach (var ch in s)
        {
            var c = ch > 255 ? '?' : ch;
            if (c is '(' or ')' or '\\') sb.Append('\\');
            sb.Append(c);
        }
        return sb.ToString();
    }

    /// <summary>A simple appearance stream (Helvetica, black) so the value shows in every viewer
    /// and survives flattening.</summary>
    private static PdfDictionary TextAppearance(PdfDocument doc, PdfDictionary widget, string value, Field f)
    {
        var (w, h) = RectSize(widget);
        var multiline = (f.Flags & (1 << 12)) != 0;
        var size = multiline ? 10.0 : Math.Clamp(h * 0.62, 6, 12);
        var da = f.Dict.Elements.ContainsKey("/DA") ? Text(f.Dict.Elements["/DA"]) : "";
        var m = System.Text.RegularExpressions.Regex.Match(da, @"([\d.]+)\s+Tf");
        if (m.Success && double.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var s) && s > 0)
            size = Math.Min(s, multiline ? s : h * 0.8);
        var sb = new StringBuilder("/Tx BMC q 1 1 ")
            .Append(F(w - 2)).Append(' ').Append(F(h - 2)).Append(" re W n BT /Helv ").Append(F(size)).Append(" Tf 0 g ");
        var lines = multiline ? Wrap(value, size, w - 4) : [value.Replace("\r", " ").Replace("\n", " ")];
        var y = multiline ? h - 2 - size : (h - size * 0.72) / 2;
        sb.Append("2 ").Append(F(y)).Append(" Td ");
        for (var i = 0; i < lines.Count; i++)
        {
            if (i > 0) sb.Append("0 ").Append(F(-size * 1.15)).Append(" Td ");
            sb.Append('(').Append(Escape(lines[i])).Append(") Tj ");
        }
        sb.Append("ET Q EMC");

        var font = new PdfDictionary(doc);
        font.Elements["/Type"] = new PdfName("/Font");
        font.Elements["/Subtype"] = new PdfName("/Type1");
        font.Elements["/BaseFont"] = new PdfName("/Helvetica");
        font.Elements["/Encoding"] = new PdfName("/WinAnsiEncoding");
        var fonts = new PdfDictionary(doc);
        fonts.Elements["/Helv"] = font;
        var res = new PdfDictionary(doc);
        res.Elements["/Font"] = fonts;

        var form = new PdfDictionary(doc);
        form.Elements["/Type"] = new PdfName("/XObject");
        form.Elements["/Subtype"] = new PdfName("/Form");
        form.Elements["/BBox"] = new PdfArray(doc, new PdfReal(0), new PdfReal(0), new PdfReal(w), new PdfReal(h));
        form.Elements["/Resources"] = res;
        form.CreateStream(Latin1.GetBytes(sb.ToString()));
        doc.Internals.AddObject(form);
        var ap = new PdfDictionary(doc);
        ap.Elements["/N"] = form.Reference!;
        return ap;
    }

    private static List<string> Wrap(string text, double size, double width)
    {
        var maxChars = Math.Max(4, (int)(width / (size * 0.5)));
        var lines = new List<string>();
        foreach (var para in text.Replace("\r", "").Split('\n'))
        {
            var line = new StringBuilder();
            foreach (var word in para.Split(' '))
            {
                if (line.Length > 0 && line.Length + 1 + word.Length > maxChars)
                {
                    lines.Add(line.ToString());
                    line.Clear();
                }
                if (line.Length > 0) line.Append(' ');
                line.Append(word);
            }
            lines.Add(line.ToString());
        }
        return lines;
    }

    private static string F(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);

    // ------------------------------------------------------------ flattening

    /// <summary>Draws every annotation's appearance into the page content and removes the
    /// annotations and the interactive form, so nothing can be changed any more.</summary>
    public static void FlattenDocument(PdfDocument doc)
    {
        foreach (var page in doc.Pages)
        {
            var annots = Arr(page.Elements["/Annots"]);
            if (annots is null) continue;
            var content = new StringBuilder();
            var keep = new List<PdfItem>();
            var xobjects = EnsureXObjects(page);
            var k = 0;
            foreach (var item in annots.Elements)
            {
                var a = Deref(item);
                if (a is null) continue;
                var subtype = Text(a.Elements["/Subtype"]);
                if (subtype == "Popup") continue;
                var flags = a.Elements.GetInteger("/F");
                if ((flags & 2) != 0) continue; // hidden
                var ap = Deref(a.Elements["/AP"]);
                var n = Deref(ap?.Elements["/N"]);
                if (n is not null && n.Stream is null)
                {
                    var state = Text(a.Elements["/AS"]);
                    n = state.Length > 0 ? Deref(n.Elements["/" + state]) : null;
                }
                if (n?.Stream is null)
                {
                    if (subtype != "Widget") keep.Add(item); // links and such stay usable
                    continue;
                }
                var rect = Arr(a.Elements["/Rect"]);
                if (rect is null || rect.Elements.Count < 4) continue;
                if (n.Reference is null) doc.Internals.AddObject(n);
                var name = $"/AnsFlat{k++}";
                while (xobjects.Elements.ContainsKey(name)) name = $"/AnsFlat{k++}";
                xobjects.Elements[name] = n.Reference!;
                content.Append(Placement(n, rect)).Append(' ').Append(name).Append(" Do Q\n");
            }
            if (keep.Count > 0)
            {
                var arr = new PdfArray(doc);
                foreach (var it in keep) arr.Elements.Add(it);
                page.Elements["/Annots"] = arr;
            }
            else page.Elements.Remove("/Annots");
            if (content.Length > 0)
            {
                page.Contents.PrependContent().CreateStream(Latin1.GetBytes("q\n"));
                page.Contents.AppendContent().CreateStream(Latin1.GetBytes("Q\n" + content));
            }
        }
        doc.Internals.Catalog.Elements.Remove("/AcroForm");
    }

    private static PdfDictionary EnsureXObjects(PdfPage page)
    {
        var res = page.Resources;
        var x = Deref(res.Elements["/XObject"]);
        if (x is null)
        {
            x = new PdfDictionary(page.Owner);
            res.Elements["/XObject"] = x;
        }
        return x;
    }

    private static double Num(PdfItem? i) => Resolve(i) switch { PdfInteger n => n.Value, PdfReal r => r.Value, _ => 0 };

    /// <summary>"q a b c d e f cm" that maps the form's (transformed) bounding box onto the annotation rectangle.</summary>
    private static string Placement(PdfDictionary form, PdfArray rect)
    {
        double rx0 = Math.Min(Num(rect.Elements[0]), Num(rect.Elements[2])), ry0 = Math.Min(Num(rect.Elements[1]), Num(rect.Elements[3]));
        double rx1 = Math.Max(Num(rect.Elements[0]), Num(rect.Elements[2])), ry1 = Math.Max(Num(rect.Elements[1]), Num(rect.Elements[3]));
        var bbox = Arr(form.Elements["/BBox"]);
        double bx0 = 0, by0 = 0, bx1 = rx1 - rx0, by1 = ry1 - ry0;
        if (bbox is { Elements.Count: >= 4 })
            (bx0, by0, bx1, by1) = (Num(bbox.Elements[0]), Num(bbox.Elements[1]), Num(bbox.Elements[2]), Num(bbox.Elements[3]));
        var mtx = Arr(form.Elements["/Matrix"]);
        double a = 1, b = 0, c = 0, d = 1, e = 0, f = 0;
        if (mtx is { Elements.Count: >= 6 })
            (a, b, c, d, e, f) = (Num(mtx.Elements[0]), Num(mtx.Elements[1]), Num(mtx.Elements[2]),
                Num(mtx.Elements[3]), Num(mtx.Elements[4]), Num(mtx.Elements[5]));
        var pts = new[] { (bx0, by0), (bx1, by0), (bx0, by1), (bx1, by1) }
            .Select(p => (X: a * p.Item1 + c * p.Item2 + e, Y: b * p.Item1 + d * p.Item2 + f)).ToList();
        double tx0 = pts.Min(p => p.X), ty0 = pts.Min(p => p.Y), tx1 = pts.Max(p => p.X), ty1 = pts.Max(p => p.Y);
        double sx = tx1 - tx0 > 1e-6 ? (rx1 - rx0) / (tx1 - tx0) : 1;
        double sy = ty1 - ty0 > 1e-6 ? (ry1 - ry0) / (ty1 - ty0) : 1;
        return $"q {F(sx)} 0 0 {F(sy)} {F(rx0 - tx0 * sx)} {F(ry0 - ty0 * sy)} cm";
    }
}
