using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;

namespace AnysolSuite.Tools;

/// <summary>Passwords and document properties.</summary>
public static class Security
{
    private static readonly (string Key, string Pdf)[] MetaKeys =
    [
        ("title", "/Title"), ("author", "/Author"), ("subject", "/Subject"),
        ("keywords", "/Keywords"), ("creator", "/Creator"), ("producer", "/Producer"),
    ];

    public static string Protect(ToolContext c)
    {
        var password = c.Str("password");
        if (password.Length < 6) throw new ToolException("Use a password of at least 6 characters.");
        using var doc = OpenUnencrypted(c.First, "This PDF already has a password.");
        var handler = doc.SecurityHandler;
        handler.SetEncryptionToV5(); // AES-256 (PDF 2.0): quantum-resistant; never the legacy RC4 / AES-128 modes
        doc.SecuritySettings.UserPassword = password;
        doc.SecuritySettings.OwnerPassword = password;
        return Pdf.Save(doc, c.Out($"{Pdf.Stem(c.First)}_protected.pdf"));
    }

    public static string Unlock(ToolContext c)
    {
        var password = c.Str("password");
        PdfDocument doc;
        try
        {
            doc = PdfReader.Open(c.First, password, PdfDocumentOpenMode.Modify);
        }
        catch (Exception ex) when (ex.Message.Contains("password", StringComparison.OrdinalIgnoreCase))
        {
            throw new ToolException("That password is not correct.");
        }
        catch (Exception)
        {
            throw new ToolException($"'{Path.GetFileName(c.First)}' is not a readable PDF.");
        }
        using (doc)
        {
            doc.SecurityHandler.SetEncryptionToNoneAndResetPasswords();
            return Pdf.Save(doc, c.Out($"{Pdf.Stem(c.First)}_unlocked.pdf"));
        }
    }

    private static PdfDocument OpenUnencrypted(string path, string encryptedMessage)
    {
        try
        {
            return PdfReader.Open(path, PdfDocumentOpenMode.Modify);
        }
        catch (Exception ex) when (ex.Message.Contains("password", StringComparison.OrdinalIgnoreCase))
        {
            throw new ToolException(encryptedMessage);
        }
        catch (Exception)
        {
            throw new ToolException($"'{Path.GetFileName(path)}' is not a readable PDF.");
        }
    }

    public static Dictionary<string, object> ReadMetadata(string path)
    {
        using var doc = Pdf.Open(path, PdfDocumentOpenMode.Import);
        var info = doc.Info.Elements;
        var result = new Dictionary<string, object>();
        foreach (var (key, pdfKey) in MetaKeys) result[key] = info.GetString(pdfKey) ?? "";
        result["pages"] = doc.PageCount;
        return result;
    }

    public static string EditMetadata(ToolContext c)
    {
        var values = new List<(string Key, string Value)>();
        foreach (var (key, pdfKey) in MetaKeys)
        {
            var v = c.Str(key).Trim();
            if (v.Length > 500) v = v[..500];
            if (v.Length > 0) values.Add((pdfKey, v)); // blank fields are removed, not saved as empty strings
        }
        using var doc = Pdf.Open(c.First, PdfDocumentOpenMode.Modify);
        var path = c.Out($"{Pdf.Stem(c.First)}.pdf");
        Pdf.Save(doc, path);
        // PDFsharp stamps its own Creator/Producer while saving, so the document information
        // is written afterwards as a standard incremental update with exactly the user's values.
        AppendInfo(path, values);
        return path;
    }

    internal static void AppendInfo(string path, List<(string Key, string Value)> values)
    {
        var bytes = File.ReadAllBytes(path);
        var text = Encoding.Latin1.GetString(bytes);
        var trailerAt = text.LastIndexOf("trailer", StringComparison.Ordinal);
        var startxrefAt = text.LastIndexOf("startxref", StringComparison.Ordinal);
        if (trailerAt < 0 || startxrefAt < trailerAt) throw new ToolException("The metadata could not be written.", 500);
        var trailer = text[trailerAt..startxrefAt];
        var prev = Regex.Match(text[startxrefAt..], @"startxref\s+(\d+)").Groups[1].Value;
        var size = int.Parse(Regex.Match(trailer, @"/Size\s+(\d+)").Groups[1].Value, CultureInfo.InvariantCulture);
        var root = Regex.Match(trailer, @"/Root\s+\d+\s+\d+\s+R").Value;
        var id = Regex.Match(trailer, @"/ID\s*\[[^\]]*\]").Value;
        var info = Regex.Match(trailer, @"/Info\s+(\d+)\s+(\d+)\s+R");
        int num = info.Success ? int.Parse(info.Groups[1].Value, CultureInfo.InvariantCulture) : size;
        int gen = info.Success ? int.Parse(info.Groups[2].Value, CultureInfo.InvariantCulture) : 0;

        var sb = new StringBuilder("\n");
        var objAt = bytes.Length + 1;
        sb.Append(num).Append(' ').Append(gen).Append(" obj\n<<");
        foreach (var (k, v) in values) sb.Append(k).Append(" <FEFF").Append(Convert.ToHexString(Encoding.BigEndianUnicode.GetBytes(v))).Append('>');
        sb.Append(">>\nendobj\n");
        var xrefAt = bytes.Length + Encoding.Latin1.GetByteCount(sb.ToString());
        sb.Append("xref\n0 1\n0000000000 65535 f\r\n").Append(num).Append(" 1\n")
          .Append(objAt.ToString("D10", CultureInfo.InvariantCulture)).Append(' ')
          .Append(gen.ToString("D5", CultureInfo.InvariantCulture)).Append(" n\r\n")
          .Append("trailer\n<</Size ").Append(Math.Max(size, num + 1)).Append(' ').Append(root)
          .Append(" /Info ").Append(num).Append(' ').Append(gen).Append(" R /Prev ").Append(prev).Append(' ').Append(id)
          .Append(">>\nstartxref\n").Append(xrefAt).Append("\n%%EOF\n");
        using var fs = new FileStream(path, FileMode.Append);
        fs.Write(Encoding.Latin1.GetBytes(sb.ToString()));
    }
}
