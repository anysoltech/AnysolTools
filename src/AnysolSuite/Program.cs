// Anysol Suite: stateless PDF and image tools.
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
builder.WebHost.ConfigureKestrel(k => k.Limits.MaxRequestBodySize = (settings.MaxUploadMb + 30L) * 1024 * 1024);
builder.Services.Configure<FormOptions>(o =>
{
    o.MultipartBodyLengthLimit = (settings.MaxUploadMb + 30L) * 1024 * 1024;
    o.ValueLengthLimit = 25 * 1024 * 1024; // the editor sends images inside a form field
    o.ValueCountLimit = 60;
});

var app = builder.Build();
Fonts.Register();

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
app.UseDefaultFiles();
app.UseStaticFiles(new StaticFileOptions { ContentTypeProvider = types });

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
