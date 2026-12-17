using System.Buffers.Binary;
using System.Text;
using AnysolSuite.Tools;
using Microsoft.AspNetCore.Http;

namespace AnysolSuite.Tests;

/// <summary>Security headers, quantum-safe hashes and limits on hostile inputs.</summary>
public class SecurityTests(AppFactory factory) : ApiTest(factory)
{
    [Fact]
    public async Task Every_response_carries_the_security_headers()
    {
        foreach (var url in new[] { "/", "/api/config", "/app.js" })
        {
            var r = await Client.GetAsync(url);
            var csp = string.Join(" ", r.Headers.GetValues("Content-Security-Policy"));
            Assert.Contains("default-src 'self'", csp);
            Assert.Contains("frame-ancestors 'none'", csp);
            Assert.Contains("object-src 'none'", csp);
            Assert.DoesNotContain("unsafe-eval'", csp.Replace("wasm-unsafe-eval'", ""));
            Assert.Equal("nosniff", r.Headers.GetValues("X-Content-Type-Options").Single());
            Assert.Equal("same-origin", r.Headers.GetValues("Cross-Origin-Opener-Policy").Single());
            Assert.Contains("camera=()", r.Headers.GetValues("Permissions-Policy").Single());
            Assert.False(r.Headers.Contains("Server"));
        }
        var https = new HttpRequestMessage(HttpMethod.Get, "/healthz");
        https.Headers.Add("X-Forwarded-Proto", "https");
        Assert.Contains("max-age=", (await Client.SendAsync(https)).Headers.GetValues("Strict-Transport-Security").Single());
    }

    [Fact]
    public async Task Quantum_safe_tools_run_in_the_browser()
    {
        var cfg = await Client.GetStringAsync("/api/config");
        foreach (var id in new[] { "pq-encrypt", "pq-sign", "password-strength" }) Assert.Contains($"\"{id}\"", cfg);
        var lib = await Client.GetAsync("/vendor/noble/pq.min.mjs");
        Assert.Equal("text/javascript", lib.Content.Headers.ContentType?.MediaType);
        Assert.Contains("ml_dsa65", await lib.Content.ReadAsStringAsync());
        await Error(await Run("pq-encrypt", [], ("text", "x")), 400);
    }

    [Fact]
    public async Task Uploads_must_really_be_the_file_type_they_claim()
    {
        var msg = await Error(await Run("compress", "fake.pdf", Encoding.ASCII.GetBytes("MZ this is not a pdf")), 400);
        Assert.Contains("doesn't look like a real PDF", msg);
        await Error(await Run("compress-image", "fake.png", Encoding.ASCII.GetBytes("<script>alert(1)</script>")), 400);
    }

    [Fact]
    public async Task Other_websites_cannot_call_the_api()
    {
        var req = new HttpRequestMessage(HttpMethod.Post, "/api/tools/word-counter") { Content = new MultipartFormDataContent { { new StringContent("hi"), "text" } } };
        req.Headers.Add("Origin", "https://evil.example");
        Assert.Equal(System.Net.HttpStatusCode.Forbidden, (await Client.SendAsync(req)).StatusCode);
        var site = new HttpRequestMessage(HttpMethod.Post, "/api/tools/word-counter") { Content = new MultipartFormDataContent { { new StringContent("hi"), "text" } } };
        site.Headers.Add("Sec-Fetch-Site", "cross-site");
        Assert.Equal(System.Net.HttpStatusCode.Forbidden, (await Client.SendAsync(site)).StatusCode);
        var same = new HttpRequestMessage(HttpMethod.Post, "/api/tools/word-counter") { Content = new MultipartFormDataContent { { new StringContent("hi there"), "text" } } };
        same.Headers.Add("Origin", Client.BaseAddress!.GetLeftPart(UriPartial.Authority));
        same.Headers.Add("Sec-Fetch-Site", "same-origin");
        Assert.True((await Client.SendAsync(same)).IsSuccessStatusCode);
    }

    [Fact]
    public async Task Config_is_cached_under_the_asset_version_and_security_txt_is_published()
    {
        var page = await Client.GetStringAsync("/");
        var v = System.Text.RegularExpressions.Regex.Match(page, "asset-version\" content=\"([^\"]+)").Groups[1].Value;
        var r = await Client.GetAsync($"/api/config?v={v}");
        Assert.Contains("immutable", r.Headers.CacheControl?.ToString());
        Assert.Equal("no-cache", (await Client.GetAsync("/api/config")).Headers.CacheControl?.ToString());
        var txt = await Client.GetStringAsync("/.well-known/security.txt");
        Assert.Contains("Contact: ", txt);
        Assert.Contains("Expires: ", txt);
    }

    [Fact]
    public void Client_address_comes_from_the_front_end_headers()
    {
        static string Key(params (string, string)[] headers)
        {
            var ctx = new DefaultHttpContext();
            ctx.Connection.RemoteIpAddress = System.Net.IPAddress.Parse("10.0.0.1");
            foreach (var (k, v) in headers) ctx.Request.Headers[k] = v;
            return SecurityHeaders.ClientKey(ctx);
        }
        Assert.Equal("10.0.0.1", Key());
        Assert.Equal("203.0.113.7", Key(("X-Client-IP", "203.0.113.7")));
        Assert.Equal("198.51.100.2", Key(("X-Forwarded-For", "1.2.3.4, 198.51.100.2:51544")));
        Assert.Equal("10.0.0.1", Key(("X-Forwarded-For", "not-an-ip")));
    }

    [Theory]
    [InlineData("abc", 256, "3a985da74fe225b2045c172d6bd390bd855f086e3e9d525b46bfe24511431532")]
    [InlineData("abc", 512, "b751850b1a57168a5693cd924b6b096e08f621827444f70d884f5d0240d2712e10e116e9192af3c91a7ec57647e3934057340b4cf408d5a56592f8274eec53f0")]
    [InlineData("", 256, "a7ffc6f8bf1ed76651c14756a061d662f580ff4de43b49fa82d80a4b80f8434a")]
    public void Sha3_matches_the_FIPS_202_vectors(string text, int bits, string hex)
    {
        using var h = Sha3.Managed(bits);
        Assert.Equal(hex, Convert.ToHexString(h.ComputeHash(Encoding.ASCII.GetBytes(text))).ToLowerInvariant());
    }

    [Fact]
    public void Sha3_handles_input_across_many_blocks_and_odd_chunks()
    {
        var million = Enumerable.Repeat((byte)'a', 1_000_000).ToArray();
        using var h = Sha3.Managed(256);
        Assert.Equal("5c8875ae474a3634ba4fd55ec85bffd661f32aca75c6d699d0cdcb6c115891c1",
            Convert.ToHexString(h.ComputeHash(new MemoryStream(million))).ToLowerInvariant());
        using var h2 = Sha3.Managed(256);
        for (var i = 0; i < million.Length;) { var n = Math.Min(997, million.Length - i); h2.TransformBlock(million, i, n, null, 0); i += n; }
        h2.TransformFinalBlock([], 0, 0);
        Assert.Equal("5c8875ae474a3634ba4fd55ec85bffd661f32aca75c6d699d0cdcb6c115891c1", Convert.ToHexString(h2.Hash!).ToLowerInvariant());
        using var h3 = Sha3.Managed(256); // exactly one rate-sized block
        Assert.Equal("5bc276bac9c582508b8fa9b3949e7ed9b6e584ee4d2925b29a426b9931ba1486",
            Convert.ToHexString(h3.ComputeHash(Enumerable.Repeat((byte)'x', 136).ToArray())).ToLowerInvariant());
    }

    [Fact]
    public async Task Hash_tools_include_SHA3_and_mark_MD5_as_legacy()
    {
        var text = Encoding.UTF8.GetString(await Ok(await Run("hash-generator", [], ("text", "abc"))));
        Assert.Contains("3a985da74fe225b2045c172d6bd390bd855f086e3e9d525b46bfe24511431532", text);
        Assert.Contains(text.Split('\n'), l => l.StartsWith("MD5") && l.Contains("legacy"));
        var mac = Encoding.UTF8.GetString(await Ok(await Run("hash-generator", [],
            ("text", "Sample message for keylen<blocklen"), ("hmac_key", Encoding.Latin1.GetString(Enumerable.Range(0, 32).Select(i => (byte)i).ToArray())))));
        Assert.Contains("4fe8e202c4f058e8dddc23d8c34e467343e23555e24fc2f025d598f558f67205", mac); // NIST HMAC-SHA3-256
    }

    [Fact]
    public void Images_claiming_huge_dimensions_are_refused()
    {
        Assert.Null(Images.Decode(Png(60_000, 60_000)));
        Assert.NotNull(Images.Decode(Png(4, 4)));
    }

    [Fact]
    public async Task Short_pdf_passwords_are_refused()
    {
        await Error(await Run("protect", "a.pdf", MakePdf(1), ("password", "abc12")), 400);
    }

    private static uint Crc(byte[] data)
    {
        var c = 0xFFFFFFFFu;
        foreach (var b in data)
        {
            c ^= b;
            for (var k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
        }
        return ~c;
    }

    /// <summary>A valid grayscale PNG of the given size whose pixel data is all zero.</summary>
    private static byte[] Png(int w, int h)
    {
        var ms = new MemoryStream();
        ms.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        void Chunk(string type, byte[] data)
        {
            Span<byte> len = stackalloc byte[4];
            BinaryPrimitives.WriteInt32BigEndian(len, data.Length);
            ms.Write(len);
            var body = Encoding.ASCII.GetBytes(type).Concat(data).ToArray();
            ms.Write(body);
            BinaryPrimitives.WriteUInt32BigEndian(len, Crc(body));
            ms.Write(len);
        }
        var ihdr = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(ihdr, w);
        BinaryPrimitives.WriteInt32BigEndian(ihdr.AsSpan(4), h);
        ihdr[8] = 8; // bit depth, colour type 0 (gray)
        Chunk("IHDR", ihdr);
        var raw = new MemoryStream();
        using (var z = new System.IO.Compression.ZLibStream(raw, System.IO.Compression.CompressionLevel.SmallestSize, true))
            if ((long)w * h < 1_000_000) z.Write(new byte[(w + 1) * h]);
            else z.Write(new byte[w + 1]);
        Chunk("IDAT", raw.ToArray());
        Chunk("IEND", []);
        return ms.ToArray();
    }
}
