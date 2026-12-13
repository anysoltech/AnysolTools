using System.Reflection;
using PdfSharp.Fonts;

namespace AnysolSuite;

/// <summary>Bundled Liberation fonts (SIL OFL 1.1), so text looks the same on Windows,
/// Linux and in tests. Family names used across the app: Sans, Serif, Mono.</summary>
public sealed class Fonts : IFontResolver
{
    private static readonly Dictionary<string, string> Files = new()
    {
        ["Sans"] = "LiberationSans-Regular.ttf",
        ["Sans#b"] = "LiberationSans-Bold.ttf",
        ["Serif"] = "LiberationSerif-Regular.ttf",
        ["Serif#b"] = "LiberationSerif-Bold.ttf",
        ["Sans#i"] = "LiberationSans-Italic.ttf",
        ["Sans#bi"] = "LiberationSans-BoldItalic.ttf",
        ["Serif#i"] = "LiberationSerif-Italic.ttf",
        ["Serif#bi"] = "LiberationSerif-BoldItalic.ttf",
        ["Mono"] = "LiberationMono-Regular.ttf",
        ["Mono#b"] = "LiberationMono-Regular.ttf",
        ["Mono#bi"] = "LiberationMono-Regular.ttf",
    };
    private static readonly Dictionary<string, byte[]> Cache = new();
    private static bool _registered;

    public static void Register()
    {
        lock (Cache)
        {
            if (_registered) return;
            GlobalFontSettings.FontResolver = new Fonts();
            _registered = true;
        }
    }

    public FontResolverInfo? ResolveTypeface(string familyName, bool isBold, bool isItalic)
    {
        var fam = familyName.ToLowerInvariant() switch
        {
            "serif" or "times" or "times new roman" or "times-roman" => "Serif",
            "mono" or "courier" or "courier new" => "Mono",
            _ => "Sans",
        };
        var style = (isBold ? "b" : "") + (isItalic && fam != "Mono" ? "i" : "");
        return new FontResolverInfo(style.Length > 0 ? fam + "#" + style : fam);
    }

    public byte[]? GetFont(string faceName)
    {
        lock (Cache)
        {
            if (Cache.TryGetValue(faceName, out var b)) return b;
            var file = Files.GetValueOrDefault(faceName, Files["Sans"]);
            var asm = Assembly.GetExecutingAssembly();
            var res = asm.GetManifestResourceNames().First(n => n.EndsWith(file, StringComparison.Ordinal));
            using var s = asm.GetManifestResourceStream(res)!;
            using var ms = new MemoryStream();
            s.CopyTo(ms);
            return Cache[faceName] = ms.ToArray();
        }
    }
}
