namespace Baari.Api.Common;

/// <summary>
/// The pages people see. The Docker image has the built web app in wwwroot, so one program is the whole
/// site. During development that folder doesn't exist, and Vite serves the pages instead.
/// </summary>
public static class Pages
{
    // Everything comes from this site itself. blob: is for proofs, which are fetched with the
    // reader's token and shown from memory.
    private const string Policy =
        "default-src 'self'; img-src 'self' blob:; object-src 'none'; base-uri 'none'; form-action 'self'; frame-ancestors 'none'";

    public static void UseSafeHeaders(this WebApplication app)
    {
        if (!app.Environment.IsDevelopment()) app.UseHsts();
        app.Use((http, next) =>
        {
            var headers = http.Response.Headers;
            headers.XContentTypeOptions = "nosniff";
            headers.ContentSecurityPolicy = Policy;
            // Invite and read-only links are secrets, so other sites shouldn't learn where someone came from.
            headers["Referrer-Policy"] = "same-origin";
            return next(http);
        });
    }

    public static void MapPages(this WebApplication app)
    {
        if (!app.Environment.WebRootFileProvider.GetFileInfo("index.html").Exists) return;

        var files = new StaticFileOptions
        {
            // Names in /assets contain a hash of the contents, so browsers can keep those for good.
            OnPrepareResponse = file => file.Context.Response.Headers.CacheControl =
                file.Context.Request.Path.StartsWithSegments("/assets") ? "public, max-age=31536000, immutable" : "no-cache",
        };
        app.UseStaticFiles(files);
        // Any other address is a page of the web app, which finds out itself which one.
        app.MapFallbackToFile("index.html", files);
    }
}
