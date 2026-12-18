using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Server.Tests;

/// <summary>更新版本後，瀏覽器不能繼續使用快取裡的舊版首頁。</summary>
public sealed class StaticFileCachingTests : IDisposable
{
    private readonly DirectoryInfo _webRoot = Directory.CreateTempSubdirectory("guess-name-wwwroot-");
    private readonly WebApplicationFactory<Program> _factory;

    public StaticFileCachingTests()
    {
        File.WriteAllText(Path.Combine(_webRoot.FullName, "index.html"), "<!doctype html>");
        Directory.CreateDirectory(Path.Combine(_webRoot.FullName, "assets"));
        File.WriteAllText(Path.Combine(_webRoot.FullName, "assets", "index-abc123.js"), "");
        _factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(b => b.UseWebRoot(_webRoot.FullName));
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/index.html")]
    public async Task Index_page_must_be_revalidated(string path)
    {
        var response = await _factory.CreateClient().GetAsync(path);

        response.EnsureSuccessStatusCode();
        Assert.True(response.Headers.CacheControl!.NoCache);
        Assert.NotNull(response.Headers.ETag);
    }

    [Fact]
    public async Task Hashed_assets_are_cached_for_a_year()
    {
        var response = await _factory.CreateClient().GetAsync("/assets/index-abc123.js");

        response.EnsureSuccessStatusCode();
        Assert.Equal("public, max-age=31536000, immutable", response.Headers.CacheControl!.ToString());
    }

    public void Dispose()
    {
        _factory.Dispose();
        _webRoot.Delete(recursive: true);
    }
}
