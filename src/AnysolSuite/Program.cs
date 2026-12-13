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

var app = builder.Build();
Fonts.Register();
app.UseResponseCompression();

app.Use(async (ctx, next) =>
{
    // IIS (Azure App Service on Windows) and Kestrel both honour this per-request limit;
    // web.config raises IIS's own request filtering limit to match.
    var limit = ctx.Features.Get<IHttpMaxRequestBodySizeFeature>();
    if (limit is { IsReadOnly: false }) limit.MaxRequestBodySize = (settings.MaxUploadMb + 30L) * 1024 * 1024;
    ctx.Response.Headers["X-Content-Type-Options"] = "nosniff";
    ctx.Response.Headers["Referrer-Policy"] = "same-origin";
    ctx.Response.Headers["X-Frame-Options"] = "DENY";
    await next();
});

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
app.Use(async (ctx, next) =>
{
    if (ctx.Request.Path.Value is "/" or "/index.html" && HttpMethods.IsGet(ctx.Request.Method))
    {
        ctx.Response.ContentType = "text/html; charset=utf-8";
        ctx.Response.Headers.CacheControl = "no-cache";
        await ctx.Response.WriteAsync(indexHtml);
        return;
    }
    await next();
});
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

app.MapGet("/api/config", () => Results.Json(new
{
    app_name = settings.AppName,
    max_upload_mb = settings.MaxUploadMb,
    max_files = settings.MaxFiles,
    tools = Registry.PublicList(),
}, json));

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
});

app.MapPost("/api/tools/{id}", async (string id, HttpContext ctx, JobRunner runner) =>
{
    var tool = Registry.Find(id);
    if (tool is null || !tool.IsAvailable) return Results.Json(new { error = "Unknown tool." }, statusCode: 404);
    return await runner.Run(tool, ctx);
});

app.Run();

public partial class Program { }
