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
    public Task<ActionResult<List<AdminOrderDto>>> GetOrders(OrderStatus? status) =>
        Run<List<AdminOrderDto>>(async () => Ok(await requests.AdminList(status)), "load orders");

    [HttpPost("SetOrderStatus")]
    [HasPermission(Permissions.AdminTickets)]
    public Task<ActionResult<AdminOrderDto>> SetOrderStatus(SetOrderStatusRequest request) =>
        Run<AdminOrderDto>(async () => await orders.SetStatus(request.TrackingCode, request.Status) is { } o
            ? Ok(await requests.AdminOne(o)) : NotFound(), "change an order's status");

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
        Run<UserDto>(async () => Ok(await accounts.SetRole(MyId(), request.UserId, request.Role)), "set a user's role");

    [HttpPost("DeclineRoleRequest")]
    [HasPermission(Permissions.AdminUsers)]
    public Task<ActionResult<UserDto>> DeclineRoleRequest(long userId) =>
        Run<UserDto>(async () => Ok(await accounts.DeclineRoleRequest(userId)), "decline a role request");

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
