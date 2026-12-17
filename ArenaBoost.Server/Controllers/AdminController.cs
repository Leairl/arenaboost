using ArenaBoost.Server.Authorization;
using ArenaBoost.Server.Data;
using ArenaBoost.Server.Models;
using ArenaBoost.Server.Services;
using Microsoft.AspNetCore.Mvc;

namespace ArenaBoost.Server.Controllers;

[ApiController]
[Route("api/[controller]")]
public class AdminController(
    CatalogService catalog,
    OrderService orders,
    TicketRequestService requests,
    AccountService accounts,
    PermissionService permissions,
    ReviewService reviews,
    PaymentService payments,
    NotificationService notify,
    TicketMessageService messages,
    ILogger<AdminController> logger) : AppControllerBase(logger)
{
    // services

    [HttpGet("GetServices")]
    [HasPermission(Permissions.AdminServices)]
    public Task<ActionResult<List<BoostService>>> GetServices() =>
        Run<List<BoostService>>(async () => Ok(await catalog.GetAll()), "load services");

    [HttpPost("CreateService")]
    [HasPermission(Permissions.AdminServices)]
    public Task<ActionResult<BoostService>> CreateService(ServiceInput input) =>
        Run<BoostService>(async () => Ok(await catalog.Create(input)), "create a service");

    [HttpPut("UpdateService")]
    [HasPermission(Permissions.AdminServices)]
    public Task<ActionResult<BoostService>> UpdateService(long id, ServiceInput input) =>
        Run<BoostService>(async () => await catalog.Update(id, input) is { } s ? Ok(s) : NotFound(), "update a service");

    // tickets

    [HttpGet("GetOrders")]
    [HasPermission(Permissions.AdminTickets)]
    public Task<ActionResult<AdminOrderPageDto>> GetOrders(OrderStatus? status, ServiceKind? kind,
        TicketSort sort = TicketSort.Newest, int page = 1, int pageSize = 50, bool refundRequestsOnly = false) =>
        Run<AdminOrderPageDto>(async () =>
        {
            var result = await requests.AdminPage(status, kind, sort, page, pageSize, refundRequestsOnly);
            var unread = await messages.Unread(result.Items.Select(o => o.Reference), MyId(), TicketMessageService.ForAdmins);
            foreach (var o in result.Items) o.UnreadMessages = unread.GetValueOrDefault(o.Reference);
            return Ok(result);
        }, "load orders");

    [HttpGet("GetOrderSummary")]
    [HasPermission(Permissions.AdminTickets)]
    public Task<ActionResult<AdminOrderSummaryDto>> GetOrderSummary(ServiceKind? kind, bool refundRequestsOnly = false) =>
        Run<AdminOrderSummaryDto>(async () => Ok(await orders.AdminSummary(kind, refundRequestsOnly)), "load the order summary");

    [HttpPost("SetOrderStatus")]
    [HasPermission(Permissions.AdminTickets)]
    public Task<ActionResult<AdminOrderDto>> SetOrderStatus(SetOrderStatusRequest request) =>
        Run<AdminOrderDto>(async () => await orders.SetStatus(request.TrackingCode, request.Status) is { } o
            ? Ok(await requests.AdminOne(o)) : NotFound(), "change an order's status");

    [HttpPost("RefundOrder")]
    [HasPermission(Permissions.AdminTickets)]
    public Task<ActionResult<AdminOrderDto>> RefundOrder(RefundOrderRequest request) =>
        Run<AdminOrderDto>(async () =>
        {
            await payments.Refund(request.TrackingCode, request.Amount, request.Cancel, MyId());
            var order = (await orders.Find(request.TrackingCode))!;
            await notify.Refunded(order, Math.Round(request.Amount, 2));
            return Ok(await requests.AdminOne(order));
        }, "refund an order");

    [HttpPost("DeclineRefundRequest")]
    [HasPermission(Permissions.AdminTickets)]
    public Task<ActionResult<AdminOrderDto>> DeclineRefundRequest(DeclineRefundRequest request) =>
        Run<AdminOrderDto>(async () =>
        {
            var order = await orders.DeclineRefundRequest(request.TrackingCode, request.Reply);
            await notify.RefundDeclined(order);
            logger.LogInformation("User {AdminId} declined the refund request on ticket {Reference}", MyId(), order.Reference);
            return Ok(await requests.AdminOne(order));
        }, "decline a refund request");

    [HttpPost("DecideRequest")]
    [HasPermission(Permissions.AdminTickets)]
    public Task<ActionResult<AdminOrderDto>> DecideRequest(DecideRequestRequest request) =>
        Run<AdminOrderDto>(async () => Ok(await requests.Decide(request.RequestId, request.Approve, MyId())),
            "decide a booster request");

    [HttpPost("MarkDiscordGroupReady")]
    [HasPermission(Permissions.AdminTickets)]
    public Task<ActionResult<AdminOrderDto>> MarkDiscordGroupReady(TicketActionRequest request) =>
        Run<AdminOrderDto>(async () => await orders.MarkDiscordGroupReady(request.TrackingCode) is { } o
            ? Ok(await requests.AdminOne(o)) : NotFound(), "mark a Discord group ready");

    // users

    // reviews

    [HttpGet("GetReviews")]
    [HasPermission(Permissions.AdminReviews)]
    public Task<ActionResult<List<AdminReviewDto>>> GetReviews() =>
        Run<List<AdminReviewDto>>(async () => Ok(await reviews.AdminList()), "load reviews");

    [HttpPost("SetReviewHidden")]
    [HasPermission(Permissions.AdminReviews)]
    public Task<ActionResult<bool>> SetReviewHidden(SetReviewHiddenRequest request) =>
        Run<bool>(async () => await reviews.SetHidden(request.Id, request.Hidden, AccountService.Id(User)) ? Ok(true) : NotFound(),
            "hide a review");

    [HttpGet("GetUsers")]
    [HasPermission(Permissions.AdminUsers)]
    public Task<ActionResult<List<UserDto>>> GetUsers() =>
        Run<List<UserDto>>(async () => Ok(await accounts.List()), "load users");

    [HttpPost("SetUserRole")]
    [HasPermission(Permissions.AdminUsers)]
    public Task<ActionResult<UserDto>> SetUserRole(SetUserRoleRequest request) =>
        Run<UserDto>(async () =>
        {
            var before = (await accounts.List()).FirstOrDefault(u => u.Id == request.UserId);
            var after = await accounts.SetRole(MyId(), request.UserId, request.Role);
            // granting the role someone asked for at sign-up answers their request
            if (before?.RequestedRole == request.Role)
                notify.RoleRequestDecided(before.Email, before.DisplayName, request.Role, approved: true);
            return Ok(after);
        }, "set a user's role");

    [HttpPost("DeclineRoleRequest")]
    [HasPermission(Permissions.AdminUsers)]
    public Task<ActionResult<UserDto>> DeclineRoleRequest(long userId) =>
        Run<UserDto>(async () =>
        {
            var before = (await accounts.List()).FirstOrDefault(u => u.Id == userId);
            var after = await accounts.DeclineRoleRequest(userId);
            if (before?.RequestedRole is { } asked)
                notify.RoleRequestDecided(before.Email, before.DisplayName, asked, approved: false);
            return Ok(after);
        }, "decline a role request");

    // roles

    [HttpGet("GetRoles")]
    [HasPermission(Permissions.AdminRoles)]
    public Task<ActionResult<RolesDto>> GetRoles() =>
        Run<RolesDto>(async () => Ok(await permissions.Describe()), "load roles");

    [HttpPost("SetRolePermissions")]
    [HasPermission(Permissions.AdminRoles)]
    public Task<ActionResult<RolesDto>> SetRolePermissions(SetRolePermissionsRequest request) =>
        Run<RolesDto>(async () =>
        {
            await permissions.Set(request.Role, request.Permissions);
            logger.LogInformation("User {UserId} set {Role}'s permissions to {Permissions}",
                MyId(), request.Role, string.Join(", ", request.Permissions));
            return Ok(await permissions.Describe());
        }, "set a role's permissions");

    private long MyId() => AccountService.Id(User) ?? throw new AccountException("Please sign in again.");
}
