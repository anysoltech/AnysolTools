using AnysolSuite.Tools;
using Microsoft.AspNetCore.StaticFiles;

namespace AnysolSuite;

public sealed record AppSettings(
    string AppName, int MaxUploadMb, int MaxFiles, int MaxConcurrentJobs, string TempRoot, int StaleAfterSeconds, int RatePerMinute = 60,
    string ContactEmail = "", string GrievanceOfficer = "", string LegalAddress = "")
{
    public static AppSettings FromEnvironment()
    {
        static int Int(string name, int def) =>
            int.TryParse(Environment.GetEnvironmentVariable(name), out var v) ? v : def;
        static string Str(string name) => (Environment.GetEnvironmentVariable(name) ?? "").Trim();
        var tempBase = Environment.GetEnvironmentVariable("TEMP_DIR");
        if (string.IsNullOrWhiteSpace(tempBase)) tempBase = Path.GetTempPath();
        var root = Path.Combine(tempBase, "anysol-jobs");
        Directory.CreateDirectory(root);
        return new AppSettings(
            Environment.GetEnvironmentVariable("APP_NAME") is { Length: > 0 } n ? n : "Anysol Tools",
            Int("MAX_UPLOAD_MB", 100), Int("MAX_FILES", 30), Int("MAX_CONCURRENT_JOBS", Math.Max(2, Environment.ProcessorCount)),
            root, Int("STALE_JOB_SECONDS", 900), Math.Max(1, Int("RATE_LIMIT_PER_MINUTE", 120)),
            Str("CONTACT_EMAIL"), Str("GRIEVANCE_OFFICER"), Str("LEGAL_ADDRESS"));
    }
}

/// <summary>Runs a tool inside its own temp folder and deletes the folder afterwards.</summary>
public sealed class JobRunner(AppSettings settings, ILogger<JobRunner> log)
{
    private readonly SemaphoreSlim _slots = new(Math.Max(1, settings.MaxConcurrentJobs));
    private static readonly FileExtensionContentTypeProvider Types = new();

    private string NewWorkDir(string prefix)
    {
        var dir = Path.Combine(settings.TempRoot, $"{prefix}-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        return dir;
    }

    public static void Cleanup(string dir)
    {
        try { if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true); }
        catch { /* the sweeper retries later */ }
    }

    private static IResult Error(string msg, int status) => Results.Json(new { error = msg }, statusCode: status);

    private long Budget => settings.MaxUploadMb * 1024L * 1024L;

    private async Task<string> Save(IFormFile file, string dest, long[] budget)
    {
        budget[0] -= file.Length;
        if (budget[0] < 0) throw new ToolException($"Upload is larger than {settings.MaxUploadMb} MB.", 413);
        await using var fs = File.Create(dest);
        await file.CopyToAsync(fs);
        return dest;
    }

    public async Task<IResult> Run(ToolDef tool, HttpContext ctx)
    {
        var req = ctx.Request;
        if (req.ContentLength is long len && len > Budget + 5 * 1024 * 1024)
            return Error($"Upload is larger than {settings.MaxUploadMb} MB.", 413);
        if (!req.HasFormContentType) return Error(tool.Accept.Length > 0 ? "Please add a file." : "Please fill in the form.", 400);

        var work = NewWorkDir("job");
        try
        {
            var form = await req.ReadFormAsync(ctx.RequestAborted);
            var uploads = form.Files.GetFiles("files").ToList();
            var needsFiles = tool.Accept.Length > 0;
            if (!needsFiles) uploads.Clear(); // text-only tools take their input from the form fields
            else if (uploads.Count == 0) throw new ToolException("Please add a file.");
            if (uploads.Count > settings.MaxFiles)
                throw new ToolException($"You can upload at most {settings.MaxFiles} files at once.");
            if (!tool.Multiple && uploads.Count > 1) uploads = uploads.Take(1).ToList();

            var inDir = Path.Combine(work, "in");
            var outDir = Path.Combine(work, "out");
            Directory.CreateDirectory(inDir);
            Directory.CreateDirectory(outDir);
            var budget = new[] { Budget };
            var paths = new List<string>();
            for (var i = 0; i < uploads.Count; i++)
            {
                var name = SafeName(uploads[i].FileName);
                var ext = Path.GetExtension(name).ToLowerInvariant();
                if (!tool.Accept.Contains("*") && !tool.Accept.Contains(ext))
                    throw new ToolException($"'{name}' isn't a supported file type for {tool.Name}.");
                // keep the user's file name (for output naming) inside a numbered folder
                var folder = Path.Combine(inDir, i.ToString("000"));
                Directory.CreateDirectory(folder);
                paths.Add(await Save(uploads[i], Path.Combine(folder, name), budget));
            }

            var opts = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var (k, v) in form)
                if (k != "files") opts[k] = v.ToString();
            foreach (var o in tool.Options)
                opts.TryAdd(o.Name, o.Default);

            await _slots.WaitAsync(ctx.RequestAborted);
            string result;
            try
            {
                result = await Task.Run(() => tool.Run(new ToolContext(paths, outDir, opts)), ctx.RequestAborted);
            }
            finally { _slots.Release(); }

            ctx.Response.OnCompleted(() => { Cleanup(work); return Task.CompletedTask; });
            ctx.Response.Headers.CacheControl = "no-store";
            if (!Types.TryGetContentType(result, out var ctype)) ctype = "application/octet-stream";
            if (ctype.StartsWith("text/", StringComparison.Ordinal) || ctype is "application/json" or "application/xml")
                ctype += "; charset=utf-8";
            return Results.File(result, ctype, Path.GetFileName(result));
        }
        catch (ToolException ex)
        {
            Cleanup(work);
            return Error(ex.Message, ex.Status);
        }
        catch (OperationCanceledException)
        {
            Cleanup(work);
            return Error("The request was cancelled.", 499);
        }
        catch (Exception ex)
        {
            Cleanup(work);
            log.LogError(ex, "tool {Tool} failed", tool.Id);
            return Error("Something went wrong while processing your file.", 500);
        }
    }

    /// <summary>Read-only look at a PDF (form fields, metadata) so the UI can prefill options.</summary>
    public async Task<IResult> Inspect(HttpRequest req, Func<string, object> fn)
    {
        if (req.ContentLength is long len && len > Budget + 5 * 1024 * 1024)
            return Error($"Upload is larger than {settings.MaxUploadMb} MB.", 413);
        if (!req.HasFormContentType) return Error("Please add a file.", 400);
        var abort = req.HttpContext.RequestAborted;
        var work = NewWorkDir("inspect");
        try
        {
            var form = await req.ReadFormAsync(abort);
            var file = form.Files.GetFile("file");
            if (file is null) throw new ToolException("Please add a file.");
            var dest = await Save(file, Path.Combine(work, "in.pdf"), new[] { Budget });
            await _slots.WaitAsync(abort);
            try { return Results.Json(await Task.Run(() => fn(dest), abort)); }
            finally { _slots.Release(); }
        }
        catch (ToolException ex) { return Error(ex.Message, ex.Status); }
        catch (OperationCanceledException) { return Error("The request was cancelled.", 499); }
        catch (Exception ex)
        {
            log.LogWarning(ex, "inspect failed");
            return Error("This file could not be read.", 400);
        }
        finally { Cleanup(work); }
    }

    public static string SafeName(string? name)
    {
        name = Path.GetFileName(name ?? "file").Replace("\0", "");
        var chars = name.Select(c => char.IsLetterOrDigit(c) || "._- ()".Contains(c) ? c : '_').ToArray();
        var s = new string(chars).Trim(' ', '.');
        if (s.Length > 120) s = s[..120];
        return s.Length == 0 ? "file" : s;
    }
}

/// <summary>Browser security headers sent with every response.</summary>
public static class SecurityHeaders
{
    // Everything is served from this origin: no third-party scripts, styles, fonts or frames.
    // 'wasm-unsafe-eval' lets pdf.js run its WebAssembly decoders; inline styles are used for layout only.
    public const string Csp =
        "default-src 'self'; script-src 'self' 'wasm-unsafe-eval'; style-src 'self' 'unsafe-inline'; " +
        "img-src 'self' data: blob:; font-src 'self' data:; connect-src 'self' blob: data:; worker-src 'self' blob:; " +
        "media-src 'self' blob:; object-src 'none'; base-uri 'none'; form-action 'self'; frame-ancestors 'none'; " +
        "manifest-src 'self'";

    /// <summary>The visitor's address for rate limiting. Azure App Service's front end passes it in
    /// X-Client-IP / X-Forwarded-For (the last entry is the one the front end added); locally it is the socket address.</summary>
    public static string ClientKey(HttpContext ctx)
    {
        var h = ctx.Request.Headers;
        string? ip = h["X-Client-IP"].LastOrDefault();
        if (string.IsNullOrWhiteSpace(ip)) ip = h["X-Forwarded-For"].LastOrDefault()?.Split(',').LastOrDefault();
        ip = ip?.Trim();
        if (!string.IsNullOrEmpty(ip) && !ip.StartsWith('[') && ip.Count(ch => ch == ':') == 1) ip = ip[..ip.IndexOf(':')]; // drop ":port"
        if (string.IsNullOrEmpty(ip) || !System.Net.IPAddress.TryParse(ip.Trim('[', ']'), out _))
            ip = ctx.Connection.RemoteIpAddress?.ToString();
        return ip ?? "unknown";
    }

    public static void Apply(HttpContext ctx)
    {
        var h = ctx.Response.Headers;
        h["X-Content-Type-Options"] = "nosniff";
        h["Referrer-Policy"] = "same-origin";
        h["X-Frame-Options"] = "DENY";
        h["Content-Security-Policy"] = ctx.Request.IsHttps ? Csp + "; upgrade-insecure-requests" : Csp;
        h["Permissions-Policy"] = "camera=(), microphone=(), geolocation=(), payment=(), usb=(), serial=()";
        h["Cross-Origin-Opener-Policy"] = "same-origin";
        h["Cross-Origin-Resource-Policy"] = "same-origin";
        h["X-Permitted-Cross-Domain-Policies"] = "none";
        // Browsers only honour HSTS over HTTPS; App Service terminates TLS in front of the app and marks the request.
        if (ctx.Request.IsHttps || ctx.Request.Headers["X-Forwarded-Proto"] == "https" || ctx.Request.Headers.ContainsKey("X-ARR-SSL"))
            h["Strict-Transport-Security"] = "max-age=31536000; includeSubDomains";
    }
}

/// <summary>Safety net: removes job folders left behind by a crash or a killed worker.</summary>
public sealed class TempSweeper(AppSettings settings, ILogger<TempSweeper> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            try
            {
                var cutoff = DateTime.UtcNow.AddSeconds(-settings.StaleAfterSeconds);
                foreach (var d in Directory.EnumerateDirectories(settings.TempRoot))
                    if (Directory.GetLastWriteTimeUtc(d) < cutoff) JobRunner.Cleanup(d);
            }
            catch (Exception ex) { log.LogWarning(ex, "temp sweep failed"); }
            try { await Task.Delay(TimeSpan.FromMinutes(5), stop); } catch (TaskCanceledException) { }
        }
    }
}
