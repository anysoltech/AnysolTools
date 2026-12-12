using System.Text.Json;
using AnysolSuite.Tools;

namespace AnysolSuite.Tests;

/// <summary>Marks drawn by the editor, crop and split-half must land where the user saw them,
/// on pages with /Rotate and with media/crop boxes that don't start at 0,0.</summary>
public class PositionTests(AppFactory factory) : ApiTest(factory)
{
    // rotated.pdf: 4 pages rotated 0/90/180/270, media box [50 100 645 942], crop box [60 110 635 932]

    private static bool Dark(SkiaSharp.SKBitmap bmp, double fx, double fy)
    {
        var p = bmp.GetPixel((int)(fx * bmp.Width), (int)(fy * bmp.Height));
        return p.Red < 80 && p.Green < 80 && p.Blue < 80;
    }

    [Fact]
    public async Task Editor_marks_land_where_drawn_on_rotated_pages()
    {
        var edits = new List<object>();
        for (var p = 0; p < 4; p++)
        {
            edits.Add(new { page = p, type = "rect", x = 0.1, y = 0.1, w = 0.2, h = 0.1, fill = "#000000" });
            edits.Add(new { page = p, type = "rect", x = 0.7, y = 0.8, w = 0.1, h = 0.1, fill = "#000000" });
        }
        var r = await Ok(await Run("edit", "r.pdf", FixtureBytes("rotated.pdf"), ("edits", JsonSerializer.Serialize(edits))));
        for (var p = 0; p < 4; p++)
        {
            using var bmp = Render.Page(r, p, 72);
            Assert.True(Dark(bmp, 0.2, 0.15), $"page {p + 1}: first box missing");
            Assert.True(Dark(bmp, 0.75, 0.85), $"page {p + 1}: second box missing");
            Assert.False(Dark(bmp, 0.5, 0.5), $"page {p + 1}: unexpected mark in the middle");
            Assert.False(Dark(bmp, 0.2, 0.85), $"page {p + 1}: box mirrored vertically");
            Assert.False(Dark(bmp, 0.75, 0.15), $"page {p + 1}: box mirrored horizontally");
        }
    }

    [Fact]
    public async Task Page_numbers_stay_at_the_bottom_of_rotated_pages()
    {
        var r = await Ok(await Run("watermark", "r.pdf", FixtureBytes("rotated.pdf"), ("text", "TOPSECRET"),
            ("opacity", "0.6"), ("angle", "0")));
        for (var p = 1; p <= 4; p++) Assert.Contains("TOPSECRET", Text(r, p));
        r = await Ok(await Run("page-numbers", "r.pdf", FixtureBytes("rotated.pdf"), ("template", "Page {n}"),
            ("position", "bottom-center")));
        using var doc = Pig(r);
        for (var p = 1; p <= 4; p++)
        {
            var page = doc.GetPage(p);
            var words = page.GetWords().Where(w => w.Text.StartsWith("Page")).ToList();
            Assert.NotEmpty(words);
        }
        // the number is near the bottom edge as displayed: render and look for ink in the last 10%
        for (var p = 0; p < 4; p++)
        {
            using var bmp = Render.Page(r, p, 72);
            var inkBottom = false;
            for (var y = (int)(bmp.Height * 0.9); y < bmp.Height && !inkBottom; y++)
                for (var x = (int)(bmp.Width * 0.3); x < bmp.Width * 0.7; x++)
                    if (bmp.GetPixel(x, y).Red < 120) { inkBottom = true; break; }
            Assert.True(inkBottom, $"page {p + 1}: no page number at the bottom");
        }
    }

    [Fact]
    public async Task Manual_crop_and_split_half_follow_the_displayed_page()
    {
        var src = FixtureBytes("rotated.pdf");
        var before = Enumerable.Range(0, 4).Select(i => Render.PageSize(src, i)).ToList();
        var r = await Ok(await Run("crop", "r.pdf", src, ("mode", "manual"), ("top", "20"), ("right", "0"), ("bottom", "0"), ("left", "0")));
        for (var i = 0; i < 4; i++)
        {
            var (w, h) = Render.PageSize(r, i);
            Assert.Equal(before[i].W, w, 1);
            Assert.Equal(before[i].H - 20 * 72 / 25.4, h, 1);
        }
        r = await Ok(await Run("split-half", "r.pdf", src, ("direction", "horizontal")));
        Assert.Equal(8, Pages(r));
        for (var i = 0; i < 4; i++)
        {
            var (w, h) = Render.PageSize(r, i * 2);
            Assert.Equal(before[i].W, w, 1);
            Assert.Equal(before[i].H / 2, h, 1);
        }
    }
}
