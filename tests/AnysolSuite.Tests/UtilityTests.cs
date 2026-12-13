using System.IO.Compression;
using System.Text;
using System.Text.Json;
using ClosedXML.Excel;
using SkiaSharp;

namespace AnysolSuite.Tests;

/// <summary>Text, developer, QR/barcode, file and calculator tools.</summary>
public class UtilityTests(AppFactory factory) : ApiTest(factory)
{
    private Task<HttpResponseMessage> Form(string tool, params (string Key, string Value)[] data) => Run(tool, [], data);

    private async Task<string> TextOf(string tool, params (string Key, string Value)[] data) =>
        Encoding.UTF8.GetString(await Ok(await Form(tool, data)));

    [Fact]
    public async Task Config_marks_text_tools_and_inline_results()
    {
        var json = JsonDocument.Parse(await Client.GetStringAsync("/api/config")).RootElement;
        var tools = json.GetProperty("tools").EnumerateArray().ToDictionary(t => t.GetProperty("id").GetString()!);
        Assert.True(tools.Count >= 70, $"{tools.Count} tools");
        Assert.Equal(0, tools["word-counter"].GetProperty("accept").GetArrayLength());
        Assert.Equal("text", tools["word-counter"].GetProperty("inline").GetString());
        Assert.Equal("textarea", tools["word-counter"].GetProperty("options")[0].GetProperty("type").GetString());
        Assert.Equal("*", tools["zip-files"].GetProperty("accept")[0].GetString());
    }

    [Fact]
    public async Task Text_tools()
    {
        var r = await Form("word-counter", ("text", "Hello world. Hello again!\n\nSecond paragraph here."));
        Assert.StartsWith("text/plain", r.Content.Headers.ContentType!.ToString());
        var wc = Encoding.UTF8.GetString(await Ok(r));
        Assert.Contains("Words:                    7", wc);
        Assert.Contains("Sentences:                3", wc);
        Assert.Contains("Paragraphs:               2", wc);
        Assert.Contains("hello", wc);
        Assert.Contains("Enter some text", await Error(await Form("word-counter", ("text", "  ")), 400));

        Assert.Equal("helloWorldFooBar", await TextOf("case-converter", ("text", "Hello world foo-bar"), ("mode", "camel")));
        Assert.Equal("hello_world_foo_bar", await TextOf("case-converter", ("text", "Hello World fooBar"), ("mode", "snake")));
        Assert.Equal("The Quick Brown", await TextOf("case-converter", ("text", "the QUICK brown"), ("mode", "title")));
        Assert.Equal("Hello. World is big.", await TextOf("case-converter", ("text", "HELLO. WORLD IS BIG."), ("mode", "sentence")));

        var diff = await TextOf("text-diff", ("text_a", "one\ntwo\nthree"), ("text_b", "one\n2\nthree\nfour"));
        Assert.Contains("1 line removed, 2 lines added.", diff);
        Assert.Contains("- two", diff);
        Assert.Contains("+ 2", diff);
        Assert.Contains("+ four", diff);
        Assert.Contains("  one", diff);
        Assert.Contains("identical", await TextOf("text-diff", ("text_a", "A b"), ("text_b", "a  b"), ("ignore_case", "yes"), ("ignore_space", "yes")));

        Assert.Equal("apple\napple\nBanana\ncherry\n", await TextOf("line-tools", ("text", "cherry\napple\nBanana\napple"), ("action", "sort")));
        Assert.Equal("b\na\n", await TextOf("line-tools", ("text", "b\na\nB\na"), ("action", "dedupe")));
        Assert.Equal("x | y\n", await TextOf("line-tools", ("text", "x\ny"), ("action", "join"), ("separator", " | ")));

        Assert.Equal("cat cat dog", await TextOf("find-replace", ("text", "Cat cat dog"), ("find", "cat"), ("replace", "cat")));
        Assert.Equal("2026-12-31", await TextOf("find-replace", ("text", "31/12/2026"), ("find", @"(\d+)/(\d+)/(\d+)"), ("replace", "$3-$2-$1"), ("regex", "yes")));
        Assert.Contains("No matches", await Error(await Form("find-replace", ("text", "abc"), ("find", "zzz")), 400));
        Assert.Contains("valid", await Error(await Form("find-replace", ("text", "abc"), ("find", "("), ("regex", "yes")), 400));

        var lorem = await TextOf("lorem-ipsum", ("count", "2"), ("unit", "paragraphs"));
        Assert.StartsWith("Lorem ipsum dolor sit amet", lorem);
        Assert.Equal(2, lorem.Trim().Split("\n\n").Length);
        Assert.Equal(7, (await TextOf("lorem-ipsum", ("count", "7"), ("unit", "words"))).Trim().Split(' ').Length);
    }

    [Fact]
    public async Task Developer_tools()
    {
        var pretty = await TextOf("json-formatter", ("text", "{\"b\":1,\"a\":[1,2],} // comment"), ("sort_keys", "yes"));
        Assert.Equal("{\n  \"a\": [\n    1,\n    2\n  ],\n  \"b\": 1\n}\n", pretty);
        Assert.Equal("{\"a\":1}\n", await TextOf("json-formatter", ("text", "{ \"a\" : 1 }"), ("action", "minify")));
        Assert.Contains("line 2", await Error(await Form("json-formatter", ("text", "{\n \"a\": }")), 400));
        Assert.Contains("Valid JSON", await TextOf("json-formatter", ("text", "[1,2]"), ("action", "validate")));

        Assert.Contains("<a>\n  <b>x</b>\n</a>", (await TextOf("xml-formatter", ("text", "<a><b>x</b></a>"))).Replace("\r\n", "\n"));
        Assert.Contains("isn't valid XML", await Error(await Form("xml-formatter", ("text", "<a><b></a>")), 400));
        await Error(await Form("xml-formatter", ("text", "<!DOCTYPE x [<!ENTITY e SYSTEM \"file:///etc/passwd\">]><x>&e;</x>")), 400);

        Assert.Equal("4pyTIEFueXNvbA==", await TextOf("base64", ("text", "✓ Anysol")));
        Assert.Equal("✓ Anysol", await TextOf("base64", ("text", "4pyTIEFueXNvbA"), ("action", "decode")));
        var bin = await Form("base64", ("text", "data:application/pdf;base64," + Convert.ToBase64String(MakePdf(1))), ("action", "decode"));
        Assert.Equal("application/pdf", bin.Content.Headers.ContentType!.MediaType);
        Assert.Equal(1, Pages(await Ok(bin)));

        Assert.Equal("a%20b%26c%3Dd", await TextOf("url-encoder", ("text", "a b&c=d")));
        Assert.Equal("a b&c=d", await TextOf("url-encoder", ("text", "a%20b%26c%3Dd"), ("action", "decode")));

        var hashes = await TextOf("hash-generator", ("text", "abc"));
        Assert.Contains("900150983cd24fb0d6963f7d28e17f72", hashes); // MD5
        Assert.Contains("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad", hashes); // SHA-256
        Assert.Contains("f7bc83f430538424b13298e6aa6fb143ef4d59a14946175997479dbc2d1a3cd8",
            await TextOf("hash-generator", ("text", "The quick brown fox jumps over the lazy dog"), ("hmac_key", "key"))); // HMAC-SHA256

        var uuids = (await TextOf("uuid-generator", ("count", "3"), ("version", "v7"))).Trim().Split('\n');
        Assert.Equal(3, uuids.Length);
        Assert.All(uuids, u => Assert.Equal('7', Guid.Parse(u).ToString()[14]));

        var jwt = "eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9.eyJzdWIiOiIxMjM0NTY3ODkwIiwibmFtZSI6IkpvaG4gRG9lIiwiaWF0IjoxNTE2MjM5MDIyfQ.SflKxwRJSMeKKF2QT4fwpMeJf36POk6yJV_adQssw5c";
        var decoded = await TextOf("jwt-decoder", ("token", "Bearer " + jwt));
        Assert.Contains("\"name\": \"John Doe\"", decoded);
        Assert.Contains("Issued at   2018-01-18 01:30:22 UTC", decoded);
        await Error(await Form("jwt-decoder", ("token", "nope")), 400);

        var ts = await TextOf("timestamp-converter", ("value", "1767225600"));
        Assert.Contains("ISO 8601 (UTC)     2026-01-01T00:00:00Z", ts);
        Assert.Contains("1767225600000", await TextOf("timestamp-converter", ("value", "2026-01-01T00:00:00Z")));
        Assert.Contains("2026-01-01T00:00:00Z", await TextOf("timestamp-converter", ("value", "1767225600000")));

        var pw = (await TextOf("password-generator", ("length", "20"), ("count", "4"), ("symbols", "no"))).Split('\n');
        Assert.All(pw.Take(4), p =>
        {
            Assert.Equal(20, p.Length);
            Assert.Matches("^[A-Za-z0-9]+$", p);
            Assert.Matches("[A-Z]", p); Assert.Matches("[a-z]", p); Assert.Matches("[0-9]", p);
        });
        await Error(await Form("password-generator", ("upper", "no"), ("lower", "no"), ("digits", "no"), ("symbols", "no")), 400);

        var asJson = await TextOf("csv-json", ("text", "name;age;pin\n\"Doe; J\";42;012345\nAnn;;1"));
        var arr = JsonDocument.Parse(asJson).RootElement;
        Assert.Equal("Doe; J", arr[0].GetProperty("name").GetString());
        Assert.Equal(42, arr[0].GetProperty("age").GetInt32());
        Assert.Equal("012345", arr[0].GetProperty("pin").GetString());
        var back = await TextOf("csv-json", ("text", asJson), ("action", "json2csv"));
        Assert.StartsWith("name,age,pin\nDoe; J,42,012345\nAnn,,1\n", back.Replace("\r\n", "\n"));
    }

    [Fact]
    public async Task Qr_code_round_trips_through_the_scanner()
    {
        var png = await Ok(await Form("qr-code", ("kind", "upi"), ("upi_id", "anysol@okaxis"), ("upi_name", "Anysol Technologies"),
            ("upi_amount", "499"), ("size", "512")));
        using (var bmp = SKBitmap.Decode(png))
        {
            Assert.InRange(bmp.Width, 400, 512);
            Assert.Equal(bmp.Width, bmp.Height);
        }
        var scanned = Encoding.UTF8.GetString(await Ok(await Run("scan-code", "qr.png", png)));
        Assert.Contains("[QR code]", scanned);
        Assert.Contains("upi://pay?pa=anysol%40okaxis&pn=Anysol%20Technologies&am=499.00&cu=INR", scanned);

        var wifi = await Ok(await Form("qr-code", ("kind", "wifi"), ("wifi_ssid", "Office;5G"), ("wifi_password", "p@ss")));
        Assert.Contains(@"WIFI:T:WPA;S:Office\;5G;P:p@ss;;", Encoding.UTF8.GetString(await Ok(await Run("scan-code", "w.png", wifi))));

        var svg = Encoding.UTF8.GetString(await Ok(await Form("qr-code", ("kind", "url"), ("url", "anysoltech.com"), ("file_format", "svg"))));
        Assert.StartsWith("<svg", svg);
        await Error(await Form("qr-code", ("kind", "wifi")), 400);
    }

    [Fact]
    public async Task Barcodes_round_trip_through_the_scanner()
    {
        foreach (var (format, value, expect, label) in new[]
                 {
                     ("code128", "ANYSOL-0001", "ANYSOL-0001", "Code 128"),
                     ("ean13", "890123456789", "8901234567890", "EAN-13"), // check digit added automatically
                     ("datamatrix", "Hello", "Hello", "Data Matrix"),
                 })
        {
            var png = await Ok(await Form("barcode", ("format", format), ("text", value)));
            var scanned = Encoding.UTF8.GetString(await Ok(await Run("scan-code", "b.png", png)));
            Assert.Contains($"[{label}]", scanned);
            Assert.Contains(expect, scanned);
        }
        Assert.Contains("EAN-13", await Error(await Form("barcode", ("format", "ean13"), ("text", "ABC")), 400));
        Assert.Contains("No QR code", await Error(await Run("scan-code", "x.jpg", MakeImage()), 400));
    }

    [Fact]
    public async Task Zip_create_list_and_extract()
    {
        var zip = await Ok(await Run("zip-files", [("a.txt", "hello"u8.ToArray()), ("a.txt", "again"u8.ToArray()), ("doc.pdf", MakePdf(1))], ("name", "bundle")));
        using (var z = new ZipArchive(new MemoryStream(zip)))
            Assert.Equal(new[] { "a (2).txt", "a.txt", "doc.pdf" }, z.Entries.Select(e => e.FullName).OrderBy(n => n));
        var list = Encoding.UTF8.GetString(await Ok(await Run("zip-contents", "bundle.zip", zip)));
        Assert.Contains("3 files", list);
        Assert.Contains("doc.pdf", list);

        var extracted = await Ok(await Run("unzip", "bundle.zip", zip));
        using (var z = new ZipArchive(new MemoryStream(extracted))) Assert.Equal(3, z.Entries.Count);

        // a single file comes back as itself; entries escaping the folder are ignored
        var ms = new MemoryStream();
        using (var z = new ZipArchive(ms, ZipArchiveMode.Create, true))
        {
            using (var w = new StreamWriter(z.CreateEntry("../evil.txt").Open())) w.Write("x");
            using (var w = new StreamWriter(z.CreateEntry("notes/readme.txt").Open())) w.Write("read me");
        }
        var single = await Run("unzip", "s.zip", ms.ToArray());
        Assert.Equal("read me", Encoding.UTF8.GetString(await Ok(single)));
        Assert.Contains("readme.txt", single.Content.Headers.ContentDisposition!.ToString());
        await Error(await Run("unzip", "bad.zip", "not a zip"u8.ToArray()), 400);
    }

    [Fact]
    public async Task File_checksum_verifies_expected_hash()
    {
        var r = Encoding.UTF8.GetString(await Ok(await Run("file-checksum", "abc.bin", "abc"u8.ToArray(),
            ("expected", "BA7816BF 8F01CFEA414140DE5DAE2223B00361A396177A9CB410FF61F20015AD"))));
        Assert.Contains("✓ The expected checksum matches.", r);
        Assert.Contains("a9993e364706816aba3e25717850c26c9cd0d89d", r); // SHA-1
    }

    [Fact]
    public async Task Csv_and_excel_convert_both_ways()
    {
        var xlsx = await Ok(await Run("csv-to-excel", "people.csv", Encoding.UTF8.GetBytes("Name,Amount,Code\nRavi,1250.5,007\n\"Lee, A\",3,10\n")));
        using (var wb = new XLWorkbook(new MemoryStream(xlsx)))
        {
            var ws = wb.Worksheet(1);
            Assert.Equal("people", ws.Name);
            Assert.Equal(1250.5, ws.Cell(2, 2).GetDouble());
            Assert.Equal("007", ws.Cell(2, 3).GetString());
            Assert.Equal("Lee, A", ws.Cell(3, 1).GetString());
            Assert.True(ws.Cell(1, 1).Style.Font.Bold);
        }
        var csv = Encoding.UTF8.GetString(await Ok(await Run("excel-to-csv", "people.xlsx", xlsx))).TrimStart('﻿');
        Assert.StartsWith("Name,Amount,Code\nRavi,1250.5,007\n\"Lee, A\",3,10", csv.Replace("\r\n", "\n"));
        await Error(await Run("excel-to-csv", "x.xlsx", "nope"u8.ToArray()), 400);
    }

    [Fact]
    public async Task Markdown_to_html()
    {
        var html = await TextOf("markdown-to-html", ("text", "# Report\n\n| a | b |\n|---|---|\n| 1 | 2 |\n\n<script>alert(1)</script>"));
        Assert.Contains("<title>Report</title>", html);
        Assert.Contains("<table>", html);
        Assert.DoesNotContain("<script>", html);
    }

    [Fact]
    public async Task Calculators()
    {
        var gst = await TextOf("gst-calculator", ("amount", "10000"), ("rate", "18"));
        Assert.Contains("₹900.00", gst);   // CGST and SGST
        Assert.Contains("₹11,800.00", gst);
        var incl = await TextOf("gst-calculator", ("amount", "118000"), ("rate", "18"), ("mode", "remove"), ("supply", "inter"));
        Assert.Contains("₹1,00,000.00", incl);
        Assert.Contains("IGST", incl);
        Assert.Contains("₹18,000.00", incl);

        var emi = await TextOf("emi-calculator", ("principal", "1000000"), ("rate", "9"), ("tenure", "5"));
        Assert.Contains("₹20,758.36", emi); // standard EMI for 10 lakh at 9% over 60 months
        Assert.Contains("   5   ", emi);

        Assert.Contains("366 days", await TextOf("date-calculator", ("date1", "2024-01-01"), ("date2", "2025-01-01")));
        Assert.Contains("1 years, 0 months, 0 days", await TextOf("date-calculator", ("date1", "01/01/2024"), ("date2", "2025-01-01")));
        Assert.Contains("Age: 30 years, 2 months, 4 days", await TextOf("date-calculator", ("mode", "age"), ("date1", "1995-03-10"), ("date2", "2025-05-14")));
        Assert.Contains("Monday, 5 January 2026", await TextOf("date-calculator", ("mode", "add"), ("date1", "2026-01-01"), ("amount", "2"), ("unit", "workdays")));
        await Error(await Form("date-calculator", ("date1", "31 Febtember")), 400);

        Assert.Contains("15% of 200 = 30", await TextOf("percentage-calculator", ("a", "15"), ("b", "200")));
        Assert.Contains("increase of 25%", await TextOf("percentage-calculator", ("mode", "change"), ("a", "80"), ("b", "100")));
        Assert.Contains("Margin 20%", await TextOf("percentage-calculator", ("mode", "margin"), ("a", "80"), ("b", "100")));

        var len = await TextOf("unit-converter", ("category", "length"), ("value", "1"), ("from_length", "mi"));
        Assert.Contains("1.609344  Kilometre", len);
        var temp = await TextOf("unit-converter", ("category", "temperature"), ("value", "100"), ("from_temperature", "c"));
        Assert.Contains("212  Fahrenheit", temp);
        var area = await TextOf("unit-converter", ("category", "area"), ("value", "1"), ("from_area", "acre"));
        Assert.Contains("100  Cent", area);
    }
}
