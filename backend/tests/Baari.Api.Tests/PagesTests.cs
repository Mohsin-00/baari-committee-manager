using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Baari.Api.Tests;

/// <summary>The built web app, served the way the Docker image does it.</summary>
public sealed class PagesTests(TestApp app) : IClassFixture<TestApp>, IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("baari-pages").FullName;

    [Fact]
    public async Task Every_address_that_is_not_a_file_or_the_api_opens_the_web_app()
    {
        await using var site = Site();
        var client = site.CreateClient();

        foreach (var address in new[] { "/", "/new", "/committees/01a2ac89-9702-7333-b069-1ca01639de88/register", "/s/G7CZ48UGAKD9WQEW" })
        {
            var page = await client.GetAsync(address, TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.OK, page.StatusCode);
            Assert.Equal("text/html", page.Content.Headers.ContentType!.MediaType);
            Assert.True(page.Headers.CacheControl!.NoCache);
        }

        var unknown = await client.GetAsync("/api/nothing-here", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        Assert.Equal("application/problem+json", unknown.Content.Headers.ContentType!.MediaType);
    }

    [Fact]
    public async Task Built_files_are_kept_by_the_browser_and_old_ones_are_not_answered_with_a_page()
    {
        await using var site = Site();
        var client = site.CreateClient();

        var script = await client.GetAsync("/assets/index-abc123.js", TestContext.Current.CancellationToken);
        Assert.Equal("text/javascript", script.Content.Headers.ContentType!.MediaType);
        Assert.Equal(TimeSpan.FromDays(365), script.Headers.CacheControl!.MaxAge);

        var manifest = await client.GetAsync("/manifest.webmanifest", TestContext.Current.CancellationToken);
        Assert.Equal("application/manifest+json", manifest.Content.Headers.ContentType!.MediaType);
        Assert.True(manifest.Headers.CacheControl!.NoCache);

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/assets/index-old.js", TestContext.Current.CancellationToken)).StatusCode);
    }

    [Fact]
    public async Task Pages_only_run_our_own_code_and_cannot_be_framed()
    {
        await using var site = Site();
        var page = await site.CreateClient().GetAsync("/", TestContext.Current.CancellationToken);

        var policy = Assert.Single(page.Headers.GetValues("Content-Security-Policy"));
        Assert.Contains("default-src 'self'", policy);
        Assert.Contains("frame-ancestors 'none'", policy);
        Assert.DoesNotContain("unsafe", policy);
        Assert.Equal("same-origin", Assert.Single(page.Headers.GetValues("Referrer-Policy")));
        Assert.Equal("nosniff", Assert.Single(page.Headers.GetValues("X-Content-Type-Options")));
    }

    private WebApplicationFactory<Program> Site()
    {
        Directory.CreateDirectory(Path.Combine(_folder, "assets"));
        File.WriteAllText(Path.Combine(_folder, "index.html"), "<!doctype html><title>Baari</title>");
        File.WriteAllText(Path.Combine(_folder, "manifest.webmanifest"), "{}");
        File.WriteAllText(Path.Combine(_folder, "assets", "index-abc123.js"), "console.log(1)");
        return app.WithWebHostBuilder(builder => builder.UseWebRoot(_folder));
    }

    public void Dispose() => Directory.Delete(_folder, recursive: true);
}
