namespace ArenaBoost.Server.Services;

// links to pages of the site, for emails; App:PublicUrl is the site's address (set it in production)
public static class SiteLinks
{
    public static string Base(IConfiguration config) =>
        (string.IsNullOrWhiteSpace(config["App:PublicUrl"]) ? "http://localhost:5173" : config["App:PublicUrl"]!).TrimEnd('/');
}
