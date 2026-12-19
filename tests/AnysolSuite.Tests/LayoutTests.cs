using System.Text.RegularExpressions;
using UglyToad.PdfPig;

namespace AnysolSuite.Tests;

/// <summary>PDF Booklet imposition and Text to PDF.</summary>
public class LayoutTests(AppFactory factory) : ApiTest(factory)
{
    private static string[] Order(PdfDocument doc, int side) =>
        doc.GetPage(side).GetWords().Where(w => Regex.IsMatch(w.Text, @"^\d+$"))
            .OrderBy(w => w.BoundingBox.Left).Select(w => w.Text).ToArray();

    [Fact]
    public async Task Booklet_puts_pages_in_fold_order()
    {
        var pdf = await Ok(await Run("booklet", "a.pdf", MakePdf(6)));
        using var doc = PdfDocument.Open(pdf);
        Assert.Equal(4, doc.NumberOfPages); // 6 pages pad to 8 = 2 sheets, 2 sides each
        Assert.True(doc.GetPage(1).Width > doc.GetPage(1).Height);
        // sheet 1: [8 blank | 1] then [2 | 7 blank]; sheet 2: [6 | 3] then [4 | 5]
        Assert.Equal(["1"], Order(doc, 1));
        Assert.Equal(["2"], Order(doc, 2));
        Assert.Equal(["6", "3"], Order(doc, 3));
        Assert.Equal(["4", "5"], Order(doc, 4));
        var rtl = await Ok(await Run("booklet", "a.pdf", MakePdf(6), ("binding", "right")));
        using var r = PdfDocument.Open(rtl);
        Assert.Equal(["3", "6"], Order(r, 3));
    }

    [Fact]
    public async Task Text_to_pdf_wraps_and_paginates()
    {
        var lines = string.Join("\n", Enumerable.Range(1, 150).Select(i => $"Row {i} " + new string('w', i % 5 == 0 ? 300 : 3)));
        var pdf = await Ok(await Run("text-to-pdf", [], ("text", lines), ("title", "Notes"), ("line_numbers", "yes"), ("font", "mono")));
        using var doc = PdfDocument.Open(pdf);
        Assert.True(doc.NumberOfPages >= 3);
        var first = doc.GetPage(1);
        Assert.Contains("Notes", first.Text);
        Assert.Contains("Row 1", first.Text);
        Assert.All(first.GetWords(), w => Assert.True(w.BoundingBox.Right <= first.Width - 40, $"'{w.Text}' runs off the page"));
        Assert.Contains("Row 150", doc.GetPage(doc.NumberOfPages).Text);
        await Error(await Run("text-to-pdf", [], ("text", "")), 400);
    }

    [Fact]
    public async Task New_calculator_and_image_tools_are_listed()
    {
        var cfg = await Client.GetStringAsync("/api/config");
        foreach (var (id, mode) in new[] { ("income-tax-calculator", "incometax"), ("fd-rd-calculator", "fdrd"), ("image-redact", "redact"), ("cron-explainer", "cron") })
        {
            Assert.Contains($"\"{id}\"", cfg);
            Assert.Equal(System.Net.HttpStatusCode.OK, (await Client.GetAsync($"/ui/apps/{mode}.mjs")).StatusCode);
        }
    }
}
