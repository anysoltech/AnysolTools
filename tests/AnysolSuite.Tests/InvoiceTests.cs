using System.Net;
using AnysolSuite.Tools;

namespace AnysolSuite.Tests;

/// <summary>GST invoice PDF, amount in words, and the protections added with it.</summary>
public class InvoiceTests(AppFactory factory) : ApiTest(factory)
{
    [Theory]
    [InlineData(0, "Rupees Zero Only")]
    [InlineData(1234.5, "Rupees One Thousand Two Hundred Thirty Four and Fifty Paise Only")]
    [InlineData(2957067, "Rupees Twenty Nine Lakh Fifty Seven Thousand Sixty Seven Only")]
    [InlineData(10000000, "Rupees One Crore Only")]
    public void Amount_in_words_uses_lakh_and_crore(double amount, string words) =>
        Assert.Equal(words, Invoice.Words((decimal)amount));

    [Theory]
    [InlineData(0.5, "0.50")]
    [InlineData(999, "999.00")]
    [InlineData(123456.78, "1,23,456.78")]
    [InlineData(-12345678.9, "-1,23,45,678.90")]
    public void Money_uses_indian_grouping(double v, string s) => Assert.Equal(s, Invoice.Money((decimal)v));

    [Fact]
    public void Totals_round_each_line()
    {
        var (taxable, tax, total) = Invoice.Totals([new(Qty: 3, Rate: 333.333m, Gst: 18), new(Qty: 1, Rate: 100, Gst: 5)]);
        Assert.Equal(1100.00m, taxable);
        Assert.Equal(180.00m + 5.00m, tax);
        Assert.Equal(1285.00m, total);
    }

    [Fact]
    public async Task Invoice_pdf_has_the_totals_worked_out_on_the_server()
    {
        const string json = """
            {"number":"A/7","date":"2026-12-19","interstate":true,
             "seller":{"name":"Anysol Technologies","gstin":"36ABCDE1234F1Z5","state":"Telangana"},
             "buyer":{"name":"Acme"},
             "items":[{"description":"Design","qty":2,"rate":1500,"gst":18,"amount":1}],"total":5}
            """;
        var pdf = await Ok(await Run("invoice-generator", [], ("invoice", json)));
        using var doc = UglyToad.PdfPig.PdfDocument.Open(pdf);
        var text = doc.GetPage(1).Text;
        Assert.Contains("Anysol Technologies", text);
        Assert.Contains("19-12-2026", text);
        Assert.Contains("IGST", text);
        Assert.Contains("3,540.00", text);
        Assert.Contains("Three Thousand Five Hundred Forty", text);
    }

    [Fact]
    public async Task Invoice_rejects_bad_input()
    {
        Assert.Contains("item", await Error(await Run("invoice-generator", [], ("invoice", """{"seller":{"name":"X"},"items":[]}""")), 400));
        Assert.Contains("business name", await Error(await Run("invoice-generator", [], ("invoice", """{"items":[{"description":"a","rate":1}]}""")), 400));
        await Error(await Run("invoice-generator", [], ("invoice", "not json")), 400);
        await Error(await Run("invoice-generator", [], ("invoice", """{"seller":{"name":"X"},"items":[{"description":"a","rate":-5}]}""")), 400);
    }

    [Fact]
    public async Task Home_page_is_precompressed_and_revalidated()
    {
        var req = new HttpRequestMessage(HttpMethod.Get, "/");
        req.Headers.TryAddWithoutValidation("Accept-Encoding", "br");
        var r = await Client.SendAsync(req);
        Assert.Equal("br", r.Content.Headers.ContentEncoding.Single());
        var tag = r.Headers.ETag!.Tag;
        var again = new HttpRequestMessage(HttpMethod.Get, "/");
        again.Headers.TryAddWithoutValidation("If-None-Match", tag);
        Assert.Equal(HttpStatusCode.NotModified, (await Client.SendAsync(again)).StatusCode);
    }

    [Fact]
    public async Task New_browser_tools_are_listed_and_served()
    {
        var cfg = await Client.GetStringAsync("/api/config");
        foreach (var (id, mode) in new[] { ("image-collage", "collage"), ("favicon-generator", "favicon"), ("image-palette", "palette"), ("screen-recorder", "screenrec"), ("typing-test", "typing"), ("invoice-generator", "invoice") })
        {
            Assert.Contains($"\"{id}\"", cfg);
            Assert.Equal(HttpStatusCode.OK, (await Client.GetAsync($"/ui/apps/{mode}.mjs")).StatusCode);
        }
        var pp = (await Client.GetAsync("/")).Headers.GetValues("Permissions-Policy").Single();
        Assert.Contains("display-capture=(self)", pp);
        Assert.Contains("camera=()", pp);
    }
}
