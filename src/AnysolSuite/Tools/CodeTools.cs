using System.Globalization;
using System.Text;
using SkiaSharp;
using ZXing;
using ZXing.Common;
using ZXing.QrCode.Internal;

namespace AnysolSuite.Tools;

/// <summary>QR codes and barcodes (ZXing.Net), drawn with SkiaSharp or as SVG.</summary>
public static class CodeTools
{
    private static SKColor Hex(string? s, SKColor fallback) =>
        s is { Length: 7 } && s[0] == '#' && uint.TryParse(s.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var v)
            ? new SKColor((byte)(v >> 16), (byte)(v >> 8), (byte)v) : fallback;

    private static string Esc(string s) => s.Replace("\\", "\\\\").Replace(";", "\\;").Replace(",", "\\,").Replace(":", "\\:").Replace("\"", "\\\"");

    /// <summary>The text a QR code should carry for each content type.</summary>
    public static string QrPayload(ToolContext c)
    {
        string Need(string name, string what) => c.Str(name).Trim() is { Length: > 0 } v ? v : throw new ToolException($"Enter {what}.");
        return c.Str("kind", "text") switch
        {
            "url" => Need("url", "the web address") is var u && !u.Contains("://") ? "https://" + u : u,
            "wifi" => $"WIFI:T:{(c.Str("wifi_security", "WPA") is "nopass" ? "nopass" : c.Str("wifi_security", "WPA"))};S:{Esc(Need("wifi_ssid", "the network name"))};P:{Esc(c.Str("wifi_password"))};{(c.Str("wifi_hidden", "no") == "yes" ? "H:true;" : "")};",
            "email" => $"mailto:{Need("email_to", "the email address")}?subject={Uri.EscapeDataString(c.Str("email_subject"))}&body={Uri.EscapeDataString(c.Str("email_body"))}",
            "phone" => $"tel:{new string(Need("phone", "the phone number").Where(ch => char.IsDigit(ch) || ch == '+').ToArray())}",
            "sms" => $"SMSTO:{new string(Need("phone", "the phone number").Where(ch => char.IsDigit(ch) || ch == '+').ToArray())}:{c.Str("sms_body")}",
            "whatsapp" => $"https://wa.me/{new string(Need("phone", "the phone number with country code").Where(char.IsDigit).ToArray())}" +
                          (c.Str("sms_body").Length > 0 ? "?text=" + Uri.EscapeDataString(c.Str("sms_body")) : ""),
            "upi" => $"upi://pay?pa={Uri.EscapeDataString(Need("upi_id", "the UPI ID"))}&pn={Uri.EscapeDataString(c.Str("upi_name"))}" +
                     (c.Num("upi_amount", 0, 0) > 0 ? $"&am={c.Num("upi_amount", 0, 0).ToString("0.00", CultureInfo.InvariantCulture)}" : "") + "&cu=INR" +
                     (c.Str("upi_note").Length > 0 ? "&tn=" + Uri.EscapeDataString(c.Str("upi_note")) : ""),
            "vcard" => string.Join("\n",
                new[]
                {
                    "BEGIN:VCARD", "VERSION:3.0", $"FN:{Need("vc_name", "the name")}", $"N:{c.Str("vc_name")};;;;",
                    c.Str("vc_company").Length > 0 ? $"ORG:{c.Str("vc_company")}" : null,
                    c.Str("vc_title").Length > 0 ? $"TITLE:{c.Str("vc_title")}" : null,
                    c.Str("phone").Length > 0 ? $"TEL;TYPE=CELL:{c.Str("phone")}" : null,
                    c.Str("email_to").Length > 0 ? $"EMAIL:{c.Str("email_to")}" : null,
                    c.Str("url").Length > 0 ? $"URL:{c.Str("url")}" : null,
                    c.Str("vc_address").Length > 0 ? $"ADR:;;{c.Str("vc_address")};;;;" : null, "END:VCARD",
                }.Where(l => l is not null)),
            _ => c.Str("text") is { Length: > 0 } t ? t : throw new ToolException("Enter the text for the QR code."),
        };
    }

    public static string Qr(ToolContext c)
    {
        var payload = QrPayload(c);
        if (Encoding.UTF8.GetByteCount(payload) > 2900) throw new ToolException("That's too much for one QR code (about 2,900 characters at most).");
        var level = c.Str("ecc", "M") switch { "L" => ErrorCorrectionLevel.L, "Q" => ErrorCorrectionLevel.Q, "H" => ErrorCorrectionLevel.H, _ => ErrorCorrectionLevel.M };
        var hints = new Dictionary<EncodeHintType, object>
        {
            [EncodeHintType.ERROR_CORRECTION] = level, [EncodeHintType.CHARACTER_SET] = "UTF-8",
            [EncodeHintType.MARGIN] = c.Int("margin", 2, 0, 10),
        };
        BitMatrix m;
        try { m = new ZXing.QrCode.QRCodeWriter().encode(payload, BarcodeFormat.QR_CODE, 0, 0, hints); }
        catch (WriterException ex) { throw new ToolException($"The QR code couldn't be made: {ex.Message}"); }
        return Write(c, m, "qr_code", c.Int("size", 512, 128, 2048), null, 0);
    }

    public static string Barcode(ToolContext c)
    {
        var text = c.Str("text").Trim();
        if (text.Length == 0) throw new ToolException("Enter the value for the barcode.");
        var (format, name) = c.Str("format", "code128") switch
        {
            "ean13" => (BarcodeFormat.EAN_13, "EAN-13"),
            "ean8" => (BarcodeFormat.EAN_8, "EAN-8"),
            "upca" => (BarcodeFormat.UPC_A, "UPC-A"),
            "code39" => (BarcodeFormat.CODE_39, "Code 39"),
            "itf" => (BarcodeFormat.ITF, "ITF"),
            "datamatrix" => (BarcodeFormat.DATA_MATRIX, "Data Matrix"),
            "pdf417" => (BarcodeFormat.PDF_417, "PDF417"),
            _ => (BarcodeFormat.CODE_128, "Code 128"),
        };
        BitMatrix m;
        try
        {
            m = new MultiFormatWriter().encode(text, format, 0, 0,
                new Dictionary<EncodeHintType, object> { [EncodeHintType.MARGIN] = 10, [EncodeHintType.CHARACTER_SET] = "UTF-8" });
        }
        catch (Exception ex) when (ex is ArgumentException or WriterException or System.FormatException)
        {
            throw new ToolException($"That value can't be a {name} barcode. {ex.Message}");
        }
        var twoD = format is BarcodeFormat.DATA_MATRIX;
        var width = c.Int("width", 600, 150, 3000);
        var caption = c.Str("show_text", "yes") == "yes" && !twoD && format != BarcodeFormat.PDF_417 ? text : null;
        var barHeight = twoD ? 0 : c.Int("height", 160, 30, 1000);
        return Write(c, m, "barcode", width, caption, barHeight);
    }

    /// <summary>Draws a bit matrix scaled to whole pixels per module, as PNG, JPG or SVG.</summary>
    private static string Write(ToolContext c, BitMatrix m, string stem, int targetWidth, string? caption, int barHeight)
    {
        var fg = Hex(c.Str("fg", "#000000"), SKColors.Black);
        var bg = Hex(c.Str("bg", "#ffffff"), SKColors.White);
        var fmt = c.Str("file_format", "png");
        int mw = m.Width, mh = m.Height;
        var oneD = barHeight > 0 && mh <= 2; // linear barcodes come back one module tall
        var scale = Math.Max(1, targetWidth / mw);
        int W = mw * scale;
        int barsH = oneD ? barHeight : mh * scale;
        var textSize = Math.Max(12, W / 22f);
        int H = barsH + (caption is null ? 0 : (int)(textSize * 1.6));
        if (fmt == "svg")
        {
            var sb = new StringBuilder();
            sb.Append(CultureInfo.InvariantCulture, $"<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 {W} {H}\" width=\"{W}\" height=\"{H}\" shape-rendering=\"crispEdges\">");
            sb.Append(CultureInfo.InvariantCulture, $"<rect width=\"{W}\" height=\"{H}\" fill=\"#{bg.Red:x2}{bg.Green:x2}{bg.Blue:x2}\"/><path fill=\"#{fg.Red:x2}{fg.Green:x2}{fg.Blue:x2}\" d=\"");
            for (var y = 0; y < (oneD ? 1 : mh); y++)
                for (var x = 0; x < mw; x++)
                {
                    if (!m[x, y]) continue;
                    var run = 1;
                    while (x + run < mw && m[x + run, y]) run++;
                    sb.Append(CultureInfo.InvariantCulture, $"M{x * scale} {y * scale}h{run * scale}v{(oneD ? barsH : scale)}h-{run * scale}z");
                    x += run - 1;
                }
            sb.Append("\"/>");
            if (caption is not null)
                sb.Append(CultureInfo.InvariantCulture, $"<text x=\"{W / 2}\" y=\"{barsH + textSize * 1.2:0}\" font-family=\"Arial, sans-serif\" font-size=\"{textSize:0}\" text-anchor=\"middle\" fill=\"#{fg.Red:x2}{fg.Green:x2}{fg.Blue:x2}\">{System.Security.SecurityElement.Escape(caption)}</text>");
            sb.Append("</svg>\n");
            return c.WriteText($"{stem}.svg", sb.ToString());
        }
        using var bmp = new SKBitmap(new SKImageInfo(W, H, SKColorType.Rgba8888, SKAlphaType.Opaque));
        using (var cv = new SKCanvas(bmp))
        {
            cv.Clear(bg);
            using var p = new SKPaint { Color = fg, IsAntialias = false };
            for (var y = 0; y < (oneD ? 1 : mh); y++)
                for (var x = 0; x < mw; x++)
                    if (m[x, y]) cv.DrawRect(x * scale, y * scale, scale, oneD ? barsH : scale, p);
            if (caption is not null)
            {
                using var tf = SKTypeface.FromData(SKData.CreateCopy(new Fonts().GetFont("Mono")!));
                using var font = new SKFont(tf, textSize);
                using var tp = new SKPaint { Color = fg, IsAntialias = true };
                cv.DrawText(caption, W / 2f, barsH + textSize * 1.2f, SKTextAlign.Center, font, tp);
            }
        }
        var data = fmt == "jpg" ? Render.Jpeg(bmp, 95) : Render.Encode(bmp, SKEncodedImageFormat.Png, 100);
        var path = c.Out($"{stem}.{(fmt == "jpg" ? "jpg" : "png")}");
        File.WriteAllBytes(path, data);
        return path;
    }

    public static string Scan(ToolContext c)
    {
        var sb = new StringBuilder();
        var found = 0;
        foreach (var f in c.Files)
        {
            using var img = Images.Load(f);
            using var bmp = img.Width * (long)img.Height > 16_000_000
                ? Render.Resize(img, (int)(img.Width * Math.Sqrt(16e6 / img.Width / img.Height)), (int)(img.Height * Math.Sqrt(16e6 / img.Width / img.Height)))
                : img.Copy(SKColorType.Rgba8888);
            var opaque = Render.Opaque(bmp);
            var src = new RGBLuminanceSource(opaque.Bytes, opaque.Width, opaque.Height, RGBLuminanceSource.BitmapFormat.RGBA32);
            var reader = new BarcodeReaderGeneric { AutoRotate = true, Options = new DecodingOptions { TryHarder = true, TryInverted = true } };
            var results = reader.DecodeMultiple(src) ?? [];
            if (!ReferenceEquals(opaque, bmp)) opaque.Dispose();
            if (c.Files.Count > 1) sb.AppendLine($"{Path.GetFileName(f)}:");
            if (results.Length == 0) sb.AppendLine("  No QR code or barcode found.");
            foreach (var r in results)
            {
                found++;
                sb.AppendLine($"[{Pretty(r.BarcodeFormat)}]").AppendLine(r.Text).AppendLine();
            }
        }
        if (found == 0 && c.Files.Count == 1)
            throw new ToolException("No QR code or barcode was found. Try a sharper, closer photo.");
        return c.WriteText("scanned_codes.txt", sb.ToString().TrimEnd() + "\n");
    }

    private static string Pretty(BarcodeFormat f) => f switch
    {
        BarcodeFormat.QR_CODE => "QR code", BarcodeFormat.CODE_128 => "Code 128", BarcodeFormat.EAN_13 => "EAN-13",
        BarcodeFormat.EAN_8 => "EAN-8", BarcodeFormat.UPC_A => "UPC-A", BarcodeFormat.CODE_39 => "Code 39",
        BarcodeFormat.DATA_MATRIX => "Data Matrix", BarcodeFormat.PDF_417 => "PDF417", _ => f.ToString(),
    };
}
