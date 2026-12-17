using ArenaBoost.Server.Data;
using ArenaBoost.Server.Models;
using Microsoft.EntityFrameworkCore;

namespace ArenaBoost.Server.Services;

// the only class that reads and writes ticket_agreements. Before the first session the payer signs the coaching
// agreement on their ticket page by typing the cardholder's name; it has to match the billing name Stripe recorded.
// A coach can't be approved for the ticket until it's signed.
public class TicketAgreementService(
    AppDbContext db,
    OrderService orders,
    CatalogService catalog,
    TicketEvidenceService evidence,
    IHttpContextAccessor http,
    ILogger<TicketAgreementService> logger)
{
    public async Task<AgreementDto> Get(Guid trackingCode)
    {
        var order = await orders.Find(trackingCode) ?? throw new OrderNotFoundException();
        var signed = await db.TicketAgreements.AsNoTracking().FirstOrDefaultAsync(a => a.OrderId == order.Id);
        if (signed is not null)
            return new AgreementDto
            {
                Version = signed.Version,
                Text = signed.Text,
                SignedName = signed.SignedName,
                SignedAt = signed.SignedAt,
                TextSha256 = signed.TextSha256,
            };
        return new AgreementDto
        {
            Version = CoachingAgreement.Version,
            Text = await Render(order, null),
            CanSign = CanSign(order),
            BillingNameHint = string.IsNullOrWhiteSpace(order.BillingName) ? null : CoachingAgreement.Hint(order.BillingName),
        };
    }

    public async Task<AgreementDto> Sign(SignAgreementRequest request)
    {
        var order = await orders.Find(request.TrackingCode) ?? throw new OrderNotFoundException();
        if (await IsSigned(order.Id)) throw new OrderValidationException("This ticket's agreement is already signed.");
        if (!CanSign(order)) throw new OrderValidationException("The agreement can be signed once the ticket is paid.");
        if (!request.Agree) throw new OrderValidationException("Tick the box to say you've read and agree to the agreement.");

        var name = string.Join(' ', request.FullName.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        if (CoachingAgreement.Normalize(name).Split(' ').Length < 2)
            throw new OrderValidationException("Type your full name: first and last.");
        if (!string.IsNullOrWhiteSpace(order.BillingName) && !CoachingAgreement.NamesMatch(name, order.BillingName))
        {
            await evidence.Record(order.Id, TicketEventKinds.AgreementRefused,
                $"Tried to sign as \"{name}\", which doesn't match the billing name", TicketEvidenceService.CustomerRole);
            throw new OrderValidationException(
                $"The name has to match the name on the card or bank account that paid for this ticket ({CoachingAgreement.Hint(order.BillingName)}). " +
                "If someone else paid, they need to sign.");
        }

        var text = await Render(order, name);
        var context = http.HttpContext;
        var row = new TicketAgreement
        {
            OrderId = order.Id,
            Version = CoachingAgreement.Version,
            Text = text,
            TextSha256 = CoachingAgreement.Sha256(text),
            SignedName = name,
            BillingName = order.BillingName,
            SignedByUserId = context is null ? null : AccountService.Id(context.User),
            Ip = TicketEvidenceService.ClientIp(context),
            UserAgent = context?.Request.Headers.UserAgent.ToString() is { } ua ? ua[..Math.Min(ua.Length, 500)] : null,
            SignedAt = DateTimeOffset.UtcNow,
        };
        db.TicketAgreements.Add(row);
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            // signed twice at the same moment (double click, two tabs): the first one stands
            db.ChangeTracker.Clear();
            throw new OrderValidationException("This ticket's agreement is already signed.");
        }
        await evidence.Record(order.Id, TicketEventKinds.AgreementSigned,
            $"Signed the coaching agreement (version {row.Version}) as \"{name}\"; billing name {order.BillingName ?? "not recorded (paid outside Stripe)"}; text SHA-256 {row.TextSha256}",
            TicketEvidenceService.CustomerRole);
        logger.LogInformation("Agreement signed for ticket {Reference}", order.Reference);
        return await Get(order.TrackingCode);
    }

    public Task<bool> IsSigned(long orderId) => db.TicketAgreements.AnyAsync(a => a.OrderId == orderId);

    // signed-at and name per ticket, for the admin list
    public Task<Dictionary<long, (DateTimeOffset At, string Name)>> SignedFor(IEnumerable<long> orderIds)
    {
        var ids = orderIds.ToList();
        return db.TicketAgreements.AsNoTracking().Where(a => ids.Contains(a.OrderId))
            .ToDictionaryAsync(a => a.OrderId, a => (a.SignedAt, a.SignedName));
    }

    public async Task<TicketAgreementDto?> ForAdmin(long orderId)
    {
        var a = await db.TicketAgreements.AsNoTracking().FirstOrDefaultAsync(x => x.OrderId == orderId);
        return a is null ? null : new TicketAgreementDto
        {
            Version = a.Version,
            Text = a.Text,
            TextSha256 = a.TextSha256,
            SignedName = a.SignedName,
            BillingName = a.BillingName,
            SignedInToAccount = a.SignedByUserId is not null,
            Ip = a.Ip,
            UserAgent = a.UserAgent,
            SignedAt = a.SignedAt,
        };
    }

    // paid, and not finished or cancelled
    private static bool CanSign(Order o) => o.PaidAt is not null && o.Status is OrderStatus.Open or OrderStatus.InProgress;

    private async Task<string> Render(Order order, string? signer) =>
        CoachingAgreement.Render(order, (await catalog.Get(order.ServiceId))?.Name ?? "Coaching", signer ?? "");
}
