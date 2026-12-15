using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using SkiaSharp;

namespace AnysolSuite.Tools;

/// <summary>Image compress / resize / convert, on SkiaSharp. TIFF is read with LibTiff.Net.</summary>
public static class Images
{
    /// <summary>Loads an image with its EXIF orientation applied.</summary>
    public static SKBitmap Load(string path)
    {
        var name = Path.GetFileName(path);
        var ext = Path.GetExtension(path).ToLowerInvariant();
        if (new FileInfo(path).Length == 0) throw new ToolException($"'{name}' is not a supported image.");
        if (ext is ".tif" or ".tiff") return LoadTiff(path, name);
        using var codec = SKCodec.Create(path) ?? throw new ToolException($"'{name}' is not a supported image.");
        var info = codec.Info;
        if ((long)info.Width * info.Height > 120_000_000) throw new ToolException($"'{name}' is too large to process.");
        var bmp = SKBitmap.Decode(codec, info.WithColorType(SKColorType.Rgba8888).WithAlphaType(
            info.AlphaType == SKAlphaType.Opaque ? SKAlphaType.Opaque : SKAlphaType.Premul))
            ?? throw new ToolException($"'{name}' is not a supported image.");
        return Orient(bmp, codec.EncodedOrigin);
    }

    /// <summary>Decodes image bytes, refusing images whose pixel count would exhaust memory
    /// (a tiny compressed file can claim to be 100,000 x 100,000 pixels).</summary>
    public static SKBitmap? Decode(byte[] data, long maxPixels = 120_000_000)
    {
        using var skd = SKData.CreateCopy(data);
        using var codec = SKCodec.Create(skd);
        if (codec is null) return null;
        var info = codec.Info;
        if (info.Width <= 0 || info.Height <= 0 || (long)info.Width * info.Height > maxPixels) return null;
        return SKBitmap.Decode(codec);
    }

    private static SKBitmap LoadTiff(string path, string name)
    {
        using var tif = BitMiracle.LibTiff.Classic.Tiff.Open(path, "r")
            ?? throw new ToolException($"'{name}' is not a supported image.");
        var w = tif.GetField(BitMiracle.LibTiff.Classic.TiffTag.IMAGEWIDTH)[0].ToInt();
        var h = tif.GetField(BitMiracle.LibTiff.Classic.TiffTag.IMAGELENGTH)[0].ToInt();
        if (w <= 0 || h <= 0 || (long)w * h > 120_000_000) throw new ToolException($"'{name}' is too large to process.");
        var raster = new int[w * h];
        if (!tif.ReadRGBAImageOriented(w, h, raster, BitMiracle.LibTiff.Classic.Orientation.TOPLEFT))
            throw new ToolException($"'{name}' is not a supported image.");
        var bmp = new SKBitmap(new SKImageInfo(w, h, SKColorType.Rgba8888, SKAlphaType.Unpremul));
        var px = bmp.GetPixelSpan();
        for (var i = 0; i < raster.Length; i++)
        {
            var v = raster[i]; // ABGR packed: R in the low byte
            px[i * 4] = (byte)(v & 0xff);
            px[i * 4 + 1] = (byte)((v >> 8) & 0xff);
            px[i * 4 + 2] = (byte)((v >> 16) & 0xff);
            px[i * 4 + 3] = (byte)((v >> 24) & 0xff);
        }
        return bmp;
    }

    private static SKBitmap Orient(SKBitmap bmp, SKEncodedOrigin origin)
    {
        if (origin is SKEncodedOrigin.TopLeft or SKEncodedOrigin.Default) return bmp;
        var swap = origin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;
        var outBmp = new SKBitmap(new SKImageInfo(swap ? bmp.Height : bmp.Width, swap ? bmp.Width : bmp.Height, bmp.ColorType, bmp.AlphaType));
        float ws = bmp.Width, hs = bmp.Height;
        // x' = a*x + b*y + c ; y' = d*x + e*y + f, mapping stored pixels to display pixels
        var m = origin switch
        {
            SKEncodedOrigin.TopRight => new SKMatrix(-1, 0, ws, 0, 1, 0, 0, 0, 1),
            SKEncodedOrigin.BottomRight => new SKMatrix(-1, 0, ws, 0, -1, hs, 0, 0, 1),
            SKEncodedOrigin.BottomLeft => new SKMatrix(1, 0, 0, 0, -1, hs, 0, 0, 1),
            SKEncodedOrigin.LeftTop => new SKMatrix(0, 1, 0, 1, 0, 0, 0, 0, 1),
            SKEncodedOrigin.RightTop => new SKMatrix(0, -1, hs, 1, 0, 0, 0, 0, 1),
            SKEncodedOrigin.RightBottom => new SKMatrix(0, -1, hs, -1, 0, ws, 0, 0, 1),
            _ => new SKMatrix(0, 1, 0, -1, 0, ws, 0, 0, 1), // LeftBottom
        };
        using (var cv = new SKCanvas(outBmp))
        {
            cv.SetMatrix(m);
            cv.DrawBitmap(bmp, 0, 0);
        }
        bmp.Dispose();
        return outBmp;
    }

    private static string SrcFormat(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".png" => "png",
        ".webp" => "webp",
        _ => "jpg",
    };

    private static void Save(SKBitmap bmp, string path, string fmt, int quality)
    {
        var data = fmt switch
        {
            "png" => Render.Encode(bmp, SKEncodedImageFormat.Png, 100),
            "webp" => Render.Encode(bmp, SKEncodedImageFormat.Webp, quality),
            _ => Render.Jpeg(bmp, quality),
        };
        File.WriteAllBytes(path, data);
    }

    private static string Batch(ToolContext c, string suffix, Func<SKBitmap, string, string> fn)
    {
        var outputs = new List<string>();
        foreach (var f in c.Files)
        {
            using var img = Load(f);
            outputs.Add(fn(img, f));
        }
        return Pdf.SingleOrZip(outputs, c.Out($"images_{suffix}.zip"));
    }

    private static string Unique(ToolContext c, string name)
    {
        var path = c.Out(name);
        for (var k = 2; File.Exists(path); k++)
            path = c.Out($"{Path.GetFileNameWithoutExtension(name)}_{k}{Path.GetExtension(name)}");
        return path;
    }

    public static string Compress(ToolContext c)
    {
        var q = c.Int("quality", 70, 10, 95);
        return Batch(c, "compressed", (img, f) =>
        {
            var fmt = SrcFormat(f);
            var path = Unique(c, $"{Pdf.Stem(f)}_compressed.{fmt}");
            if (fmt == "png")
                // Lossy palette reduction is what actually shrinks PNGs.
                File.WriteAllBytes(path, Quantizer.IndexedPng(img, Math.Max(16, 256 * q / 95)));
            else Save(img, path, fmt, q);
            if (new FileInfo(path).Length >= new FileInfo(f).Length) File.Copy(f, path, overwrite: true);
            return path;
        });
    }

    public static string Resize(ToolContext c)
    {
        var byPixels = c.Str("by", "percent") == "pixels";
        int? w = null, h = null;
        double? pct = null;
        if (byPixels)
        {
            if (c.Str("width").Trim().Length > 0) w = c.Int("width", 0);
            if (c.Str("height").Trim().Length > 0) h = c.Int("height", 0);
        }
        else if (c.Str("percent").Trim().Length > 0) pct = c.Num("percent", 0, 0, 1000);
        if (w is null or 0 && h is null or 0 && pct is null or 0)
            throw new ToolException("Enter a width, a height or a percentage.");
        foreach (var v in new[] { w, h })
            if (v is not null && v is < 1 or > 20000)
                throw new ToolException("Width and height must be between 1 and 20000 pixels.");
        return Batch(c, "resized", (img, f) =>
        {
            int iw = img.Width, ih = img.Height, nw, nh;
            if (pct is > 0) (nw, nh) = ((int)Math.Round(iw * pct.Value / 100), (int)Math.Round(ih * pct.Value / 100));
            else if (w is > 0 && h is > 0) (nw, nh) = (w.Value, h.Value);
            else if (w is > 0) (nw, nh) = (w.Value, (int)Math.Round((double)ih * w.Value / iw));
            else (nw, nh) = ((int)Math.Round((double)iw * h!.Value / ih), h.Value);
            nw = Math.Max(1, nw);
            nh = Math.Max(1, nh);
            if ((long)nw * nh > 100_000_000) throw new ToolException("The resized image would be too large.");
            var fmt = SrcFormat(f);
            var path = Unique(c, $"{Pdf.Stem(f)}_{nw}x{nh}.{fmt}");
            using var resized = Render.Resize(img, nw, nh);
            Save(resized, path, fmt, 90);
            return path;
        });
    }

    public static string ConvertImage(ToolContext c)
    {
        var fmt = c.Str("to", "jpg") is "png" or "webp" ? c.Str("to") : "jpg";
        return Batch(c, fmt, (img, f) =>
        {
            var path = Unique(c, $"{Pdf.Stem(f)}.{fmt}");
            Save(img, path, fmt, 90);
            return path;
        });
    }
}

/// <summary>Median-cut colour quantization and an indexed (palette) PNG writer.</summary>
public static class Quantizer
{
    public static byte[] IndexedPng(SKBitmap src, int colors)
    {
        colors = Math.Clamp(colors, 2, 256);
        using var bmp = new SKBitmap(new SKImageInfo(src.Width, src.Height, SKColorType.Rgba8888, SKAlphaType.Unpremul));
        using (var cv = new SKCanvas(bmp))
        {
            cv.Clear(SKColors.Transparent);
            cv.DrawBitmap(src, 0, 0);
        }
        int w = bmp.Width, h = bmp.Height;
        var px = bmp.GetPixelSpan().ToArray();

        // histogram on 5-5-5 bits RGB + 3 bits alpha
        static int Key(byte r, byte g, byte b, byte a) => (r >> 3) << 13 | (g >> 3) << 8 | (b >> 3) << 3 | (a >> 5);
        var counts = new Dictionary<int, (long N, long R, long G, long B, long A)>();
        for (var i = 0; i < w * h; i++)
        {
            byte r = px[i * 4], g = px[i * 4 + 1], b = px[i * 4 + 2], a = px[i * 4 + 3];
            if (a == 0) r = g = b = 0;
            var k = Key(r, g, b, a);
            var e = counts.GetValueOrDefault(k);
            counts[k] = (e.N + 1, e.R + r, e.G + g, e.B + b, e.A + a);
        }
        var entries = counts.Select(kv => (Key: kv.Key, kv.Value.N,
            R: (double)kv.Value.R / kv.Value.N, G: (double)kv.Value.G / kv.Value.N,
            B: (double)kv.Value.B / kv.Value.N, A: (double)kv.Value.A / kv.Value.N)).ToList();

        var boxes = new List<List<(int Key, long N, double R, double G, double B, double A)>> { entries };
        while (boxes.Count < colors)
        {
            // split the box with the widest weighted range
            var bi = -1;
            double best = 0;
            var axis = 0;
            for (var k = 0; k < boxes.Count; k++)
            {
                if (boxes[k].Count < 2) continue;
                var bx = boxes[k];
                double[] ranges =
                [
                    bx.Max(e => e.R) - bx.Min(e => e.R), bx.Max(e => e.G) - bx.Min(e => e.G),
                    bx.Max(e => e.B) - bx.Min(e => e.B), bx.Max(e => e.A) - bx.Min(e => e.A),
                ];
                var ax = Array.IndexOf(ranges, ranges.Max());
                var score = ranges[ax] * Math.Sqrt(bx.Sum(e => (double)e.N));
                if (score > best) { best = score; bi = k; axis = ax; }
            }
            if (bi < 0) break;
            var box = boxes[bi];
            Func<(int Key, long N, double R, double G, double B, double A), double> sel = axis switch
            {
                0 => e => e.R, 1 => e => e.G, 2 => e => e.B, _ => e => e.A,
            };
            box.Sort((x, y) => sel(x).CompareTo(sel(y)));
            long total = box.Sum(e => e.N), acc = 0;
            var cut = 1;
            for (var k = 0; k < box.Count - 1; k++)
            {
                acc += box[k].N;
                if (acc >= total / 2) { cut = k + 1; break; }
            }
            boxes[bi] = box.GetRange(0, cut);
            boxes.Add(box.GetRange(cut, box.Count - cut));
        }
        var palette = boxes.Select(bx =>
        {
            double n = bx.Sum(e => (double)e.N);
            return (R: (byte)Math.Round(bx.Sum(e => e.R * e.N) / n), G: (byte)Math.Round(bx.Sum(e => e.G * e.N) / n),
                B: (byte)Math.Round(bx.Sum(e => e.B * e.N) / n), A: (byte)Math.Round(bx.Sum(e => e.A * e.N) / n));
        }).ToList();
        var lookup = new Dictionary<int, byte>(entries.Count);
        foreach (var e in entries)
        {
            var bestI = 0;
            var bestD = double.MaxValue;
            for (var k = 0; k < palette.Count; k++)
            {
                var p = palette[k];
                double dr = p.R - e.R, dg = p.G - e.G, db = p.B - e.B, da = p.A - e.A;
                var d = dr * dr * 0.3 + dg * dg * 0.59 + db * db * 0.11 + da * da;
                if (d < bestD) { bestD = d; bestI = k; }
            }
            lookup[e.Key] = (byte)bestI;
        }
        var raw = new byte[(w + 1) * h];
        for (var y = 0; y < h; y++)
        {
            raw[y * (w + 1)] = 0; // filter: none
            for (var x = 0; x < w; x++)
            {
                var i = y * w + x;
                byte r = px[i * 4], g = px[i * 4 + 1], b = px[i * 4 + 2], a = px[i * 4 + 3];
                if (a == 0) r = g = b = 0;
                raw[y * (w + 1) + 1 + x] = lookup[Key(r, g, b, a)];
            }
        }
        return WritePng(w, h, palette, raw);
    }

    private static byte[] WritePng(int w, int h, List<(byte R, byte G, byte B, byte A)> palette, byte[] raw)
    {
        using var ms = new MemoryStream();
        ms.Write([137, 80, 78, 71, 13, 10, 26, 10]);
        var ihdr = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(ihdr, w);
        BinaryPrimitives.WriteInt32BigEndian(ihdr.AsSpan(4), h);
        ihdr[8] = 8; // bit depth
        ihdr[9] = 3; // indexed colour
        Chunk(ms, "IHDR", ihdr);
        Chunk(ms, "PLTE", palette.SelectMany(p => new[] { p.R, p.G, p.B }).ToArray());
        var alphas = palette.Select(p => p.A).ToList();
        while (alphas.Count > 0 && alphas[^1] == 255) alphas.RemoveAt(alphas.Count - 1);
        if (alphas.Count > 0) Chunk(ms, "tRNS", alphas.ToArray());
        using (var z = new MemoryStream())
        {
            using (var zs = new ZLibStream(z, CompressionLevel.SmallestSize, leaveOpen: true)) zs.Write(raw);
            Chunk(ms, "IDAT", z.ToArray());
        }
        Chunk(ms, "IEND", []);
        return ms.ToArray();
    }

    private static readonly uint[] CrcTable = Enumerable.Range(0, 256).Select(n =>
    {
        var c = (uint)n;
        for (var k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
        return c;
    }).ToArray();

    private static void Chunk(Stream s, string type, byte[] data)
    {
        Span<byte> len = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(len, data.Length);
        s.Write(len);
        var t = Encoding.ASCII.GetBytes(type);
        s.Write(t);
        s.Write(data);
        var crc = 0xFFFFFFFFu;
        foreach (var b in t) crc = CrcTable[(crc ^ b) & 0xff] ^ (crc >> 8);
        foreach (var b in data) crc = CrcTable[(crc ^ b) & 0xff] ^ (crc >> 8);
        BinaryPrimitives.WriteUInt32BigEndian(len, crc ^ 0xFFFFFFFFu);
        s.Write(len);
    }
}
