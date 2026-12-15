using PDFtoImage;
using SkiaSharp;

namespace AnysolSuite.Tools;

/// <summary>Page rendering with PDFium (through PDFtoImage) and image helpers on SkiaSharp.</summary>
public static class Render
{
    public static byte[] Bytes(string path) => File.ReadAllBytes(path);

    public static int PageCount(byte[] pdf)
    {
        try { return Conversion.GetPageCount(pdf); }
        catch (Exception) { throw new ToolException("This PDF could not be read."); }
    }

    public static void CheckPageLimit(byte[] pdf)
    {
        var n = PageCount(pdf);
        if (n > Pdf.MaxRenderPages)
            throw new ToolException($"This PDF has {n} pages; the limit is {Pdf.MaxRenderPages}.");
    }

    /// <summary>Renders page <paramref name="index"/> as a viewer shows it (crop box, /Rotate applied).</summary>
    /// The resolution is lowered for oversized pages so one page never needs more than about 50 megapixels
    /// (a PDF page can be 200 inches square, which would be 3.6 gigapixels at 300 dpi).
    public static SKBitmap Page(byte[] pdf, int index, int dpi, bool annotations = true, bool gray = false)
    {
        var (w, h) = PageSize(pdf, index);
        var px = w / 72.0 * dpi * (h / 72.0 * dpi);
        if (px > MaxPagePixels) dpi = Math.Max(10, (int)(dpi * Math.Sqrt(MaxPagePixels / px)));
        return Conversion.ToImage(pdf, index, null,
            new RenderOptions(Dpi: dpi, WithAnnotations: annotations, WithFormFill: annotations, Grayscale: gray));
    }

    public const double MaxPagePixels = 50_000_000;

    /// <summary>Size of a page in points, as displayed.</summary>
    public static (double W, double H) PageSize(byte[] pdf, int index)
    {
        var s = Conversion.GetPageSize(pdf, index);
        return (s.Width, s.Height);
    }

    /// <summary>Bounding box of non-white content as fractions of the displayed page (origin top-left).</summary>
    public static (double, double, double, double)? ContentBounds(byte[] pdf, int index)
    {
        using var bmp = Page(pdf, index, 36);
        int w = bmp.Width, h = bmp.Height, x0 = w, y0 = h, x1 = -1, y1 = -1;
        for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
            {
                var c = bmp.GetPixel(x, y);
                var lum = (c.Red * 299 + c.Green * 587 + c.Blue * 114) / 1000;
                if (lum >= 245) continue;
                if (x < x0) x0 = x;
                if (y < y0) y0 = y;
                if (x > x1) x1 = x;
                if (y > y1) y1 = y;
            }
        if (x1 < 0) return null;
        return ((double)x0 / w, (double)y0 / h, (double)(x1 + 1) / w, (double)(y1 + 1) / h);
    }

    public static byte[] Encode(SKBitmap bmp, SKEncodedImageFormat fmt, int quality)
    {
        using var img = SKImage.FromBitmap(bmp);
        using var data = img.Encode(fmt, quality);
        return data.ToArray();
    }

    public static byte[] Jpeg(SKBitmap bmp, int quality) => Encode(Opaque(bmp), SKEncodedImageFormat.Jpeg, quality);

    /// <summary>Flattens transparency onto white (JPEG has no alpha).</summary>
    public static SKBitmap Opaque(SKBitmap bmp)
    {
        if (bmp.AlphaType == SKAlphaType.Opaque) return bmp;
        var o = new SKBitmap(new SKImageInfo(bmp.Width, bmp.Height, SKColorType.Rgba8888, SKAlphaType.Premul));
        using var cv = new SKCanvas(o);
        cv.Clear(SKColors.White);
        cv.DrawBitmap(bmp, 0, 0);
        return o;
    }

    public static SKBitmap Resize(SKBitmap bmp, int w, int h) =>
        bmp.Resize(new SKImageInfo(w, h, bmp.ColorType == SKColorType.Gray8 ? SKColorType.Gray8 : SKColorType.Rgba8888,
            bmp.AlphaType == SKAlphaType.Opaque ? SKAlphaType.Opaque : SKAlphaType.Premul),
            new SKSamplingOptions(SKCubicResampler.Mitchell)) ?? throw new ToolException("The image could not be resized.");

    public static SKBitmap ToGray(SKBitmap bmp)
    {
        var g = new SKBitmap(new SKImageInfo(bmp.Width, bmp.Height, SKColorType.Gray8, SKAlphaType.Opaque));
        using var cv = new SKCanvas(g);
        cv.Clear(SKColors.White);
        using var p = new SKPaint { ColorFilter = GrayFilter() };
        cv.DrawBitmap(bmp, 0, 0, p);
        return g;
    }

    public static SKColorFilter GrayFilter() => SKColorFilter.CreateColorMatrix(
    [
        0.299f, 0.587f, 0.114f, 0, 0,
        0.299f, 0.587f, 0.114f, 0, 0,
        0.299f, 0.587f, 0.114f, 0, 0,
        0, 0, 0, 1, 0,
    ]);
}
