using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Xml;
using System.Xml.Linq;

namespace AnysolSuite.Tools;

/// <summary>Developer utilities: JSON, XML, Base64, URL encoding, hashes, UUIDs, JWT, timestamps, passwords, CSV.</summary>
public static class DevTools
{
    private static readonly JsonSerializerOptions Pretty = new()
    {
        WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, NewLine = "\n", // same output on Windows and Linux
    };

    private static JsonNode? ParseJson(string text)
    {
        try
        {
            return JsonNode.Parse(text, documentOptions: new JsonDocumentOptions
            {
                AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip, MaxDepth = 256,
            });
        }
        catch (JsonException ex)
        {
            var where = ex.LineNumber is long l ? $" (line {l + 1}, position {(ex.BytePositionInLine ?? 0) + 1})" : "";
            throw new ToolException($"This isn't valid JSON{where}: {FirstSentence(ex.Message)}");
        }
    }

    private static string FirstSentence(string s)
    {
        var i = s.IndexOf(". ", StringComparison.Ordinal);
        return (i > 0 ? s[..i] : s).TrimEnd('.') + ".";
    }

    public static string Json(ToolContext c)
    {
        var node = ParseJson(c.Required("text", "some JSON"));
        var action = c.Str("action", "format");
        if (action == "validate")
        {
            var kind = node switch { JsonObject o => $"an object with {o.Count} keys", JsonArray a => $"an array of {a.Count} items", null => "null", _ => "a single value" };
            return c.WriteText("validation.txt", $"Valid JSON: {kind}.\n");
        }
        var opts = new JsonSerializerOptions(Pretty) { WriteIndented = action != "minify" };
        if (action == "format4") opts.IndentSize = 4;
        if (c.Str("sort_keys", "no") == "yes") node = SortKeys(node);
        return c.WriteText("formatted.json", (node?.ToJsonString(opts) ?? "null") + "\n");
    }

    private static JsonNode? SortKeys(JsonNode? n) => n switch
    {
        JsonObject o => new JsonObject(o.OrderBy(p => p.Key, StringComparer.Ordinal)
            .Select(p => KeyValuePair.Create(p.Key, SortKeys(p.Value?.DeepClone())))),
        JsonArray a => new JsonArray(a.Select(x => SortKeys(x?.DeepClone())).ToArray()),
        _ => n?.DeepClone(),
    };

    public static string Xml(ToolContext c)
    {
        var text = c.Required("text", "some XML").Trim();
        XDocument doc;
        try
        {
            using var reader = XmlReader.Create(new StringReader(text),
                new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            doc = XDocument.Load(reader, LoadOptions.None);
        }
        catch (XmlException ex) { throw new ToolException($"This isn't valid XML (line {ex.LineNumber}, position {ex.LinePosition}): {FirstSentence(ex.Message)}"); }
        var minify = c.Str("action", "format") == "minify";
        var sb = new StringBuilder();
        using (var w = XmlWriter.Create(sb, new XmlWriterSettings
               {
                   Indent = !minify, IndentChars = "  ", OmitXmlDeclaration = doc.Declaration is null, NewLineHandling = NewLineHandling.Replace,
               }))
            doc.Save(w);
        return c.WriteText("formatted.xml", sb.ToString().Replace("encoding=\"utf-16\"", "encoding=\"utf-8\"") + "\n");
    }

    public static string Base64(ToolContext c)
    {
        var text = c.Required("text", "the text");
        var urlSafe = c.Str("variant", "standard") == "url";
        if (c.Str("action", "encode") == "encode")
        {
            var b64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(text));
            if (urlSafe) b64 = b64.TrimEnd('=').Replace('+', '-').Replace('/', '_');
            return c.WriteText("encoded.txt", b64);
        }
        var s = new string(text.Where(ch => !char.IsWhiteSpace(ch)).ToArray());
        if (s.StartsWith("data:", StringComparison.OrdinalIgnoreCase) && s.Contains(',')) s = s[(s.IndexOf(',') + 1)..];
        s = s.Replace('-', '+').Replace('_', '/');
        s = s.PadRight(s.Length + (4 - s.Length % 4) % 4, '=');
        byte[] bytes;
        try { bytes = Convert.FromBase64String(s); }
        catch (FormatException) { throw new ToolException("This isn't valid Base64."); }
        try
        {
            var decoded = new UTF8Encoding(false, true).GetString(bytes);
            if (decoded.Any(ch => char.IsControl(ch) && ch is not ('\n' or '\r' or '\t'))) throw new DecoderFallbackException();
            return c.WriteText("decoded.txt", decoded);
        }
        catch (DecoderFallbackException)
        {
            // binary content: hand it back as a file, with a sensible extension when we recognise it
            var ext = Sniff(bytes);
            var path = c.Out("decoded" + ext);
            File.WriteAllBytes(path, bytes);
            return path;
        }
    }

    private static string Sniff(byte[] b) => b switch
    {
        [0x25, 0x50, 0x44, 0x46, ..] => ".pdf",
        [0x89, 0x50, 0x4E, 0x47, ..] => ".png",
        [0xFF, 0xD8, 0xFF, ..] => ".jpg",
        [0x47, 0x49, 0x46, ..] => ".gif",
        [0x50, 0x4B, 0x03, 0x04, ..] => ".zip",
        [0x52, 0x49, 0x46, 0x46, _, _, _, _, 0x57, 0x45, 0x42, 0x50, ..] => ".webp",
        _ => ".bin",
    };

    public static string UrlEncode(ToolContext c)
    {
        var text = c.Required("text", "the text");
        var result = c.Str("action", "encode") switch
        {
            "decode" => SafeUnescape(text),
            "encode_url" => Uri.TryCreate(text.Trim(), UriKind.Absolute, out var u) ? u.AbsoluteUri : throw new ToolException("That isn't a complete URL (it needs https:// or similar)."),
            _ => Uri.EscapeDataString(text),
        };
        return c.WriteText("result.txt", result);
    }

    private static string SafeUnescape(string s)
    {
        try { return Uri.UnescapeDataString(s.Replace('+', ' ')); }
        catch (Exception) { throw new ToolException("This text has invalid % escapes."); }
    }

    // Strongest first. SHA-2 and SHA-3 at 256 bits or more remain secure against quantum computers;
    // MD5 and SHA-1 are broken and are listed only to check old published checksums.
    private static readonly (string Name, Func<HashAlgorithm> Make, int Block, bool Legacy)[] Algos =
    [
        ("SHA-256", SHA256.Create, 64, false), ("SHA-384", SHA384.Create, 128, false), ("SHA-512", SHA512.Create, 128, false),
        ("SHA3-256", Sha3.Create256, 136, false), ("SHA3-512", Sha3.Create512, 72, false),
        ("MD5", MD5.Create, 64, true), ("SHA-1", SHA1.Create, 64, true),
    ];

    /// <summary>HMAC (RFC 2104) over any of the hashes above.</summary>
    private static byte[] Hmac(Func<HashAlgorithm> make, int block, byte[] key, byte[] data)
    {
        using var h = make();
        if (key.Length > block) key = h.ComputeHash(key);
        var ipad = new byte[block];
        var opad = new byte[block];
        for (var i = 0; i < block; i++)
        {
            var k = i < key.Length ? key[i] : (byte)0;
            ipad[i] = (byte)(k ^ 0x36);
            opad[i] = (byte)(k ^ 0x5c);
        }
        var inner = h.ComputeHash([.. ipad, .. data]);
        return h.ComputeHash([.. opad, .. inner]);
    }

    private const string LegacyNote = "  (legacy: broken, use only to check old checksums)";

    public static string HashText(ToolContext c)
    {
        var data = Encoding.UTF8.GetBytes(c.Required("text", "the text"));
        var key = c.Str("hmac_key");
        var upper = c.Str("case", "lower") == "upper";
        var sb = new StringBuilder();
        if (key.Length > 0) sb.AppendLine("HMAC with your key").AppendLine();
        var k = Encoding.UTF8.GetBytes(key);
        foreach (var (name, make, block, legacy) in Algos)
        {
            byte[] h;
            if (key.Length == 0) { using var a = make(); h = a.ComputeHash(data); }
            else h = Hmac(make, block, k, data);
            var hex = Convert.ToHexString(h);
            sb.AppendLine($"{name,-9} {(upper ? hex : hex.ToLowerInvariant())}{(legacy ? LegacyNote : "")}");
        }
        sb.AppendLine().AppendLine($"SHA-256 (Base64)  {Convert.ToBase64String(key.Length == 0 ? SHA256.HashData(data) : HMACSHA256.HashData(k, data))}");
        sb.AppendLine().AppendLine("SHA-256, SHA-512 and SHA3 are quantum-safe for integrity checks. Avoid MD5 and SHA-1 for anything new.");
        return c.WriteText("hashes.txt", sb.ToString());
    }

    public static string FileChecksum(ToolContext c)
    {
        var expected = new string(c.Str("expected").Where(char.IsAsciiLetterOrDigit).ToArray()).ToLowerInvariant();
        var sb = new StringBuilder();
        var matched = false;
        foreach (var f in c.Files)
        {
            sb.AppendLine(Path.GetFileName(f)).AppendLine($"  Size     {new FileInfo(f).Length:N0} bytes");
            foreach (var (name, make, _, legacy) in Algos)
            {
                using var fs = File.OpenRead(f);
                using var a = make();
                var hex = Convert.ToHexString(a.ComputeHash(fs)).ToLowerInvariant();
                var mark = expected.Length > 0 && hex == expected ? "   ✓ matches" : legacy ? LegacyNote : "";
                matched |= mark.StartsWith("   ✓", StringComparison.Ordinal);
                sb.AppendLine($"  {name,-9} {hex}{mark}");
            }
            sb.AppendLine();
        }
        if (expected.Length > 0)
            sb.AppendLine(matched ? "✓ The expected checksum matches." : "✗ The expected checksum does not match any of these hashes.");
        return c.WriteText("checksums.txt", sb.ToString());
    }

    public static string Uuid(ToolContext c)
    {
        var count = c.Int("count", 5, 1, 1000);
        var v7 = c.Str("version", "v4") == "v7";
        var fmt = c.Str("format", "standard");
        var ids = Enumerable.Range(0, count).Select(_ =>
        {
            var g = v7 ? Guid.CreateVersion7() : Guid.NewGuid();
            return fmt switch
            {
                "upper" => g.ToString("D").ToUpperInvariant(),
                "nohyphen" => g.ToString("N"),
                "braces" => g.ToString("B"),
                _ => g.ToString("D"),
            };
        });
        return c.WriteText("uuids.txt", string.Join("\n", ids) + "\n");
    }

    public static string Jwt(ToolContext c)
    {
        var token = c.Required("token", "a JWT").Trim();
        if (token.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)) token = token[7..].Trim();
        var parts = token.Split('.');
        if (parts.Length is < 2 or > 3) throw new ToolException("A JWT has three parts separated by dots.");
        string Part(string p, string name)
        {
            try
            {
                var s = p.Replace('-', '+').Replace('_', '/');
                s = s.PadRight(s.Length + (4 - s.Length % 4) % 4, '=');
                var json = Encoding.UTF8.GetString(Convert.FromBase64String(s));
                return ParseJson(json)?.ToJsonString(Pretty) ?? "null";
            }
            catch (Exception ex) when (ex is FormatException or ToolException)
            {
                throw new ToolException($"The {name} of this token can't be decoded.");
            }
        }
        var header = Part(parts[0], "header");
        var payload = Part(parts[1], "payload");
        var sb = new StringBuilder();
        sb.AppendLine("HEADER").AppendLine(header).AppendLine().AppendLine("PAYLOAD").AppendLine(payload).AppendLine();
        if (JsonNode.Parse(payload) is JsonObject o)
        {
            var now = DateTimeOffset.UtcNow;
            foreach (var (claim, label) in new[] { ("iat", "Issued at"), ("nbf", "Not before"), ("exp", "Expires") })
                if (o[claim] is JsonValue v && v.TryGetValue<double>(out var secs))
                {
                    var t = DateTimeOffset.FromUnixTimeSeconds((long)secs);
                    var note = claim == "exp" ? (t < now ? "  (expired)" : "  (still valid)") : "";
                    sb.AppendLine($"{label,-11} {t:yyyy-MM-dd HH:mm:ss} UTC{note}");
                }
        }
        sb.AppendLine().AppendLine("The signature is not verified: this only shows what the token contains.");
        return c.WriteText("jwt.txt", sb.ToString());
    }

    private static readonly (string Label, string Iana, string Windows)[] Zones =
    [
        ("UTC", "UTC", "UTC"), ("India (IST)", "Asia/Kolkata", "India Standard Time"),
        ("Dubai", "Asia/Dubai", "Arabian Standard Time"), ("Singapore", "Asia/Singapore", "Singapore Standard Time"),
        ("London", "Europe/London", "GMT Standard Time"), ("New York", "America/New_York", "Eastern Standard Time"),
        ("Los Angeles", "America/Los_Angeles", "Pacific Standard Time"), ("Sydney", "Australia/Sydney", "AUS Eastern Standard Time"),
    ];

    private static TimeZoneInfo? Zone(string iana, string windows)
    {
        foreach (var id in new[] { iana, windows })
            try { return TimeZoneInfo.FindSystemTimeZoneById(id); }
            catch (Exception) { /* try the other id */ }
        return null;
    }

    public static string Timestamp(ToolContext c)
    {
        var input = c.Str("value").Trim();
        DateTimeOffset t;
        if (input.Length == 0 || input.Equals("now", StringComparison.OrdinalIgnoreCase)) t = DateTimeOffset.UtcNow;
        else if (long.TryParse(input, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n))
        {
            // 10 digits: seconds, 13: milliseconds, 16: microseconds
            var digits = input.TrimStart('-').Length;
            t = digits > 14 ? DateTimeOffset.FromUnixTimeMilliseconds(n / 1000)
                : digits > 11 ? DateTimeOffset.FromUnixTimeMilliseconds(n)
                : DateTimeOffset.FromUnixTimeSeconds(n);
        }
        else if (DateTimeOffset.TryParse(input, CultureInfo.InvariantCulture,
                     DateTimeStyles.AssumeUniversal | DateTimeStyles.AllowWhiteSpaces, out var parsed)) t = parsed;
        else throw new ToolException("Enter a Unix timestamp (like 1735689600) or a date (like 2026-01-01 10:30).");
        var sb = new StringBuilder();
        sb.AppendLine($"Unix seconds       {t.ToUnixTimeSeconds()}");
        sb.AppendLine($"Unix milliseconds  {t.ToUnixTimeMilliseconds()}");
        sb.AppendLine($"ISO 8601 (UTC)     {t.UtcDateTime:yyyy-MM-ddTHH:mm:ssZ}");
        sb.AppendLine($"RFC 1123           {t.UtcDateTime:R}");
        var diff = t - DateTimeOffset.UtcNow;
        sb.AppendLine($"Relative           {Relative(diff)}").AppendLine();
        foreach (var (label, iana, win) in Zones)
            if (Zone(iana, win) is { } tz)
            {
                var local = TimeZoneInfo.ConvertTime(t, tz);
                sb.AppendLine($"{label,-14} {local:ddd, dd MMM yyyy HH:mm:ss} (UTC{local:zzz})");
            }
        return c.WriteText("timestamp.txt", sb.ToString());
    }

    private static string Relative(TimeSpan d)
    {
        var a = d.Duration();
        var s = a.TotalSeconds < 60 ? $"{a.TotalSeconds:0} seconds"
            : a.TotalMinutes < 60 ? $"{a.TotalMinutes:0} minutes"
            : a.TotalHours < 48 ? $"{a.TotalHours:0} hours"
            : a.TotalDays < 730 ? $"{a.TotalDays:0} days"
            : $"{a.TotalDays / 365.25:0.0} years";
        return a.TotalSeconds < 1 ? "now" : d < TimeSpan.Zero ? $"{s} ago" : $"in {s}";
    }

    public static string Password(ToolContext c)
    {
        var length = c.Int("length", 16, 4, 128);
        var count = c.Int("count", 5, 1, 100);
        var noAmbiguous = c.Str("ambiguous", "exclude") == "exclude";
        var sets = new List<string>();
        void Add(string opt, string chars)
        {
            if (c.Str(opt, "yes") != "yes") return;
            if (noAmbiguous) chars = new string(chars.Where(ch => !"Il1O0o|`'\"".Contains(ch)).ToArray());
            sets.Add(chars);
        }
        Add("upper", "ABCDEFGHIJKLMNOPQRSTUVWXYZ");
        Add("lower", "abcdefghijklmnopqrstuvwxyz");
        Add("digits", "0123456789");
        Add("symbols", "!@#$%^&*()-_=+[]{};:,.?/~");
        if (sets.Count == 0) throw new ToolException("Pick at least one kind of character.");
        if (length < sets.Count) length = sets.Count;
        var all = string.Concat(sets);
        var bits = length * Math.Log2(all.Length);
        var list = new List<string>();
        for (var k = 0; k < count; k++)
        {
            // one character from every chosen set, the rest from all, then shuffled
            var chars = sets.Select(s => s[RandomNumberGenerator.GetInt32(s.Length)]).ToList();
            while (chars.Count < length) chars.Add(all[RandomNumberGenerator.GetInt32(all.Length)]);
            for (var i = chars.Count - 1; i > 0; i--)
            {
                var j = RandomNumberGenerator.GetInt32(i + 1);
                (chars[i], chars[j]) = (chars[j], chars[i]);
            }
            list.Add(new string(chars.ToArray()));
        }
        var strength = bits < 40 ? "weak" : bits < 64 ? "fair" : bits < 90 ? "strong" : "very strong";
        return c.WriteText("passwords.txt", string.Join("\n", list) + $"\n\nStrength: {strength} (about {bits:0} bits each). Generated on the server and not stored.\n");
    }

    // ------------------------------------------------------------ CSV <-> JSON

    public static List<List<string>> ParseCsv(string text, char? delimiter = null)
    {
        text = text.TrimStart('﻿');
        var d = delimiter ?? GuessDelimiter(text);
        var rows = new List<List<string>>();
        var row = new List<string>();
        var field = new StringBuilder();
        var inQuotes = false;
        for (var i = 0; i < text.Length; i++)
        {
            var ch = text[i];
            if (inQuotes)
            {
                if (ch == '"' && i + 1 < text.Length && text[i + 1] == '"') { field.Append('"'); i++; }
                else if (ch == '"') inQuotes = false;
                else field.Append(ch);
            }
            else if (ch == '"' && field.Length == 0) inQuotes = true;
            else if (ch == d) { row.Add(field.ToString()); field.Clear(); }
            else if (ch is '\n' or '\r')
            {
                if (ch == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
                row.Add(field.ToString()); field.Clear();
                rows.Add(row); row = [];
            }
            else field.Append(ch);
        }
        if (field.Length > 0 || row.Count > 0) { row.Add(field.ToString()); rows.Add(row); }
        rows.RemoveAll(r => r.Count == 1 && r[0].Length == 0);
        return rows;
    }

    public static char GuessDelimiter(string text)
    {
        var head = string.Join("\n", text.Split('\n').Take(5));
        return new[] { ',', ';', '\t', '|' }.OrderByDescending(ch => head.Count(x => x == ch)).First();
    }

    private static char? Delim(ToolContext c) => c.Str("delimiter", "auto") switch
    {
        "comma" => ',', "semicolon" => ';', "tab" => '\t', "pipe" => '|', _ => null,
    };

    public static string CsvJson(ToolContext c)
    {
        var text = c.Required("text", "CSV or JSON");
        if (c.Str("action", "csv2json") == "json2csv")
        {
            var node = ParseJson(text);
            var items = node switch
            {
                JsonArray a => a.ToList(),
                JsonObject o => [o],
                _ => throw new ToolException("Use a JSON array of objects, like [{\"name\": \"A\"}, ...]."),
            };
            var keys = new List<string>();
            foreach (var it in items.OfType<JsonObject>())
                foreach (var k in it.Select(p => p.Key)) if (!keys.Contains(k)) keys.Add(k);
            if (keys.Count == 0) throw new ToolException("Use a JSON array of objects, like [{\"name\": \"A\"}, ...].");
            var d = Delim(c) ?? ',';
            var sb = new StringBuilder();
            sb.AppendLine(string.Join(d, keys.Select(k => CsvCell(k, d))));
            foreach (var it in items)
            {
                var o = it as JsonObject;
                sb.AppendLine(string.Join(d, keys.Select(k => CsvCell(o?[k] switch
                {
                    null => "",
                    JsonValue v when v.GetValueKind() == JsonValueKind.String => v.GetValue<string>(),
                    var other => other.ToJsonString(),
                }, d))));
            }
            return c.WriteText("data.csv", sb.ToString());
        }
        var rows = ParseCsv(text, Delim(c));
        if (rows.Count == 0) throw new ToolException("No rows found.");
        var header = c.Str("header", "yes") == "yes";
        var cols = header ? rows[0].Select((h, i) => h.Trim().Length > 0 ? h.Trim() : $"column{i + 1}").ToList()
            : Enumerable.Range(1, rows.Max(r => r.Count)).Select(i => $"column{i}").ToList();
        var arr = new JsonArray();
        foreach (var r in rows.Skip(header ? 1 : 0))
        {
            var o = new JsonObject();
            for (var i = 0; i < cols.Count; i++)
            {
                var v = i < r.Count ? r[i] : "";
                o[Unique(o, cols[i])] = c.Str("types", "yes") == "yes" ? Typed(v) : JsonValue.Create(v);
            }
            arr.Add(o);
        }
        return c.WriteText("data.json", arr.ToJsonString(Pretty) + "\n");
    }

    private static string Unique(JsonObject o, string key)
    {
        var k = key;
        for (var n = 2; o.ContainsKey(k); n++) k = $"{key}_{n}";
        return k;
    }

    private static JsonNode? Typed(string v)
    {
        var t = v.Trim();
        if (t.Length == 0) return JsonValue.Create(v);
        if (t is "true" or "false") return JsonValue.Create(t == "true");
        if (t == "null") return null;
        if (!(t.Length > 1 && t[0] == '0' && t[1] != '.') // keep leading-zero codes such as PIN or phone numbers as text
            && double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) && double.IsFinite(d))
            return long.TryParse(t, NumberStyles.Integer, CultureInfo.InvariantCulture, out var l) ? JsonValue.Create(l) : JsonValue.Create(d);
        return JsonValue.Create(v);
    }

    public static string CsvCell(string s, char d) =>
        s.IndexOfAny([d, '"', '\n', '\r']) >= 0 || s.StartsWith(' ') || s.EndsWith(' ') ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
}
