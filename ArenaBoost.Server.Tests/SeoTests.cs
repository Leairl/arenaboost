using System.Net;
using ArenaBoost.Server.Services;
using ArenaBoost.Server.Tests.Infrastructure;

namespace ArenaBoost.Server.Tests;

// search engines and link previews read each page's own tags from the HTML the server sends
[Collection(AppCollection.Name)]
public class SeoTests(AppFactory app)
{
    private const string Index = """
        <!doctype html><html><head>
            <!--seo-->
            <title>dev title</title>
            <!--/seo-->
        </head><body><div id="root"></div></body></html>
        """;
    private const string Origin = "https://conquestcoaching.io";

    [Fact]
    public void Public_pages_get_their_own_title_description_canonical_and_preview()
    {
        var (status, html) = SeoPages.Render(Index, "/privacy", Origin);
        Assert.Equal(200, status);
        Assert.Contains("<title>Privacy Policy | ConquestCoaching</title>", html);
        Assert.Contains("<link rel=\"canonical\" href=\"https://conquestcoaching.io/privacy\" />", html);
        Assert.Contains("<meta property=\"og:image\" content=\"https://conquestcoaching.io/link-preview.jpg\" />", html);
        Assert.DoesNotContain("dev title", html);
        Assert.DoesNotContain("noindex", html);
        Assert.DoesNotContain("application/ld+json", html);

        var (_, home) = SeoPages.Render(Index, "/", Origin);
        Assert.Contains("WoW Arena Coaching", home);
        Assert.Contains("<link rel=\"canonical\" href=\"https://conquestcoaching.io/\" />", home);
        Assert.Contains("\"@type\":\"Organization\"", home);
    }

    // Bing reads the HTML without running the app and reports pages with no <h1>
    [Fact]
    public void Public_pages_come_with_one_heading_and_private_ones_stay_empty()
    {
        foreach (var path in SeoPages.SitemapPaths)
            Assert.Single(System.Text.RegularExpressions.Regex.Matches(SeoPages.Render(Index, path, Origin).Html, "<h1[ >]"));
        Assert.Contains(">Coaching for serious players</h1>", SeoPages.Render(Index, "/", Origin).Html);
        foreach (var path in new[] { "/signin", "/track/abc", "/nope" })
            Assert.Contains("<div id=\"root\"></div>", SeoPages.Render(Index, path, Origin).Html);
    }

    // only what the site sells: coaching, VOD reviews and Matchmaking
    [Fact]
    public void No_page_mentions_boosting_guaranteed_ratings_or_pilots()
    {
        foreach (var path in SeoPages.SitemapPaths.Append("/order"))
        {
            var html = SeoPages.Render(Index, path, Origin).Html;
            foreach (var word in new[] { "boost", "guarantee", "pilot", "carry", "gladiator", "duelist", "elite" })
                Assert.DoesNotContain(word, html, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Theory]
    [InlineData("/track/6f1c0d7e-1111-4a3b-9c2d-1234567890ab")]
    [InlineData("/admin")]
    [InlineData("/signin")]
    [InlineData("/review/abc_DEF-123")]
    public void Private_pages_are_served_but_kept_out_of_search(string path)
    {
        var (status, html) = SeoPages.Render(Index, path, Origin);
        Assert.Equal(200, status);
        Assert.Contains("<meta name=\"robots\" content=\"noindex, follow\" />", html);
        Assert.DoesNotContain("canonical", html);
    }

    [Fact]
    public void Addresses_the_app_does_not_have_are_404s()
    {
        var (status, html) = SeoPages.Render(Index, "/cheap-gold", Origin);
        Assert.Equal(404, status);
        Assert.Contains("noindex", html);
        Assert.Contains("Page not found", html);
    }

    [Fact]
    public async Task Robots_and_sitemap_point_search_engines_at_the_public_pages()
    {
        var client = app.CreateClient();
        var robots = await client.GetStringAsync("/robots.txt");
        Assert.Contains("Disallow: /api/", robots);
        Assert.Contains("Sitemap: http://localhost/sitemap.xml", robots);

        var sitemap = await client.GetAsync("/sitemap.xml");
        Assert.Equal(HttpStatusCode.OK, sitemap.StatusCode);
        var xml = await sitemap.Content.ReadAsStringAsync();
        Assert.Contains("<loc>http://localhost/</loc>", xml);
        Assert.Contains("<loc>http://localhost/policy</loc>", xml);
        Assert.DoesNotContain("/admin", xml);
        Assert.DoesNotContain("/track", xml);
    }

    [Fact]
    public async Task Unknown_api_addresses_are_plain_404s()
    {
        var response = await app.CreateClient().GetAsync("/api/Nope/Nothing");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.DoesNotContain("<html", await response.Content.ReadAsStringAsync());
    }
}
