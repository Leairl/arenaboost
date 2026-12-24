using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace ArenaBoost.Server.Services;

public class DiscordOptions
{
    // the bot's token, from the Discord developer portal; leave empty to turn the bot off
    public string? BotToken { get; set; }
    // the server (guild) the ticket channels are made in
    public string? GuildId { get; set; }
    // optional category the channels go under
    public string? CategoryId { get; set; }
    // optional role (e.g. your admins) that can see every ticket channel
    public string? StaffRoleId { get; set; }
    public string ApiBase { get; set; } = "https://discord.com/api/v10";
}

public record DiscordChannelResult(string ChannelId, bool CustomerFound, bool CoachFound);

// talks to Discord's REST API as the site's bot: makes a private channel per ticket and posts into it.
// Every call is best effort: a Discord problem is logged and never breaks the site.
public partial class DiscordService(HttpClient http, Microsoft.Extensions.Options.IOptions<DiscordOptions> options,
    ILogger<DiscordService> logger)
{
    private readonly DiscordOptions opt = options.Value;

    public bool Enabled => !string.IsNullOrWhiteSpace(opt.BotToken) && !string.IsNullOrWhiteSpace(opt.GuildId);

    public string? ChannelUrl(string? channelId) =>
        channelId is null || string.IsNullOrWhiteSpace(opt.GuildId) ? null : $"https://discord.com/channels/{opt.GuildId}/{channelId}";

    // view, send, read history, attach files
    private const long MemberAllow = (1L << 10) | (1L << 11) | (1L << 16) | (1L << 15);
    private const long ViewChannel = 1L << 10;

    // a private channel only the customer, the coach, staff and the bot can see
    public async Task<DiscordChannelResult?> CreateTicketChannel(string reference, string customerDiscord, string? coachDiscord,
        string customerName, string coachName)
    {
        if (!Enabled) return null;
        try
        {
            var me = await Send<DiscordUser>(HttpMethod.Get, "users/@me");
            var customerId = await FindMember(customerDiscord);
            var coachId = coachDiscord is null ? null : await FindMember(coachDiscord);

            var overwrites = new List<object>
            {
                // @everyone's role id is the guild id
                new { id = opt.GuildId, type = 0, deny = ViewChannel.ToString(), allow = "0" },
                new { id = me!.Id, type = 1, allow = MemberAllow.ToString(), deny = "0" },
            };
            if (!string.IsNullOrWhiteSpace(opt.StaffRoleId))
                overwrites.Add(new { id = opt.StaffRoleId, type = 0, allow = MemberAllow.ToString(), deny = "0" });
            foreach (var id in new[] { customerId, coachId }.Where(i => i is not null).Distinct())
                overwrites.Add(new { id, type = 1, allow = MemberAllow.ToString(), deny = "0" });

            var channel = await Send<DiscordChannel>(HttpMethod.Post, $"guilds/{opt.GuildId}/channels", new
            {
                name = $"ticket-{reference.ToLowerInvariant()}",
                type = 0,
                parent_id = string.IsNullOrWhiteSpace(opt.CategoryId) ? null : opt.CategoryId,
                topic = $"ConquestCoaching ticket {reference}: {customerName} with coach {coachName}",
                permission_overwrites = overwrites,
            });

            var missing = new List<string>();
            if (customerId is null) missing.Add($"the customer ({customerDiscord})");
            if (coachId is null) missing.Add($"the coach ({coachDiscord ?? "no Discord ID"})");
            var hello = $"Welcome to ticket **{reference}**! "
                + $"{Mention(customerId, customerName)}, meet your coach {Mention(coachId, coachName)}. "
                + "Use this channel to plan your sessions.";
            if (missing.Count > 0)
                hello += $"\n\nAdmins: I couldn't find {string.Join(" and ", missing)} in the server. Please add them to this channel by hand.";
            await Post(channel!.Id, hello);

            logger.LogInformation("Discord channel {ChannelId} created for ticket {Reference} (customer found {Customer}, coach found {Coach})",
                channel.Id, reference, customerId is not null, coachId is not null);
            return new DiscordChannelResult(channel.Id, customerId is not null, coachId is not null);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Couldn't create the Discord channel for ticket {Reference}", reference);
            return null;
        }
    }

    // lets someone into a ticket's channel; false when they couldn't be added
    public async Task<bool> Allow(string channelId, string? discordName) => await AllowMember(channelId, discordName) is not null;

    // the same for a coach joining the ticket, who is introduced in the channel
    public async Task<bool> AddCoach(string channelId, string? discordName, string name)
    {
        if (await AllowMember(channelId, discordName) is not { } id) return false;
        await Post(channelId, $"{Mention(id, name)} is joining this ticket as your coach. Use this channel to plan your sessions.");
        return true;
    }

    private async Task<string?> AllowMember(string channelId, string? discordName)
    {
        if (!Enabled || string.IsNullOrWhiteSpace(discordName)) return null;
        try
        {
            if (await FindMember(discordName) is not { } id) return null;
            await Send(HttpMethod.Put, $"channels/{channelId}/permissions/{id}", new { type = 1, allow = MemberAllow.ToString(), deny = "0" });
            return id;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Couldn't add a member to Discord channel {ChannelId}", channelId);
            return null;
        }
    }

    // takes a coach who's off the ticket out of its channel
    public async Task RemoveMember(string channelId, string? discordName)
    {
        if (!Enabled || string.IsNullOrWhiteSpace(discordName)) return;
        try
        {
            if (await FindMember(discordName) is { } id)
                await Send(HttpMethod.Delete, $"channels/{channelId}/permissions/{id}");
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Couldn't take the coach out of Discord channel {ChannelId}", channelId);
        }
    }

    public async Task Post(string channelId, string content)
    {
        if (!Enabled) return;
        try
        {
            // no @everyone/@here pings from user-written text
            await Send<object>(HttpMethod.Post, $"channels/{channelId}/messages", new
            {
                content = content.Length > 1900 ? content[..1900] + "…" : content,
                allowed_mentions = new { parse = new[] { "users" } },
            });
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Couldn't post to Discord channel {ChannelId}", channelId);
        }
    }

    // a Discord ID as people type it: a numeric user id, "name", "@name" or the old "name#1234"
    private async Task<string?> FindMember(string discord)
    {
        var value = discord.Trim().TrimStart('@');
        if (SnowflakePattern().IsMatch(value)) return value;
        var name = value.Split('#')[0];
        if (name.Length == 0) return null;
        var found = await Send<List<DiscordMember>>(HttpMethod.Get,
            $"guilds/{opt.GuildId}/members/search?query={Uri.EscapeDataString(name)}&limit=10");
        var match = found?.FirstOrDefault(m => string.Equals(m.User?.Username, name, StringComparison.OrdinalIgnoreCase))
            ?? found?.FirstOrDefault(m => string.Equals(m.User?.GlobalName, name, StringComparison.OrdinalIgnoreCase));
        return match?.User?.Id;
    }

    private static string Mention(string? id, string fallback) => id is null ? $"**{fallback}**" : $"<@{id}>";

    // for calls Discord answers with 204 and no body
    private async Task Send(HttpMethod method, string path, object? body = null)
    {
        using var res = await Request(method, path, body);
    }

    private async Task<T?> Send<T>(HttpMethod method, string path, object? body = null)
    {
        using var res = await Request(method, path, body);
        return res.Content.Headers.ContentLength == 0 ? default : await res.Content.ReadFromJsonAsync<T>();
    }

    private async Task<HttpResponseMessage> Request(HttpMethod method, string path, object? body)
    {
        using var req = new HttpRequestMessage(method, $"{opt.ApiBase.TrimEnd('/')}/{path}");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bot", opt.BotToken);
        // buffered so the request carries a Content-Length
        if (body is not null) req.Content = new StringContent(JsonSerializer.Serialize(body), System.Text.Encoding.UTF8, "application/json");
        var res = await http.SendAsync(req);
        if (res.IsSuccessStatusCode) return res;
        using (res)
            throw new HttpRequestException($"Discord {method} {path} returned {(int)res.StatusCode}: {await res.Content.ReadAsStringAsync()}");
    }

    [GeneratedRegex(@"^\d{17,20}$")]
    private static partial Regex SnowflakePattern();

    private record DiscordUser(
        [property: JsonPropertyName("id")] string Id,
        [property: JsonPropertyName("username")] string? Username,
        [property: JsonPropertyName("global_name")] string? GlobalName);

    private record DiscordMember([property: JsonPropertyName("user")] DiscordUser? User);

    private record DiscordChannel([property: JsonPropertyName("id")] string Id);
}
