using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ArenaBoost.Server.Services;

// Serves the SPA's index.html with each page's own title, description, link-preview tags and canonical address
// written into <head>, so search engines and link previews see them without running the app. Private pages
// (tickets, accounts, admin) are marked noindex, and addresses the app doesn't have get a real 404.
public static partial class SeoPages
{
    public const string SiteName = "ConquestCoaching";
    private const string ContactEmail = "support@conquestcoaching.io";

    // Heading is the page's visible heading, as the app shows it
    private record Page(string Title, string Heading, string Description);

    // the pages search engines should list; also the sitemap
    private static readonly Dictionary<string, Page> Public = new()
    {
        ["/"] = new("WoW Arena Coaching for 2v2 & 3v3 | ConquestCoaching", "Coaching for serious players",
            "Live 2v2 and 3v3 World of Warcraft arena coaching with AWC competitors and Rank 1 players. " +
            "Book by the hour, or get a one-on-one review of your games."),
        ["/matchmaking"] = new("WoW Arena Matchmaking: 2v2 & 3v3 Partners | ConquestCoaching", "Matchmaking",
            "Meet arena partners at your level. A monthly subscription with staff introductions, scheduling help " +
            "and a live VOD review every month. NA accounts only."),
        ["/apply/coach"] = new("Become a WoW Arena Coach | ConquestCoaching", "Become a coach",
            "Coach World of Warcraft arena with ConquestCoaching. Multiple Rank 1 titles required. Apply online and hear back in 1 to 3 business days."),
        ["/apply/advertiser"] = new("Become a ConquestCoaching Advertiser", "Become an advertiser",
            "Refer players to ConquestCoaching for arena coaching and earn a share of every ticket you bring in. Apply online."),
        ["/policy"] = new("Service Policy | ConquestCoaching", "Our promise to you",
            "What each coaching service includes, how sessions are delivered, how cancellations and refunds work, and how we keep your account safe."),
        ["/terms"] = new("Terms of Use | ConquestCoaching", "Terms of use", "The terms for booking coaching, subscribing to Matchmaking and using the ConquestCoaching website."),
        ["/privacy"] = new("Privacy Policy | ConquestCoaching", "Privacy policy", "What ConquestCoaching collects, why, who sees it, and how long we keep it."),
    };

    // every other page the app has: served, but kept out of search results
    [GeneratedRegex(@"^/(order|tickets|advertiser|coach|admin(/tickets/[^/]+/evidence)?|payouts|profile|apply/[^/]+|review/[^/]+|track(/[^/]+)?|" +
                    @"confirm-email|forgot-password|reset-password|delete-account|signin|signup)$", RegexOptions.IgnoreCase)]
    private static partial Regex PrivatePage();

    public static IEnumerable<string> SitemapPaths => Public.Keys;

    // the site's address: App:PublicUrl in production, otherwise the address this request came to
    public static string Origin(HttpContext context, IConfiguration config) =>
        (string.IsNullOrWhiteSpace(config["App:PublicUrl"]) ? $"{context.Request.Scheme}://{context.Request.Host}" : config["App:PublicUrl"]!)
        .TrimEnd('/');

    public static async Task Serve(HttpContext context, IWebHostEnvironment env, IConfiguration config)
    {
        var path = context.Request.Path.Value is { Length: > 1 } p ? p.TrimEnd('/') : "/";
        var index = env.WebRootFileProvider.GetFileInfo("index.html");
        // API addresses that don't exist, and requests for files that aren't there, are plain 404s
        if (path.StartsWith("/api/", StringComparison.OrdinalIgnoreCase) || Path.HasExtension(path) || !index.Exists)
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        string html;
        await using (var stream = index.CreateReadStream())
        using (var reader = new StreamReader(stream))
            html = await reader.ReadToEndAsync();

        (context.Response.StatusCode, html) = Render(html, path, Origin(context, config));
        context.Response.ContentType = "text/html; charset=utf-8";
        // the page names the current bundle's files, so it's never cached; the bundles themselves are
        context.Response.Headers.CacheControl = "no-cache";
        await context.Response.WriteAsync(html);
    }

    // index.html with this page's tags in place of the home page's, and the status to send it with
    public static (int Status, string Html) Render(string indexHtml, string path, string origin)
    {
        var status = StatusCodes.Status200OK;
        string head;
        if (Public.TryGetValue(path.ToLowerInvariant(), out var page))
        {
            head = Tags(page, origin + (path == "/" ? "/" : path.ToLowerInvariant()), index: true)
                   + (path == "/" ? StructuredData(origin) : "");
        }
        else
        {
            var known = PrivatePage().IsMatch(path);
            if (!known) status = StatusCodes.Status404NotFound;
            head = Tags(new(known ? SiteName : $"Page not found | {SiteName}", "", Public["/"].Description), canonical: null, index: false);
        }
        // index.html carries the home page's tags between these markers for the dev server
        var html = SeoBlock().Replace(indexHtml, _ => $"<!--seo-->\n{head}    <!--/seo-->", 1);
        if (page is not null) html = html.Replace("<div id=\"root\"></div>", $"<div id=\"root\">{Body(page)}</div>");
        return (status, html);
    }

    [GeneratedRegex(@"<!--seo-->.*?<!--/seo-->", RegexOptions.Singleline)]
    private static partial Regex SeoBlock();

    // the heading, summary and links of a public page, for search engines that don't run the app. Visitors see it for
    // a moment at most: the app replaces everything in #root when it starts
    private static string Body(Page page)
    {
        var e = (string s) => WebUtility.HtmlEncode(s);
        var links = string.Join(" ", Public.Select(p =>
            $"<a href=\"{p.Key}\" style=\"color:inherit;margin-right:16px\">{e(p.Key == "/" ? "Home" : p.Value.Heading)}</a>"));
        return "<main style=\"max-width:1280px;margin:0 auto;padding:96px 16px;color:#fff;font-family:'Inter Variable',system-ui,sans-serif\">" +
               $"<h1 style=\"font-size:48px;font-weight:700;line-height:1.1\">{e(page.Heading)}</h1>" +
               $"<p style=\"max-width:576px;margin-top:20px;font-size:18px;opacity:.8\">{e(page.Description)}</p>" +
               $"<nav style=\"margin-top:28px;font-size:14px;opacity:.6\">{links}</nav></main>";
    }

    private static string Tags(Page page, string? canonical, bool index)
    {
        var e = (string s) => WebUtility.HtmlEncode(s);
        var b = new StringBuilder();
        b.Append($"    <title>{e(page.Title)}</title>\n");
        b.Append($"    <meta name=\"description\" content=\"{e(page.Description)}\" />\n");
        if (!index)
        {
            b.Append("    <meta name=\"robots\" content=\"noindex, follow\" />\n");
            return b.ToString();
        }
        var image = canonical is null ? "" : new Uri(new Uri(canonical), "/og-image.png").ToString();
        b.Append($"    <link rel=\"canonical\" href=\"{e(canonical!)}\" />\n");
        b.Append($"    <meta property=\"og:type\" content=\"website\" />\n");
        b.Append($"    <meta property=\"og:site_name\" content=\"{SiteName}\" />\n");
        b.Append($"    <meta property=\"og:title\" content=\"{e(page.Title)}\" />\n");
        b.Append($"    <meta property=\"og:description\" content=\"{e(page.Description)}\" />\n");
        b.Append($"    <meta property=\"og:url\" content=\"{e(canonical!)}\" />\n");
        b.Append($"    <meta property=\"og:image\" content=\"{e(image)}\" />\n");
        b.Append("    <meta property=\"og:image:width\" content=\"1200\" />\n");
        b.Append("    <meta property=\"og:image:height\" content=\"630\" />\n");
        b.Append("    <meta name=\"twitter:card\" content=\"summary_large_image\" />\n");
        return b.ToString();
    }

    // tells Google who runs the site and what it's called, for the search result's site name
    private static string StructuredData(string origin)
    {
        var data = new object[]
        {
            new Dictionary<string, object>
            {
                ["@context"] = "https://schema.org", ["@type"] = "WebSite", ["name"] = SiteName, ["url"] = origin + "/",
            },
            new Dictionary<string, object>
            {
                ["@context"] = "https://schema.org", ["@type"] = "Organization", ["name"] = SiteName, ["url"] = origin + "/",
                ["email"] = ContactEmail, ["description"] = Public["/"].Description,
                ["hasOfferCatalog"] = new Dictionary<string, object>
                {
                    ["@type"] = "OfferCatalog", ["name"] = "World of Warcraft arena coaching",
                    ["itemListElement"] = new[]
                    {
                        Offer("Live 2v2 and 3v3 coaching", "Hourly sessions with a coach playing in the customer's group."),
                        Offer("VOD review", "A one-on-one call with a coach about the customer's recorded games."),
                        Offer("Matchmaking", "A monthly subscription for meeting arena partners at the same level."),
                    },
                },
            },
        };
        // "</" can't appear inside a script block
        var json = JsonSerializer.Serialize(data).Replace("</", "<\\/");
        return $"    <script type=\"application/ld+json\">{json}</script>\n";
    }

    // no prices: admins can change those
    private static Dictionary<string, object> Offer(string name, string description) => new()
    {
        ["@type"] = "Offer",
        ["itemOffered"] = new Dictionary<string, object> { ["@type"] = "Service", ["name"] = name, ["description"] = description },
    };

    public static string Robots(string origin) =>
        "User-agent: *\n" +
        "Disallow: /api/\n" +
        "Disallow: /admin\n" +
        $"\nSitemap: {origin}/sitemap.xml\n";

    public static string Sitemap(string origin)
    {
        var b = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<urlset xmlns=\"http://www.sitemaps.org/schemas/sitemap/0.9\">\n");
        foreach (var path in SitemapPaths)
            b.Append($"  <url><loc>{WebUtility.HtmlEncode(origin + path)}</loc><priority>{(path == "/" ? "1.0" : "0.6")}</priority></url>\n");
        return b.Append("</urlset>\n").ToString();
    }
}
