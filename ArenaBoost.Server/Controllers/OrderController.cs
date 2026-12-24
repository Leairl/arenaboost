using ArenaBoost.Server.Authorization;
using ArenaBoost.Server.Data;
using ArenaBoost.Server.Models;
using ArenaBoost.Server.Services;
using Microsoft.AspNetCore.Mvc;

namespace ArenaBoost.Server.Controllers;

// tickets: buyers and advertisers open them; anyone with the tracking code can see one and message on it
[ApiController]
[Route("api/[controller]")]
public class OrderController(
    OrderService orders,
    TicketMessageService messages,
    AccountService accounts,
    NotificationService notify,
    TicketAgreementService agreements,
    TicketEvidenceService evidence,
    ILogger<OrderController> logger) : AppControllerBase(logger)
{
    [HttpPost("Place")]
    [HasPermission(Permissions.TicketsCreate)]
    public Task<ActionResult<OrderStatusDto>> Place(PlaceOrderRequest request) =>
        Run<OrderStatusDto>(async () =>
        {
            var placed = await orders.Place(request, await Me());
            await Log(placed.TrackingCode, TicketEventKinds.Placed, $"Opened the ticket: {placed.ServiceName}, {placed.QuotedPrice:0.00}",
                TicketEvidenceService.CustomerRole);
            return Ok(placed);
        }, "place an order");

    [HttpPost("PlaceForCustomer")]
    [HasPermission(Permissions.TicketsCreateForCustomer)]
    public Task<ActionResult<AdvertisedTicketDto>> PlaceForCustomer(PlaceOrderRequest request) =>
        Run<AdvertisedTicketDto>(async () =>
        {
            var placed = await orders.PlaceForCustomer(request, await Me());
            await Log(placed.TrackingCode, TicketEventKinds.Placed,
                $"Opened the ticket for customer {placed.CustomerName}: {placed.ServiceName}, {placed.QuotedPrice:0.00}", TicketEvidenceService.AdvertiserRole);
            return Ok(placed);
        }, "place an order for a customer");

    // an admin opens a ticket for agreed work at their own price, and sends the customer its link to pay
    [HttpPost("PlaceCustom")]
    [HasPermission(Permissions.AdminCustomTickets)]
    public Task<ActionResult<AdvertisedTicketDto>> PlaceCustom(PlaceCustomOrderRequest request) =>
        Run<AdvertisedTicketDto>(async () =>
        {
            var placed = await orders.PlaceCustom(request, await Me());
            await Log(placed.TrackingCode, TicketEventKinds.Placed,
                $"Opened a custom ticket for customer {placed.CustomerName}: {placed.ServiceName}, {placed.QuotedPrice:0.00}. {placed.CustomDescription}",
                TicketEvidenceService.AdminRole);
            return Ok(placed);
        }, "place a custom order");

    [HttpGet("MyDiscount")]
    [HasPermission(Permissions.TicketsCreate)]
    public Task<ActionResult<DiscountDto>> MyDiscount() =>
        Run<DiscountDto>(async () => Ok(new DiscountDto { Percent = await orders.DiscountFor((await Me()).Id) }),
            "load the user's discount");

    [HttpGet("Mine")]
    [HasPermission(Permissions.TicketsViewOwn)]
    public Task<ActionResult<List<OrderStatusDto>>> Mine() =>
        Run<List<OrderStatusDto>>(async () =>
        {
            var me = await Me();
            var list = await orders.ListMine(me.Id);
            var unread = await messages.Unread(list.Select(o => o.Reference), me.Id, TicketMessageService.ForCustomers);
            foreach (var o in list) o.UnreadMessages = unread.GetValueOrDefault(o.Reference);
            return Ok(list);
        }, "load the user's orders");

    [HttpGet("GetStatus")]
    public Task<ActionResult<OrderStatusDto>> GetStatus(Guid trackingCode) =>
        Run<OrderStatusDto>(async () =>
        {
            if (await orders.Find(trackingCode) is not { } order) return NotFound();
            // the customer opening their ticket counts as using the service; staff looking at it doesn't
            var viewer = AccountService.Id(User);
            if (viewer is null || viewer == order.BuyerId) await evidence.RecordView(order.Id);
            return Ok(await orders.GetByTrackingCode(trackingCode));
        }, "load an order");

    // the coaching agreement the payer signs to pay an unpaid ticket
    [HttpGet("Agreement")]
    public Task<ActionResult<AgreementDto>> Agreement(Guid trackingCode) =>
        Run<AgreementDto>(async () => Ok(await agreements.Get(trackingCode)), "load the agreement");

    // the agreement for an order that isn't placed yet, to read and sign on the payment page
    [HttpPost("PreviewAgreement")]
    [HasPermission(Permissions.TicketsCreate)]
    public Task<ActionResult<AgreementDto>> PreviewAgreement(AgreementPreviewRequest request) =>
        Run<AgreementDto>(async () => Ok(await agreements.Preview(request, await Me())), "load the agreement");


    // the sessions the coach logged, for the customer to confirm
    [HttpGet("Sessions")]
    public Task<ActionResult<TicketSessionsDto>> Sessions(Guid trackingCode) =>
        Run<TicketSessionsDto>(async () =>
        {
            var order = await orders.Find(trackingCode) ?? throw new OrderNotFoundException();
            return Ok(new TicketSessionsDto { Sessions = await evidence.Sessions(order.Id) });
        }, "load sessions");

    [HttpPost("AnswerSession")]
    public Task<ActionResult<TicketSessionsDto>> AnswerSession(AnswerSessionRequest request) =>
        Run<TicketSessionsDto>(async () =>
        {
            var order = await orders.Find(request.TrackingCode) ?? throw new OrderNotFoundException();
            await evidence.AnswerSession(order, request);
            if (!request.Confirm) await notify.SessionQuestioned(order, request.Note?.Trim() ?? "");
            return Ok(new TicketSessionsDto { Sessions = await evidence.Sessions(order.Id) });
        }, "answer a session");

    [HttpGet("GetMessages")]
    public Task<ActionResult<List<TicketMessageDto>>> GetMessages(Guid trackingCode) =>
        Run<List<TicketMessageDto>>(async () => Ok(await messages.List(trackingCode, User)), "load messages");

    [HttpPost("PostMessage")]
    public Task<ActionResult<TicketMessageDto>> PostMessage(PostMessageRequest request) =>
        Run<TicketMessageDto>(async () => Ok(await messages.Post(request, User)), "post a message");

    // the customer asks for their money back; anyone with the tracking code can, like paying and messaging
    [HttpPost("RequestRefund")]
    public Task<ActionResult<OrderStatusDto>> RequestRefund(RequestRefundRequest request) =>
        Run<OrderStatusDto>(async () =>
        {
            var order = await orders.RequestRefund(request.TrackingCode, request.Reason);
            await notify.RefundRequested(order);
            await evidence.Record(order.Id, TicketEventKinds.RefundRequested, $"Asked for a refund: {order.RefundRequestReason}",
                TicketEvidenceService.CustomerRole);
            return Ok(await orders.GetByTrackingCode(request.TrackingCode));
        }, "request a refund");

    private async Task Log(Guid trackingCode, string kind, string detail, string role)
    {
        if (await orders.Find(trackingCode) is { } order) await evidence.Record(order.Id, kind, detail, role);
    }

    private async Task<AppUser> Me() =>
        await accounts.Get(User) ?? throw new AccountException("Please sign in again.");
}
