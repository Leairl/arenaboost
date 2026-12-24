using System.Net;
using ArenaBoost.Server.Data;
using ArenaBoost.Server.Models;
using Microsoft.EntityFrameworkCore;

namespace ArenaBoost.Server.Services;

// the only class that reads and writes ticket_events and ticket_sessions: the paper trail behind every ticket,
// kept so a chargeback can be answered with records (who did what, when, from which IP; which sessions took place)
public class TicketEvidenceService(AppDbContext db, AccountService accounts, IHttpContextAccessor http)
{
    public const string CustomerRole = "Customer";
    public const string CoachRole = "Coach";
    public const string AdminRole = "Admin";
    public const string AdvertiserRole = "Advertiser";
    public const string StripeRole = "Stripe";
    public const string SystemRole = "System";

    // adds a line to the ticket's log. For people the IP, browser and account come from the current request;
    // Stripe and System events have none
    public async Task Record(long orderId, string kind, string detail, string actorRole, long? actorUserId = null)
    {
        var context = http.HttpContext;
        var person = actorRole is not (StripeRole or SystemRole);
        db.TicketEvents.Add(new TicketEvent
        {
            OrderId = orderId,
            Kind = kind,
            Detail = Cut(detail, 2000) ?? "",
            ActorRole = actorRole,
            ActorUserId = person ? actorUserId ?? (context is null ? null : AccountService.Id(context.User)) : null,
            Ip = person ? ClientIp(context) : null,
            UserAgent = person ? Cut(context?.Request.Headers.UserAgent.ToString(), 500) : null,
            At = DateTimeOffset.UtcNow,
        });
        await db.SaveChangesAsync();
    }

    // the customer opened their ticket page: logged at most once an hour per IP, to show they kept using the service
    public async Task RecordView(long orderId)
    {
        var ip = ClientIp(http.HttpContext);
        var since = DateTimeOffset.UtcNow.AddHours(-1);
        if (await db.TicketEvents.AnyAsync(e => e.OrderId == orderId && e.Kind == TicketEventKinds.Viewed && e.Ip == ip && e.At > since))
            return;
        await Record(orderId, TicketEventKinds.Viewed, "Opened the ticket page", CustomerRole);
    }

    public async Task<List<TicketEventDto>> Events(long orderId)
    {
        var rows = await db.TicketEvents.AsNoTracking().Where(e => e.OrderId == orderId).OrderBy(e => e.At).ThenBy(e => e.Id).ToListAsync();
        var names = await accounts.Names(rows.Select(r => r.ActorUserId));
        return rows.Select(r => new TicketEventDto
        {
            At = r.At,
            Kind = r.Kind,
            Detail = r.Detail,
            ActorRole = r.ActorRole,
            ActorName = r.ActorUserId is { } id ? names.GetValueOrDefault(id).Name : null,
            Ip = r.Ip,
            UserAgent = r.UserAgent,
        }).ToList();
    }

    // the coach logs a session they held with the customer
    public async Task<TicketSessionDto> LogSession(Order order, long coachId, LogSessionRequest request)
    {
        if (!order.HasCoach(coachId)) throw new OrderNotFoundException();
        if (order.Status is not (OrderStatus.Open or OrderStatus.InProgress or OrderStatus.Completed))
            throw new OrderValidationException("Sessions can be logged on tickets in progress.");
        var now = DateTimeOffset.UtcNow;
        var heldAt = request.HeldAt.ToUniversalTime();
        if (heldAt > now.AddMinutes(15)) throw new OrderValidationException("Log a session after it took place, not before.");
        if (heldAt < (order.PaidAt ?? order.CreatedAt).AddDays(-1))
            throw new OrderValidationException("That's before the ticket was paid.");
        // one log covers both coaches, so the same session can't count twice
        if (order.CoachCount > 1 && (await db.TicketSessions.AsNoTracking().Where(s => s.OrderId == order.Id && s.QuestionedAt == null).ToListAsync())
                .Any(s => s.HeldAt < heldAt.AddMinutes(request.Minutes) && heldAt < s.HeldAt.AddMinutes(s.Minutes)))
            throw new OrderValidationException("A session at that time is already logged. One log covers both coaches.");
        if (request.Minutes is < 5 or > 600) throw new OrderValidationException("A session lasts between 5 minutes and 10 hours.");
        var summary = request.Summary.Trim();
        if (summary.Length < 10) throw new OrderValidationException("Say what the session covered, in a sentence or two.");
        var vod = Blank(request.VodUrl);
        var discord = Blank(request.DiscordUrl);
        var log = Blank(request.DiscordLog);
        if (vod is null && discord is null && log is null)
            throw new OrderValidationException("Add proof of the session: a Discord link, or the Discord chat or call log. A VOD link works too, but isn't required.");
        if (vod is not null && (vod.Length > 500 || !Uri.TryCreate(vod, UriKind.Absolute, out var vodUri) || vodUri.Scheme is not ("http" or "https")))
            throw new OrderValidationException("The VOD link must be a web address starting with https://.");
        if (discord is not null && (discord.Length > 500 || !IsDiscordLink(discord)))
            throw new OrderValidationException("The Discord link must start with https://discord.com/. Right-click the session's message or channel and copy its link.");
        if (log?.Length > 8000) throw new OrderValidationException("The Discord log can be at most 8,000 characters.");
        if (await db.TicketSessions.CountAsync(s => s.OrderId == order.Id) >= 200)
            throw new OrderValidationException("This ticket has the most sessions one ticket can log.");

        var session = new TicketSession
        {
            OrderId = order.Id,
            CoachId = coachId,
            OtherCoachId = order.CoachIds.Where(id => id != coachId).Select(id => (long?)id).FirstOrDefault(),
            HeldAt = heldAt,
            Minutes = request.Minutes,
            Summary = Cut(summary, 1000)!,
            VodUrl = vod,
            DiscordUrl = discord,
            DiscordLog = log,
            CreatedAt = now,
        };
        db.TicketSessions.Add(session);
        await db.SaveChangesAsync();
        await Record(order.Id, TicketEventKinds.SessionLogged,
            $"Session #{session.Id} on {heldAt:yyyy-MM-dd HH:mm} UTC, {request.Minutes} min: {session.Summary} (proof: {ProofNames(session)})", CoachRole, coachId);
        return (await Sessions(order.Id)).First(s => s.Id == session.Id);
    }

    public Task<bool> HasSession(long orderId) => db.TicketSessions.AnyAsync(s => s.OrderId == orderId);

    public async Task<List<TicketSessionDto>> Sessions(long orderId)
    {
        var rows = await db.TicketSessions.AsNoTracking().Where(s => s.OrderId == orderId).OrderBy(s => s.HeldAt).ToListAsync();
        var names = await accounts.Names(rows.SelectMany(r => new[] { r.CoachId, r.OtherCoachId }));
        return rows.Select(r => new TicketSessionDto
        {
            Id = r.Id,
            CoachName = (names.GetValueOrDefault(r.CoachId).Name ?? "Coach")
                + (r.OtherCoachId is { } other ? $" and {names.GetValueOrDefault(other).Name ?? "another coach"}" : ""),
            HeldAt = r.HeldAt,
            Minutes = r.Minutes,
            Summary = r.Summary,
            VodUrl = r.VodUrl,
            DiscordUrl = r.DiscordUrl,
            DiscordLog = r.DiscordLog,
            CreatedAt = r.CreatedAt,
            ConfirmedAt = r.ConfirmedAt,
            QuestionedAt = r.QuestionedAt,
            QuestionNote = r.QuestionNote,
        }).ToList();
    }

    // the customer says a logged session happened, or that it didn't happen as logged; answered once
    public async Task<TicketSession> AnswerSession(Order order, AnswerSessionRequest request)
    {
        var session = await db.TicketSessions.FirstOrDefaultAsync(s => s.Id == request.SessionId && s.OrderId == order.Id)
            ?? throw new OrderValidationException("There's no such session on this ticket.");
        if (session.ConfirmedAt is not null || session.QuestionedAt is not null)
            throw new OrderValidationException("You already answered for this session.");
        var note = request.Note?.Trim();
        if (!request.Confirm && string.IsNullOrEmpty(note))
            throw new OrderValidationException("Tell us what's wrong with this session.");
        var now = DateTimeOffset.UtcNow;
        if (request.Confirm) session.ConfirmedAt = now;
        else
        {
            session.QuestionedAt = now;
            session.QuestionNote = Cut(note, 1000);
        }
        await db.SaveChangesAsync();
        await Record(order.Id, request.Confirm ? TicketEventKinds.SessionConfirmed : TicketEventKinds.SessionQuestioned,
            request.Confirm
                ? $"Confirmed session #{session.Id} ({session.HeldAt:yyyy-MM-dd}, {session.Minutes} min)"
                : $"Said session #{session.Id} ({session.HeldAt:yyyy-MM-dd}) didn't happen as logged: {note}",
            CustomerRole);
        return session;
    }

    // behind Cloudflare the visitor's address is in CF-Connecting-IP; otherwise the connection's (after Nginx's X-Forwarded-For)
    public static string? ClientIp(HttpContext? context)
    {
        if (context is null) return null;
        var cf = context.Request.Headers["CF-Connecting-IP"].ToString();
        if (IPAddress.TryParse(cf, out var parsed)) return parsed.ToString();
        return context.Connection.RemoteIpAddress?.ToString();
    }

    // "VOD link, Discord log": which proof the coach attached
    private static string ProofNames(TicketSession s) => string.Join(", ", new[]
    {
        s.VodUrl is null ? null : "VOD link",
        s.DiscordUrl is null ? null : "Discord link",
        s.DiscordLog is null ? null : "Discord log",
    }.OfType<string>());

    private static bool IsDiscordLink(string link) =>
        Uri.TryCreate(link, UriKind.Absolute, out var uri) && uri.Scheme == "https"
        && new[] { "discord.com", "discordapp.com" }.Any(h =>
            uri.Host.Equals(h, StringComparison.OrdinalIgnoreCase) || uri.Host.EndsWith("." + h, StringComparison.OrdinalIgnoreCase));

    private static string? Blank(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private static string? Cut(string? text, int max) => text is null || text.Length <= max ? text : text[..max];
}
