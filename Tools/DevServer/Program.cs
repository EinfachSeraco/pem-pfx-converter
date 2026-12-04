// Minimal web server for testing the web version locally.
// Usage: dotnet run --project Tools/DevServer -- <absolute path to Web> [test data folder]  ->  http://localhost:5173
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.FileProviders;

var webRoot = Path.GetFullPath(args[0]);
var testData = args.Length > 1 ? Path.GetFullPath(args[1]) : null;

var app = WebApplication.Create();
app.Urls.Add("http://localhost:5173");

var types = new FileExtensionContentTypeProvider();
foreach (var ext in new[] { ".pem", ".crt", ".key", ".csr" }) types.Mappings[ext] = "text/plain";
types.Mappings[".pfx"] = "application/x-pkcs12";

app.Use(async (ctx, next) => { ctx.Response.Headers.CacheControl = "no-store"; await next(); });
app.UseDefaultFiles(new DefaultFilesOptions { FileProvider = new PhysicalFileProvider(webRoot) });
app.UseStaticFiles(new StaticFileOptions { FileProvider = new PhysicalFileProvider(webRoot), ContentTypeProvider = types });

if (testData != null)
{
    // Test data under /testdata, and a POST endpoint so browser tests can save their output files.
    app.UseStaticFiles(new StaticFileOptions
    {
        FileProvider = new PhysicalFileProvider(testData), RequestPath = "/testdata",
        ContentTypeProvider = types, ServeUnknownFileTypes = true,
    });
    app.MapPost("/__save/{name}", async (string name, HttpRequest req) =>
    {
        var dir = Directory.CreateDirectory(Path.Combine(testData, "web-out")).FullName;
        await using var f = File.Create(Path.Combine(dir, Path.GetFileName(name)));
        await req.Body.CopyToAsync(f);
        return Results.Ok();
    });
}

app.Run();
