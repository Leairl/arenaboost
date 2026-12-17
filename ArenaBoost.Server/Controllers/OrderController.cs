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
    ILogger<OrderController> logger) : AppControllerBase(logger)
{
    [HttpPost("Place")]
    [HasPermission(Permissions.TicketsCreate)]
    public Task<ActionResult<OrderStatusDto>> Place(PlaceOrderRequest request) =>
        Run<OrderStatusDto>(async () => Ok(await orders.Place(request, await Me())), "place an order");

    [HttpPost("PlaceForCustomer")]
    [HasPermission(Permissions.TicketsCreateForCustomer)]
    public Task<ActionResult<AdvertisedTicketDto>> PlaceForCustomer(PlaceOrderRequest request) =>
        Run<AdvertisedTicketDto>(async () => Ok(await orders.PlaceForCustomer(request, await Me())), "place an order for a customer");

    [HttpGet("MyDiscount")]
    [HasPermission(Permissions.TicketsCreate)]
    public Task<ActionResult<DiscountDto>> MyDiscount() =>
        Run<DiscountDto>(async () => Ok(new DiscountDto { Percent = await orders.DiscountFor((await Me()).Id) }),
            "load the user's discount");

    [HttpGet("Mine")]
    [HasPermission(Permissions.TicketsViewOwn)]
    public Task<ActionResult<List<OrderStatusDto>>> Mine() =>
        Run<List<OrderStatusDto>>(async () => Ok(await orders.ListMine((await Me()).Id)), "load the user's orders");

    [HttpGet("GetStatus")]
    public Task<ActionResult<OrderStatusDto>> GetStatus(Guid trackingCode) =>
        Run<OrderStatusDto>(async () => await orders.GetByTrackingCode(trackingCode) is { } o ? Ok(o) : NotFound(),
            "load an order");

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
            return Ok(await orders.GetByTrackingCode(request.TrackingCode));
        }, "request a refund");

    private async Task<AppUser> Me() =>
        await accounts.Get(User) ?? throw new AccountException("Please sign in again.");
}
