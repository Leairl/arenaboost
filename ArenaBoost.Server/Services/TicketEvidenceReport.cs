using ArenaBoost.Server.Models;

namespace ArenaBoost.Server.Services;

// gathers everything kept about one ticket into one record, for the admin evidence page and for Stripe disputes.
// Owns no tables: it reads through the services that do.
public class TicketEvidenceReport(
    OrderService orders,
    TicketRequestService requests,
    TicketAgreementService agreements,
    TicketEvidenceService evidence,
    TicketMessageService messages,
    AccountService accounts)
{
    public async Task<TicketEvidenceDto> Build(Guid trackingCode)
    {
        var order = await orders.Find(trackingCode) ?? throw new OrderNotFoundException();
        var buyer = order.BuyerId is { } b ? (await accounts.Contacts([b])).GetValueOrDefault(b) : default;
        return new TicketEvidenceDto
        {
            Order = await requests.AdminOne(order),
            BuyerEmail = buyer.Email,
            Agreement = await agreements.ForAdmin(order.Id),
            Sessions = await evidence.Sessions(order.Id),
            Events = await evidence.Events(order.Id),
            Messages = await messages.AllFor(order.Id),
        };
    }
}
