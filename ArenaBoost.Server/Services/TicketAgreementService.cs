using ArenaBoost.Server.Data;
using ArenaBoost.Server.Models;
using Microsoft.EntityFrameworkCore;

namespace ArenaBoost.Server.Services;

// the only class that reads and writes ticket_agreements. The payer signs the coaching agreement on the payment page by
// typing their full name, and it takes effect when the ticket is paid. Nothing is signed after that.
public class TicketAgreementService(
    AppDbContext db,
    OrderService orders,
    CatalogService catalog,
    TicketEvidenceService evidence,
    IHttpContextAccessor http)
{
    public async Task<AgreementDto> Get(Guid trackingCode)
    {
        var order = await orders.Find(trackingCode) ?? throw new OrderNotFoundException();
        var signed = await db.TicketAgreements.AsNoTracking().FirstOrDefaultAsync(a => a.OrderId == order.Id && a.ConfirmedAt != null);
        if (signed is not null)
            return new AgreementDto
            {
                Version = signed.Version,
                Text = signed.Text,
                SignedName = signed.SignedName,
                SignedAt = signed.SignedAt,
                TextSha256 = signed.TextSha256,
            };
        return await Unsigned(order);
    }

    // the agreement for an order that isn't placed yet
    public async Task<AgreementDto> Preview(AgreementPreviewRequest request, AppUser buyer) =>
        await Unsigned(await orders.Draft(request, buyer));

    // the text to sign with the payment, and its fingerprint, which comes back with the signature
    private async Task<AgreementDto> Unsigned(Order order)
    {
        // paying accepts today's policy, whatever an earlier attempt accepted
        order.PolicyVersion = ServicePolicy.Version;
        var text = await Render(order, null);
        return new AgreementDto { Version = CoachingAgreement.Version, Text = text, TextSha256 = CoachingAgreement.Sha256(text) };
    }

    // the payer signs as they go to pay; checkout doesn't open without it. Signing again (another try at paying) replaces it
    public async Task SignBeforePaying(Order order, string? fullName, string? shownSha256)
    {
        var name = CheckName(fullName ?? "");
        // they sign what they were shown: the price or the terms may have changed since the page loaded
        if (shownSha256 != (await Unsigned(order)).TextSha256)
            throw new OrderValidationException("The coaching agreement was updated. Refresh the page, read it again and sign it.");
        var row = await Save(order, name);
        await evidence.Record(order.Id, TicketEventKinds.AgreementSigned,
            $"Signed the coaching agreement (version {row.Version}) on the payment page as \"{name}\"; text SHA-256 {row.TextSha256}",
            TicketEvidenceService.CustomerRole);
    }

    // the ticket was paid, so the signature from the payment page takes effect. A name that differs from the billing name
    // is only noted for the admin: nobody is asked to sign again after paying
    public async Task ConfirmAfterPayment(long orderId)
    {
        var order = await orders.FindById(orderId);
        var row = await db.TicketAgreements.FirstOrDefaultAsync(a => a.OrderId == orderId);
        if (order?.PaidAt is null || row is null || row.ConfirmedAt is not null) return;
        row.BillingName = order.BillingName;
        row.ConfirmedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync();
        await evidence.Record(orderId, TicketEventKinds.AgreementConfirmed,
            $"The coaching agreement signed as \"{row.SignedName}\" took effect with the payment; billing name {order.BillingName ?? "not recorded"}",
            TicketEvidenceService.SystemRole);
    }

    private static string CheckName(string fullName)
    {
        var name = string.Join(' ', fullName.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        return CoachingAgreement.Normalize(name).Split(' ').Length >= 2 ? name
            : throw new OrderValidationException("Type your full name, first and last, to sign the coaching agreement.");
    }

    private async Task<TicketAgreement> Save(Order order, string name)
    {
        var text = await Render(order, name);
        var context = http.HttpContext;
        var row = await db.TicketAgreements.FirstOrDefaultAsync(a => a.OrderId == order.Id);
        if (row?.ConfirmedAt is not null) throw new OrderValidationException("This ticket's agreement is already signed.");
        if (row is null) db.TicketAgreements.Add(row = new TicketAgreement { OrderId = order.Id });
        row.Version = CoachingAgreement.Version;
        row.Text = text;
        row.TextSha256 = CoachingAgreement.Sha256(text);
        row.SignedName = name;
        row.BillingName = order.BillingName;
        row.SignedByUserId = context is null ? null : AccountService.Id(context.User);
        row.Ip = TicketEvidenceService.ClientIp(context);
        row.UserAgent = context?.Request.Headers.UserAgent.ToString() is { } ua ? ua[..Math.Min(ua.Length, 500)] : null;
        row.SignedAt = DateTimeOffset.UtcNow;
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            // signed twice at the same moment (double click, two tabs): the first one stands
            db.ChangeTracker.Clear();
            throw new OrderValidationException("The agreement was just signed in another tab. Refresh the page and try again.");
        }
        return row;
    }

    // signed-at and name per ticket, for the admin list
    public Task<Dictionary<long, (DateTimeOffset At, string Name)>> SignedFor(IEnumerable<long> orderIds)
    {
        var ids = orderIds.ToList();
        return db.TicketAgreements.AsNoTracking().Where(a => ids.Contains(a.OrderId) && a.ConfirmedAt != null)
            .ToDictionaryAsync(a => a.OrderId, a => (a.SignedAt, a.SignedName));
    }

    public async Task<TicketAgreementDto?> ForAdmin(long orderId)
    {
        var a = await db.TicketAgreements.AsNoTracking().FirstOrDefaultAsync(x => x.OrderId == orderId && x.ConfirmedAt != null);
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

    private async Task<string> Render(Order order, string? signer)
    {
        var service = await catalog.Get(order.ServiceId);
        return CoachingAgreement.Render(order, service?.Name ?? "Coaching", service?.Kind, signer ?? "");
    }
}
