// Anysol Tools: stateless PDF, image, text, developer and everyday tools.
//
// Every request gets its own temporary folder. Uploads are streamed into it,
// processed, and the result is streamed back; the folder is deleted as soon as the
// response has been sent (or on error). No database, no persistent storage.
using System.Text.Json;
using AnysolSuite;
using AnysolSuite.Tools;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.StaticFiles;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

var builder = WebApplication.CreateBuilder(args);
var settings = AppSettings.FromEnvironment();
builder.Services.AddSingleton(settings);
builder.Services.AddSingleton<JobRunner>();
builder.Services.AddHostedService<TempSweeper>();
builder.WebHost.ConfigureKestrel(k =>
{
    k.Limits.MaxRequestBodySize = (settings.MaxUploadMb + 30L) * 1024 * 1024;
    k.AddServerHeader = false;
});
// Scripts, styles and text results are compressed on the way out (pdf.js alone shrinks from about 1.4 MB to 0.35 MB).
// Brotli/gzip at their fastest level keeps the CPU cost per request tiny; files are cached by the browser afterwards.
builder.Services.AddResponseCompression(o =>
{
    o.EnableForHttps = true;
    o.Providers.Add<Microsoft.AspNetCore.ResponseCompression.BrotliCompressionProvider>();
    o.Providers.Add<Microsoft.AspNetCore.ResponseCompression.GzipCompressionProvider>();
    o.MimeTypes = Microsoft.AspNetCore.ResponseCompression.ResponseCompressionDefaults.MimeTypes
        .Concat(["image/svg+xml", "application/wasm", "text/javascript"]);
});
builder.Services.Configure<Microsoft.AspNetCore.ResponseCompression.BrotliCompressionProviderOptions>(o => o.Level = System.IO.Compression.CompressionLevel.Fastest);
builder.Services.Configure<Microsoft.AspNetCore.ResponseCompression.GzipCompressionProviderOptions>(o => o.Level = System.IO.Compression.CompressionLevel.Fastest);
builder.Services.Configure<FormOptions>(o =>
{
    o.MultipartBodyLengthLimit = (settings.MaxUploadMb + 30L) * 1024 * 1024;
    o.ValueLengthLimit = 25 * 1024 * 1024; // the editor sends images inside a form field
    o.ValueCountLimit = 60;
});
// Per-visitor limits on the processing endpoints, so one client can't monopolise the server.
// Static files and the page itself are not limited.
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.OnRejected = async (ctx, ct) =>
    {
        if (ctx.Lease.TryGetMetadata(MetadataName.RetryAfter, out var wait))
            ctx.HttpContext.Response.Headers.RetryAfter = ((int)Math.Ceiling(wait.TotalSeconds)).ToString(System.Globalization.CultureInfo.InvariantCulture);
        await ctx.HttpContext.Response.WriteAsJsonAsync(new { error = "Too many requests. Please wait a moment and try again." }, ct);
    };
    // Tools that take a password get a much smaller bucket of their own (a tenth of the normal rate),
    // so the site can't be used to guess PDF passwords at speed.
    var slowTools = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "unlock" };
    var slowRate = Math.Max(1, settings.RatePerMinute / 12);
    o.AddPolicy("tools", ctx =>
    {
        var slow = ctx.Request.RouteValues["id"] is string tid && slowTools.Contains(tid);
        var rate = slow ? slowRate : settings.RatePerMinute;
        return RateLimitPartition.GetTokenBucketLimiter(
        SecurityHeaders.ClientKey(ctx) + (slow ? "|pw" : ""),
        _ => new TokenBucketRateLimiterOptions
        {
            TokenLimit = rate,
            TokensPerPeriod = rate,
            ReplenishmentPeriod = TimeSpan.FromMinutes(1),
            QueueLimit = 0,
            AutoReplenishment = true,
        });
    });
});

var app = builder.Build();
Fonts.Register();
app.UseResponseCompression();

app.Use(async (ctx, next) =>
{
    // IIS (Azure App Service on Windows) and Kestrel both honour this per-request limit;
    // web.config raises IIS's own request filtering limit to match.
    var limit = ctx.Features.Get<IHttpMaxRequestBodySizeFeature>();
    if (limit is { IsReadOnly: false }) limit.MaxRequestBodySize = (settings.MaxUploadMb + 30L) * 1024 * 1024;
    SecurityHeaders.Apply(ctx);
    if (ctx.Request.Path.StartsWithSegments("/api") && HttpMethods.IsPost(ctx.Request.Method) && SecurityHeaders.IsCrossSite(ctx.Request))
    {
        ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
        await ctx.Response.WriteAsJsonAsync(new { error = "This service can only be used from its own website." });
        return;
    }
    await next();
});
app.UseRateLimiter();

var types = new FileExtensionContentTypeProvider();
types.Mappings[".mjs"] = "text/javascript";
types.Mappings[".wasm"] = "application/wasm";
types.Mappings[".bcmap"] = "application/octet-stream";
types.Mappings[".pfb"] = "application/octet-stream";
types.Mappings[".icc"] = "application/vnd.iccprofile";
// Asset version: changes with every build, so browsers never mix a new page with old scripts or styles.
var assetVersion = typeof(Program).Assembly.ManifestModule.ModuleVersionId.ToString("N")[..10];
var indexPath = Path.Combine(app.Environment.WebRootPath, "index.html");
var indexHtml = File.ReadAllText(indexPath).Replace("__V__", assetVersion);
// The home page is compressed once at start-up (it changes only with a deploy), so each visit costs no CPU.
var indexRaw = System.Text.Encoding.UTF8.GetBytes(indexHtml);
var indexBr = Squeeze(indexRaw, true);
var indexGz = Squeeze(indexRaw, false);
var indexTag = $"\"{assetVersion}-i\"";
static byte[] Squeeze(byte[] data, bool br)
{
    using var ms = new MemoryStream();
    using (Stream z = br
        ? new System.IO.Compression.BrotliStream(ms, System.IO.Compression.CompressionLevel.SmallestSize, leaveOpen: true)
        : new System.IO.Compression.GZipStream(ms, System.IO.Compression.CompressionLevel.SmallestSize, leaveOpen: true))
        z.Write(data);
    return ms.ToArray();
}
app.Use(async (ctx, next) =>
{
    if (ctx.Request.Path.Value is "/" or "/index.html" && (HttpMethods.IsGet(ctx.Request.Method) || HttpMethods.IsHead(ctx.Request.Method)))
    {
        ctx.Response.ContentType = "text/html; charset=utf-8";
        ctx.Response.Headers.CacheControl = "no-cache";
        ctx.Response.Headers.ETag = indexTag;
        ctx.Response.Headers.Vary = "Accept-Encoding";
        if (ctx.Request.Headers.IfNoneMatch == indexTag) { ctx.Response.StatusCode = StatusCodes.Status304NotModified; return; }
        var accept = ctx.Request.Headers.AcceptEncoding.ToString();
        var (body, enc) = accept.Contains("br", StringComparison.OrdinalIgnoreCase) ? (indexBr, "br")
            : accept.Contains("gzip", StringComparison.OrdinalIgnoreCase) ? (indexGz, "gzip") : (indexRaw, null);
        if (enc is not null) ctx.Response.Headers.ContentEncoding = enc;
        ctx.Response.ContentLength = body.Length;
        if (HttpMethods.IsGet(ctx.Request.Method)) await ctx.Response.Body.WriteAsync(body);
        return;
    }
    await next();
});
// Versioned scripts and styles are compressed once, at the highest Brotli/gzip level, and kept in
// memory (well under 2 MB in all), so repeat requests cost no CPU and download as small as possible.
var packed = new System.Collections.Concurrent.ConcurrentDictionary<string, Lazy<Task<byte[]>>>();
var packTypes = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".js", ".mjs", ".css", ".svg", ".json", ".html", ".txt", ".map" };
async Task<byte[]> Pack(Microsoft.Extensions.FileProviders.IFileInfo file, string enc)
{
    await using var src = file.CreateReadStream();
    using var ms = new MemoryStream();
    await using (Stream z = enc == "br"
        ? new System.IO.Compression.BrotliStream(ms, System.IO.Compression.CompressionLevel.SmallestSize, leaveOpen: true)
        : new System.IO.Compression.GZipStream(ms, System.IO.Compression.CompressionLevel.SmallestSize, leaveOpen: true))
        await src.CopyToAsync(z);
    return ms.ToArray();
}
app.Use(async (ctx, next) =>
{
    var path = ctx.Request.Path.Value ?? "";
    if ((HttpMethods.IsGet(ctx.Request.Method) || HttpMethods.IsHead(ctx.Request.Method)) && ctx.Request.Query.ContainsKey("v")
        && packTypes.Contains(Path.GetExtension(path)) && !path.Contains("..", StringComparison.Ordinal))
    {
        var accept = ctx.Request.Headers.AcceptEncoding.ToString();
        var enc = accept.Contains("br", StringComparison.OrdinalIgnoreCase) ? "br"
            : accept.Contains("gzip", StringComparison.OrdinalIgnoreCase) ? "gzip" : null;
        var file = app.Environment.WebRootFileProvider.GetFileInfo(path);
        if (enc is not null && file.Exists && !file.IsDirectory && file.Length < 8 * 1024 * 1024)
        {
            var bytes = await packed.GetOrAdd(enc + path, _ => new Lazy<Task<byte[]>>(() => Pack(file, enc))).Value;
            if (!types.TryGetContentType(path, out var ctype)) ctype = "application/octet-stream";
            ctx.Response.ContentType = ctype;
            ctx.Response.Headers.ContentEncoding = enc;
            ctx.Response.Headers.Vary = "Accept-Encoding";
            ctx.Response.Headers.CacheControl = "public, max-age=31536000, immutable";
            ctx.Response.ContentLength = bytes.Length;
            if (HttpMethods.IsGet(ctx.Request.Method)) await ctx.Response.Body.WriteAsync(bytes);
            return;
        }
    }
    await next();
});
// Warm the cache for the files every visit needs, in the background, so no visitor waits for compression.
app.Lifetime.ApplicationStarted.Register(() => _ = Task.Run(async () =>
{
    foreach (var f in new[] { "/app.js", "/styles.css", "/ui/preview.mjs", "/vendor/pdfjs/pdf.min.mjs", "/vendor/pdfjs/pdf.worker.min.mjs" })
        foreach (var enc in new[] { "br", "gzip" })
        {
            var file = app.Environment.WebRootFileProvider.GetFileInfo(f);
            if (!file.Exists) continue;
            try { await packed.GetOrAdd(enc + f, _ => new Lazy<Task<byte[]>>(() => Pack(file, enc))).Value; } catch { /* served uncompressed-cached later */ }
        }
}));
app.UseStaticFiles(new StaticFileOptions
{
    ContentTypeProvider = types,
    OnPrepareResponse = sf =>
    {
        // Versioned URLs (?v=...) can be cached for good; everything else is revalidated on each visit.
        sf.Context.Response.Headers.CacheControl = sf.Context.Request.Query.ContainsKey("v")
            ? "public, max-age=31536000, immutable"
            : "no-cache";
    },
});

var json = new JsonSerializerOptions(JsonSerializerDefaults.Web);

app.MapGet("/healthz", () => Results.Json(new { status = "ok" }));

// RFC 9116: tells security researchers how to report a vulnerability.
app.MapGet("/.well-known/security.txt", (HttpContext ctx) =>
{
    var site = $"https://{ctx.Request.Host}";
    var contact = settings.ContactEmail.Length > 0 ? $"mailto:{settings.ContactEmail}" : $"{site}/#/privacy";
    var expires = DateTime.UtcNow.Date.AddDays(365).ToString("yyyy-MM-dd'T'00:00:00'Z'", System.Globalization.CultureInfo.InvariantCulture);
    return Results.Text($"Contact: {contact}\nExpires: {expires}\nPreferred-Languages: en\nPolicy: {site}/#/terms\nCanonical: {site}/.well-known/security.txt\n", "text/plain; charset=utf-8");
});
app.MapGet("/robots.txt", () => Results.Text("User-agent: *\nDisallow: /api/\n", "text/plain; charset=utf-8"));

// The tool list only changes with a deploy, so it is serialised and compressed once, and cached by
// browsers for good under the asset version (about 12 KB over the wire, then nothing on repeat visits).
var configJson = JsonSerializer.SerializeToUtf8Bytes(new
{
    app_name = settings.AppName,
    max_upload_mb = settings.MaxUploadMb,
    max_files = settings.MaxFiles,
    // shown on the Privacy, Terms and Contact pages; set in the App Service configuration
    legal = new { contact_email = settings.ContactEmail, grievance_officer = settings.GrievanceOfficer, address = settings.LegalAddress },
    tools = Registry.PublicList(),
}, json);
var configBr = new Lazy<byte[]>(() => Squeeze(configJson, true));
var configGz = new Lazy<byte[]>(() => Squeeze(configJson, false));
app.MapGet("/api/config", async (HttpContext ctx) =>
{
    var r = ctx.Response;
    r.ContentType = "application/json; charset=utf-8";
    r.Headers.CacheControl = ctx.Request.Query["v"] == assetVersion ? "public, max-age=31536000, immutable" : "no-cache";
    r.Headers.ETag = $"\"{assetVersion}\"";
    r.Headers.Vary = "Accept-Encoding";
    if (ctx.Request.Headers.IfNoneMatch == $"\"{assetVersion}\"") { r.StatusCode = StatusCodes.Status304NotModified; return; }
    var accept = ctx.Request.Headers.AcceptEncoding.ToString();
    var body = configJson;
    if (accept.Contains("br", StringComparison.OrdinalIgnoreCase)) { r.Headers.ContentEncoding = "br"; body = configBr.Value; }
    else if (accept.Contains("gzip", StringComparison.OrdinalIgnoreCase)) { r.Headers.ContentEncoding = "gzip"; body = configGz.Value; }
    r.ContentLength = body.Length;
    await r.Body.WriteAsync(body);
});

app.MapPost("/api/inspect/{what}", async (string what, HttpRequest req, JobRunner runner) =>
{
    Func<string, object>? fn = what switch
    {
        "form-fields" => p => new { fields = Forms.ReadFields(p) },
        "metadata" => p => Security.ReadMetadata(p),
        _ => null,
    };
    if (fn is null) return Results.Json(new { error = "Unknown inspector." }, statusCode: 404);
    return await runner.Inspect(req, fn);
}).RequireRateLimiting("tools");

app.MapPost("/api/tools/{id}", async (string id, HttpContext ctx, JobRunner runner) =>
{
    var tool = Registry.Find(id);
    if (tool is null || !tool.IsAvailable) return Results.Json(new { error = "Unknown tool." }, statusCode: 404);
    return await runner.Run(tool, ctx);
}).RequireRateLimiting("tools");

app.Run();

public partial class Program { }
