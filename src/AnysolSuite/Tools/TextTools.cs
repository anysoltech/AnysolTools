using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace AnysolSuite.Tools;

/// <summary>Text utilities: counting, case, diff, line operations, find and replace, placeholder text.</summary>
public static partial class TextTools
{
    private static readonly HashSet<string> StopWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "the", "a", "an", "and", "or", "but", "of", "to", "in", "on", "at", "for", "with", "is", "are", "was", "were",
        "be", "been", "it", "its", "this", "that", "these", "those", "as", "by", "from", "we", "you", "they", "he",
        "she", "i", "our", "your", "their", "his", "her", "not", "no", "so", "if", "then", "than", "can", "will",
        "would", "should", "could", "has", "have", "had", "do", "does", "did", "into", "about", "which", "who",
    };

    public static string WordCount(ToolContext c)
    {
        var text = c.Required("text", "some text");
        var words = WordRx().Matches(text).Select(m => m.Value).ToList();
        var chars = text.Length;
        var noSpaces = text.Count(ch => !char.IsWhiteSpace(ch));
        var sentences = SentenceRx().Matches(text).Count;
        var paragraphs = ParagraphRx().Split(text.Trim()).Count(p => p.Trim().Length > 0);
        var lines = text.Split('\n').Length;
        var sb = new StringBuilder();
        sb.AppendLine($"Words:                    {words.Count:N0}");
        sb.AppendLine($"Characters:               {chars:N0}");
        sb.AppendLine($"Characters (no spaces):   {noSpaces:N0}");
        sb.AppendLine($"Sentences:                {sentences:N0}");
        sb.AppendLine($"Paragraphs:               {paragraphs:N0}");
        sb.AppendLine($"Lines:                    {lines:N0}");
        sb.AppendLine($"Unique words:             {words.Select(w => w.ToLowerInvariant()).Distinct().Count():N0}");
        if (words.Count > 0)
            sb.AppendLine($"Average word length:      {words.Average(w => w.Length):0.0} letters");
        sb.AppendLine($"Reading time:             {Minutes(words.Count / 238.0)}");
        sb.AppendLine($"Speaking time:            {Minutes(words.Count / 150.0)}");
        var top = words.Where(w => w.Length > 2 && !StopWords.Contains(w))
            .GroupBy(w => w.ToLowerInvariant()).OrderByDescending(g => g.Count()).ThenBy(g => g.Key).Take(10).ToList();
        if (top.Count > 0)
        {
            sb.AppendLine().AppendLine("Top keywords:");
            foreach (var g in top)
                sb.AppendLine($"  {g.Key,-24} {g.Count(),5}  ({100.0 * g.Count() / words.Count:0.0}%)");
        }
        return c.WriteText("word_count.txt", sb.ToString());
    }

    private static string Minutes(double m) =>
        m < 1 ? $"{Math.Max(1, Math.Round(m * 60))} sec" : $"{Math.Floor(m)} min {Math.Round((m - Math.Floor(m)) * 60)} sec";

    public static string ChangeCase(ToolContext c)
    {
        var text = c.Required("text", "some text");
        var words = (string s) => SplitWordsRx().Matches(s).Select(m => m.Value).ToList();
        var ti = CultureInfo.InvariantCulture.TextInfo;
        string result = c.Str("mode", "upper") switch
        {
            "lower" => text.ToLowerInvariant(),
            "title" => TitleRx().Replace(text.ToLowerInvariant(), m => ti.ToUpper(m.Value[0]) + m.Value[1..]),
            "sentence" => SentenceStartRx().Replace(text.ToLowerInvariant(), m => m.Value.ToUpperInvariant()),
            "camel" => PerLine(text, l => { var w = words(l); return string.Concat(w.Select((x, i) => i == 0 ? x.ToLowerInvariant() : Cap(x))); }),
            "pascal" => PerLine(text, l => string.Concat(words(l).Select(Cap))),
            "snake" => PerLine(text, l => string.Join("_", words(l)).ToLowerInvariant()),
            "kebab" => PerLine(text, l => string.Join("-", words(l)).ToLowerInvariant()),
            "constant" => PerLine(text, l => string.Join("_", words(l)).ToUpperInvariant()),
            "alternating" => new string(text.Select((ch, i) => i % 2 == 0 ? char.ToLowerInvariant(ch) : char.ToUpperInvariant(ch)).ToArray()),
            "invert" => new string(text.Select(ch => char.IsUpper(ch) ? char.ToLowerInvariant(ch) : char.ToUpperInvariant(ch)).ToArray()),
            _ => text.ToUpperInvariant(),
        };
        return c.WriteText("converted.txt", result);
    }

    private static string Cap(string w) => w.Length == 0 ? w : char.ToUpperInvariant(w[0]) + w[1..].ToLowerInvariant();

    private static string PerLine(string text, Func<string, string> fn) =>
        string.Join("\n", text.Replace("\r\n", "\n").Split('\n').Select(fn));

    public static string Diff(ToolContext c)
    {
        var a = c.Str("text_a").Replace("\r\n", "\n");
        var b = c.Str("text_b").Replace("\r\n", "\n");
        if (a.Length == 0 && b.Length == 0) throw new ToolException("Paste the two texts to compare.");
        var ignoreCase = c.Str("ignore_case", "no") == "yes";
        var ignoreSpace = c.Str("ignore_space", "no") == "yes";
        var la = a.Split('\n');
        var lb = b.Split('\n');
        if (la.Length > 5000 || lb.Length > 5000) throw new ToolException("Compare at most 5,000 lines at a time.");
        string Key(string s)
        {
            if (ignoreSpace) s = SpaceRx().Replace(s.Trim(), " ");
            return ignoreCase ? s.ToLowerInvariant() : s;
        }
        var ka = la.Select(Key).ToArray();
        var kb = lb.Select(Key).ToArray();
        // longest common subsequence, after trimming the common head and tail
        int start = 0, endA = ka.Length, endB = kb.Length;
        while (start < endA && start < endB && ka[start] == kb[start]) start++;
        while (endA > start && endB > start && ka[endA - 1] == kb[endB - 1]) { endA--; endB--; }
        int n = endA - start, m = endB - start;
        if ((long)n * m > 9_000_000) throw new ToolException("These texts are too different to compare line by line here.");
        var lcs = new int[n + 1, m + 1];
        for (var i = n - 1; i >= 0; i--)
            for (var j = m - 1; j >= 0; j--)
                lcs[i, j] = ka[start + i] == kb[start + j] ? lcs[i + 1, j + 1] + 1 : Math.Max(lcs[i + 1, j], lcs[i, j + 1]);
        var outLines = new List<string>();
        for (var i = 0; i < start; i++) outLines.Add("  " + la[i]);
        int x = 0, y = 0, added = 0, removed = 0;
        while (x < n || y < m)
        {
            if (x < n && y < m && ka[start + x] == kb[start + y]) { outLines.Add("  " + lb[start + y]); x++; y++; }
            else if (x < n && (y == m || lcs[x + 1, y] >= lcs[x, y + 1])) { outLines.Add("- " + la[start + x]); x++; removed++; }
            else { outLines.Add("+ " + lb[start + y]); y++; added++; }
        }
        for (var i = endA; i < la.Length; i++) outLines.Add("  " + la[i]);
        var header = added + removed == 0
            ? "The texts are identical."
            : $"{removed} line{(removed == 1 ? "" : "s")} removed, {added} line{(added == 1 ? "" : "s")} added.";
        return c.WriteText("diff.txt", header + "\n\n" + string.Join("\n", outLines) + "\n");
    }

    public static string Lines(ToolContext c)
    {
        var text = c.Required("text", "some text").Replace("\r\n", "\n");
        var lines = text.Split('\n').ToList();
        if (lines.Count > 0 && lines[^1].Length == 0) lines.RemoveAt(lines.Count - 1);
        var cmp = c.Str("ignore_case", "yes") == "yes" ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        IEnumerable<string> result = c.Str("action", "sort") switch
        {
            "sort_desc" => lines.OrderByDescending(l => l, cmp),
            "sort_num" => lines.OrderBy(l => double.TryParse(NumRx().Match(l).Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : double.MaxValue).ThenBy(l => l, cmp),
            "sort_len" => lines.OrderBy(l => l.Length).ThenBy(l => l, cmp),
            "dedupe" => lines.Distinct(cmp),
            "remove_empty" => lines.Where(l => l.Trim().Length > 0),
            "trim" => lines.Select(l => l.Trim()),
            "reverse" => Enumerable.Reverse(lines),
            "shuffle" => lines.OrderBy(_ => System.Security.Cryptography.RandomNumberGenerator.GetInt32(int.MaxValue)),
            "number" => lines.Select((l, i) => $"{i + 1}. {l}"),
            "join" => [string.Join(c.Str("separator", ", ").Replace("\\n", "\n").Replace("\\t", "\t"), lines)],
            _ => lines.OrderBy(l => l, cmp),
        };
        return c.WriteText("lines.txt", string.Join("\n", result) + "\n");
    }

    public static string FindReplace(ToolContext c)
    {
        var text = c.Required("text", "some text");
        var find = c.Str("find");
        if (find.Length == 0) throw new ToolException("Enter the text to find.");
        var replace = c.Str("replace");
        var opts = RegexOptions.CultureInvariant | (c.Str("match_case", "no") == "yes" ? RegexOptions.None : RegexOptions.IgnoreCase);
        var useRegex = c.Str("regex", "no") == "yes";
        var pattern = useRegex ? find : Regex.Escape(find);
        if (c.Str("whole_word", "no") == "yes") pattern = $@"\b(?:{pattern})\b";
        Regex rx;
        try { rx = new Regex(pattern, opts, TimeSpan.FromSeconds(3)); }
        catch (ArgumentException ex) { throw new ToolException($"That pattern isn't valid: {ex.Message}"); }
        var count = 0;
        string result;
        try
        {
            result = rx.Replace(text, m =>
            {
                count++;
                return useRegex ? m.Result(replace) : replace;
            });
        }
        catch (RegexMatchTimeoutException) { throw new ToolException("That pattern took too long. Try a simpler one."); }
        if (count == 0) throw new ToolException("No matches found.");
        return c.WriteText("replaced.txt", result);
    }

    private static readonly string[] Lorem =
    ("lorem ipsum dolor sit amet consectetur adipiscing elit sed do eiusmod tempor incididunt ut labore et dolore magna " +
     "aliqua enim ad minim veniam quis nostrud exercitation ullamco laboris nisi aliquip ex ea commodo consequat duis aute " +
     "irure in reprehenderit voluptate velit esse cillum fugiat nulla pariatur excepteur sint occaecat cupidatat non " +
     "proident sunt culpa qui officia deserunt mollit anim id est laborum curabitur pretium tincidunt lacus nulla gravida " +
     "orci a odio nullam varius turpis et commodo pharetra est eros bibendum elit nec luctus magna felis sollicitudin mauris " +
     "integer in mauris eu nibh euismod gravida duis ac tellus et risus vulputate vehicula donec lobortis risus a elit etiam " +
     "tempor ut ullamcorper ligula eu tempor congue eros est euismod turpis id tincidunt sapien risus a quam maecenas " +
     "fermentum consequat mi donec fermentum pellentesque malesuada nulla a mi duis sapien sem aliquet nec commodo eget " +
     "consequat quis neque aliquam faucibus").Split(' ');

    public static string LoremIpsum(ToolContext c)
    {
        var count = c.Int("count", 3, 1, 200);
        var unit = c.Str("unit", "paragraphs");
        var rng = new Random();
        string Word() => Lorem[rng.Next(Lorem.Length)];
        string Sentence()
        {
            var w = Enumerable.Range(0, rng.Next(8, 16)).Select(_ => Word()).ToList();
            for (var i = 3; i < w.Count - 2; i += rng.Next(4, 9)) w[i] += ",";
            return Cap(string.Join(" ", w)) + ".";
        }
        string Paragraph() => string.Join(" ", Enumerable.Range(0, rng.Next(4, 8)).Select(_ => Sentence()));
        var start = c.Str("start_lorem", "yes") == "yes";
        string result = unit switch
        {
            "words" => string.Join(" ", Enumerable.Range(0, count).Select(_ => Word())),
            "sentences" => string.Join(" ", Enumerable.Range(0, count).Select(_ => Sentence())),
            _ => string.Join("\n\n", Enumerable.Range(0, count).Select(_ => Paragraph())),
        };
        if (start)
        {
            const string opening = "Lorem ipsum dolor sit amet, consectetur adipiscing elit";
            result = unit == "words"
                ? string.Join(" ", ("lorem ipsum " + result).Split(' ').Take(count))
                : opening + ", " + char.ToLowerInvariant(result[0]) + result[1..];
            if (unit == "words" && result.Length > 0) result = Cap(result[..1]) + result[1..];
        }
        return c.WriteText("lorem_ipsum.txt", result + "\n");
    }

    [GeneratedRegex(@"[\p{L}\p{N}][\p{L}\p{N}'’_-]*")]
    private static partial Regex WordRx();
    [GeneratedRegex(@"[^.!?\s][^.!?]*(?:[.!?](?!['""]?\s|$)[^.!?]*)*[.!?]?['""]?(?=\s|$)")]
    private static partial Regex SentenceRx();
    [GeneratedRegex(@"\n\s*\n")]
    private static partial Regex ParagraphRx();
    [GeneratedRegex(@"[\p{Lu}]?[\p{Ll}\p{N}]+|[\p{Lu}\p{N}]+(?![\p{Ll}])")]
    private static partial Regex SplitWordsRx();
    [GeneratedRegex(@"\b\p{L}[\p{L}'’]*")]
    private static partial Regex TitleRx();
    [GeneratedRegex(@"(^\s*\p{L})|([.!?]\s+\p{L})")]
    private static partial Regex SentenceStartRx();
    [GeneratedRegex(@"\s+")]
    private static partial Regex SpaceRx();
    [GeneratedRegex(@"-?\d+(\.\d+)?")]
    private static partial Regex NumRx();
}
