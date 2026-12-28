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
    RoleApplicationService applications,
    PaymentService payments, PayPalService payPal,
    NotificationService notify,
    TicketMessageService messages,
    TicketEvidenceService evidence,
    TicketAgreementService agreements,
    TicketEvidenceReport evidenceReport,
    PayoutService payouts,
    ILogger<AdminController> logger) : AppControllerBase(logger)
{
    // services

    [HttpGet("GetServices")]
    [HasPermission(Permissions.AdminServices)]
    public Task<ActionResult<List<BoostService>>> GetServices() =>
        Run<List<BoostService>>(async () => Ok((await catalog.GetAll()).Where(s => s.Kind != ServiceKind.Custom).ToList()), "load services");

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
        TicketSort sort = TicketSort.Newest, int page = 1, int pageSize = 50, bool refundRequestsOnly = false, bool removed = false) =>
        Run<AdminOrderPageDto>(async () =>
        {
            var result = await requests.AdminPage(status, kind, sort, page, pageSize, refundRequestsOnly, removed);
            var unread = await messages.Unread(result.Items.Select(o => o.Reference), MyId(), TicketMessageService.ForAdmins);
            foreach (var o in result.Items) o.UnreadMessages = unread.GetValueOrDefault(o.Reference);
            return Ok(result);
        }, "load orders");

    [HttpGet("GetOrderSummary")]
    [HasPermission(Permissions.AdminTickets)]
    public Task<ActionResult<AdminOrderSummaryDto>> GetOrderSummary(ServiceKind? kind, bool refundRequestsOnly = false, bool removed = false) =>
        Run<AdminOrderSummaryDto>(async () => Ok(await orders.AdminSummary(kind, refundRequestsOnly, removed)), "load the order summary");

    [HttpPost("SetOrderStatus")]
    [HasPermission(Permissions.AdminTickets)]
    public Task<ActionResult<AdminOrderDto>> SetOrderStatus(SetOrderStatusRequest request) =>
        Run<AdminOrderDto>(async () =>
        {
            var before = (await orders.Find(request.TrackingCode))?.Status;
            if (await orders.SetStatus(request.TrackingCode, request.Status) is not { } o) return NotFound();
            if (before != o.Status)
                await evidence.Record(o.Id, TicketEventKinds.StatusChanged,
                    $"Changed the status from {before} to {o.Status}", TicketEvidenceService.AdminRole, MyId());
            // paid outside Stripe: a signature from the payment page counts from now
            if (before == OrderStatus.AwaitingPayment) await agreements.ConfirmAfterPayment(o.Id);
            return Ok(await requests.AdminOne(o));
        }, "change an order's status");

    // takes a ticket nobody needs off the list; its records are kept, and it can be put back
    [HttpPost("RemoveOrder")]
    [HasPermission(Permissions.AdminTickets)]
    public Task<ActionResult<AdminOrderDto>> RemoveOrder(TicketActionRequest request) =>
        Run<AdminOrderDto>(async () =>
        {
            if (await orders.Find(request.TrackingCode) is not { } order) return NotFound();
            if (await orders.RemoveBlocker(order) is { } reason) throw new OrderValidationException(reason);
            // an open card page could still be paid
            if (order.Status == OrderStatus.AwaitingPayment && !await payments.CloseCheckout(order))
                throw new OrderValidationException("The customer is paying for this ticket right now. Refresh the list.");
            if (!await orders.Remove(order)) throw new OrderValidationException("This ticket just changed. Refresh the list and try again.");
            await evidence.Record(order.Id, TicketEventKinds.StatusChanged,
                order.Status == OrderStatus.AwaitingPayment ? "Cancelled the unpaid ticket and removed it from the ticket list" : "Removed the ticket from the ticket list",
                TicketEvidenceService.AdminRole, MyId());
            return Ok(await requests.AdminOne((await orders.Find(request.TrackingCode))!));
        }, "remove a ticket");

    [HttpPost("PutBackOrder")]
    [HasPermission(Permissions.AdminTickets)]
    public Task<ActionResult<AdminOrderDto>> PutBackOrder(TicketActionRequest request) =>
        Run<AdminOrderDto>(async () =>
        {
            if (await orders.Find(request.TrackingCode) is not { RemovedAt: not null } order) return NotFound();
            await orders.PutBack(order.Id);
            await evidence.Record(order.Id, TicketEventKinds.StatusChanged, "Put the ticket back on the ticket list", TicketEvidenceService.AdminRole, MyId());
            return Ok(await requests.AdminOne((await orders.Find(request.TrackingCode))!));
        }, "put a ticket back");

    // the coaching was delivered: completes the ticket and pays its coaches and referrer through Stripe
    [HttpPost("CompleteOrder")]
    [HasPermission(Permissions.AdminTickets)]
    public Task<ActionResult<AdminOrderDto>> CompleteOrder(TicketActionRequest request) =>
        Run<AdminOrderDto>(async () => Ok(await requests.AdminOne(await payouts.Complete(request.TrackingCode, MyId()))),
            "complete a ticket");

    [HttpPost("RetryPayouts")]
    [HasPermission(Permissions.AdminTickets)]
    public Task<ActionResult<AdminOrderDto>> RetryPayouts(TicketActionRequest request) =>
        Run<AdminOrderDto>(async () => Ok(await requests.AdminOne(await payouts.Retry(request.TrackingCode, MyId()))),
            "retry a ticket's payouts");

    // paid some other way, so Stripe must not send it
    [HttpPost("SettlePayout")]
    [HasPermission(Permissions.AdminTickets)]
    public Task<ActionResult<AdminOrderDto>> SettlePayout(SettlePayoutRequest request) =>
        Run<AdminOrderDto>(async () => Ok(await requests.AdminOne(await payouts.Settle(request.PayoutId, MyId()))),
            "mark a payout paid outside Stripe");

    [HttpPost("RefundOrder")]
    [HasPermission(Permissions.AdminTickets)]
    public Task<ActionResult<AdminOrderDto>> RefundOrder(RefundOrderRequest request) =>
        Run<AdminOrderDto>(async () =>
        {
            if ((await orders.Find(request.TrackingCode))?.PayPalCaptureId is not null)
                await payPal.Refund(request.TrackingCode, request.Amount, request.Cancel, MyId());
            else await payments.Refund(request.TrackingCode, request.Amount, request.Cancel, MyId());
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
            await evidence.Record(order.Id, TicketEventKinds.RefundDeclined, $"Declined the refund request: {order.RefundRequestReply}",
                TicketEvidenceService.AdminRole, MyId());
            logger.LogInformation("User {AdminId} declined the refund request on ticket {Reference}", MyId(), order.Reference);
            return Ok(await requests.AdminOne(order));
        }, "decline a refund request");

    [HttpPost("DecideRequest")]
    [HasPermission(Permissions.AdminTickets)]
    public Task<ActionResult<AdminOrderDto>> DecideRequest(DecideRequestRequest request) =>
        Run<AdminOrderDto>(async () => Ok(await requests.Decide(request.RequestId, request.Approve, MyId())),
            "decide a booster request");

    // the customer needs another coach: takes the current one off, and the ticket goes back to the coaches' board
    [HttpPost("RemoveCoach")]
    [HasPermission(Permissions.AdminTickets)]
    public Task<ActionResult<AdminOrderDto>> RemoveCoach(RemoveCoachRequest request) =>
        Run<AdminOrderDto>(async () => Ok(await requests.RemoveCoach(request, MyId())),
            "take a coach off a ticket");

    [HttpPost("MarkDiscordGroupReady")]
    [HasPermission(Permissions.AdminTickets)]
    public Task<ActionResult<AdminOrderDto>> MarkDiscordGroupReady(TicketActionRequest request) =>
        Run<AdminOrderDto>(async () =>
        {
            if (await orders.MarkDiscordGroupReady(request.TrackingCode) is not { } o) return NotFound();
            await evidence.Record(o.Id, TicketEventKinds.DiscordReady, "Set up the Discord group with the customer and the coach",
                TicketEvidenceService.AdminRole, MyId());
            return Ok(await requests.AdminOne(o));
        }, "mark a Discord group ready");

    // everything kept about a ticket (agreement, payment, sessions, timeline, messages), for answering a chargeback
    [HttpGet("TicketEvidence")]
    [HasPermission(Permissions.AdminTickets)]
    public Task<ActionResult<TicketEvidenceDto>> TicketEvidence(Guid trackingCode) =>
        Run<TicketEvidenceDto>(async () => Ok(await evidenceReport.Build(trackingCode)), "load a ticket's evidence");

    // fills in the chargeback's evidence in Stripe from the ticket's records; an admin submits it in the dashboard
    [HttpPost("PrepareDisputeEvidence")]
    [HasPermission(Permissions.AdminTickets)]
    public Task<ActionResult<TicketEvidenceDto>> PrepareDisputeEvidence(TicketActionRequest request) =>
        Run<TicketEvidenceDto>(async () =>
        {
            await payments.PrepareDisputeEvidence(await evidenceReport.Build(request.TrackingCode), MyId());
            return Ok(await evidenceReport.Build(request.TrackingCode));
        }, "prepare dispute evidence");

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

    [HttpGet("GetReviewInvites")]
    [HasPermission(Permissions.AdminReviews)]
    public Task<ActionResult<List<ReviewInviteDto>>> GetReviewInvites() =>
        Run<List<ReviewInviteDto>>(async () => Ok(await reviews.Invites()), "load review invites");

    // returns the new invite with its token, the only time the token is shown
    [HttpPost("CreateReviewInvite")]
    [HasPermission(Permissions.AdminReviews)]
    public Task<ActionResult<ReviewInviteDto>> CreateReviewInvite(CreateReviewInviteRequest request) =>
        Run<ReviewInviteDto>(async () => Ok(await reviews.CreateInvite(AccountService.Id(User), request)), "make a review invite");

    [HttpPost("DeleteReviewInvite")]
    [HasPermission(Permissions.AdminReviews)]
    public Task<ActionResult<bool>> DeleteReviewInvite(ReviewInviteIdRequest request) =>
        Run<bool>(async () =>
        {
            await reviews.DeleteInvite(request.Id);
            return Ok(true);
        }, "delete a review invite");

    [HttpGet("GetUsers")]
    [HasPermission(Permissions.AdminUsers)]
    public Task<ActionResult<List<UserDto>>> GetUsers() =>
        Run<List<UserDto>>(async () => Ok(await accounts.List()), "load users");

    [HttpPost("SetUserRole")]
    [HasPermission(Permissions.AdminUsers)]
    public Task<ActionResult<UserDto>> SetUserRole(SetUserRoleRequest request) =>
        Run<UserDto>(async () => Ok(await accounts.SetRole(MyId(), request.UserId, request.Role)), "set a user's role");

    // coach and advertiser applications

    [HttpGet("GetApplications")]
    [HasPermission(Permissions.AdminUsers)]
    public Task<ActionResult<List<ApplicationAdminDto>>> GetApplications() =>
        Run<List<ApplicationAdminDto>>(async () => Ok(await applications.List()), "load applications");

    [HttpPost("DecideApplication")]
    [HasPermission(Permissions.AdminUsers)]
    public Task<ActionResult<bool>> DecideApplication(DecideApplicationRequest request) =>
        Run<bool>(async () =>
        {
            await applications.Decide(MyId(), request);
            return Ok(true);
        }, "decide an application");

    [HttpPost("CompleteOnboardingStep")]
    [HasPermission(Permissions.AdminUsers)]
    public Task<ActionResult<bool>> CompleteOnboardingStep(CompleteOnboardingStepRequest request) =>
        Run<bool>(async () =>
        {
            await applications.CompleteStep(MyId(), request);
            return Ok(true);
        }, "complete an onboarding step");

    [HttpPost("RecordSkillTest")]
    [HasPermission(Permissions.AdminUsers)]
    public Task<ActionResult<bool>> RecordSkillTest(RecordSkillTestRequest request) =>
        Run<bool>(async () =>
        {
            await applications.RecordTest(MyId(), request);
            return Ok(true);
        }, "record a skill test");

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
