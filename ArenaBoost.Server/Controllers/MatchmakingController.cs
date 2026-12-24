using ArenaBoost.Server.Authorization;
using ArenaBoost.Server.Data;
using ArenaBoost.Server.Models;
using ArenaBoost.Server.Services;
using Microsoft.AspNetCore.Mvc;

namespace ArenaBoost.Server.Controllers;

// Matchmaking: the monthly subscription, and the partner and VOD review requests subscribers send staff
[ApiController]
[Route("api/[controller]")]
public class MatchmakingController(
    MembershipService membership,
    MatchmakingService matchmaking,
    AccountService accounts,
    PermissionService permissions,
    ILogger<MatchmakingController> logger) : AppControllerBase(logger)
{
    // for the services list
    [HttpGet("Offer")]
    public async Task<ActionResult<MatchmakingOfferDto>> Offer() => Ok(await membership.Offer());

    [HttpGet("Mine")]
    [HasPermission(Permissions.MatchmakingUse)]
    public Task<ActionResult<MatchmakingDto>> Mine() =>
        Run<MatchmakingDto>(async () => Ok(await matchmaking.Mine(MyId(), await IsStaff())), "load your matchmaking");

    // starts Stripe Checkout for the monthly subscription and returns the page to send the user to;
    // the ticked boxes: the service policy (and that the account is NA), and the cancellation and refund policy with the monthly charge
    [HttpPost("Subscribe")]
    [HasPermission(Permissions.MatchmakingUse)]
    public Task<ActionResult<CheckoutDto>> Subscribe(bool acceptPolicy, bool acceptRefunds) =>
        Run<CheckoutDto>(async () =>
        {
            var me = await accounts.Get(User) ?? throw new AccountException("Please sign in again.");
            return Ok(new CheckoutDto { Url = await membership.StartCheckout(me, acceptPolicy, acceptRefunds, $"{Request.Scheme}://{Request.Host}") });
        }, "start a matchmaking subscription");

    // back from Stripe: checks the payment, so the subscription starts even if the webhook is slow
    [HttpPost("ConfirmSubscription")]
    [HasPermission(Permissions.MatchmakingUse)]
    public Task<ActionResult<MatchmakingDto>> ConfirmSubscription() =>
        Run<MatchmakingDto>(async () =>
        {
            await membership.Confirm(MyId());
            return Ok(await matchmaking.Mine(MyId(), await IsStaff()));
        }, "confirm a matchmaking subscription");

    [HttpPost("CancelSubscription")]
    [HasPermission(Permissions.MatchmakingUse)]
    public Task<ActionResult<MatchmakingDto>> CancelSubscription() =>
        Run<MatchmakingDto>(async () =>
        {
            await membership.SetCancelAtPeriodEnd(MyId(), cancel: true);
            return Ok(await matchmaking.Mine(MyId(), await IsStaff()));
        }, "cancel a matchmaking subscription");

    [HttpPost("ResumeSubscription")]
    [HasPermission(Permissions.MatchmakingUse)]
    public Task<ActionResult<MatchmakingDto>> ResumeSubscription() =>
        Run<MatchmakingDto>(async () =>
        {
            await membership.SetCancelAtPeriodEnd(MyId(), cancel: false);
            return Ok(await matchmaking.Mine(MyId(), await IsStaff()));
        }, "resume a matchmaking subscription");

    [HttpPost("Request")]
    [HasPermission(Permissions.MatchmakingUse)]
    public Task<ActionResult<MatchmakingDto>> SendRequest(CreateMatchmakingRequest request) =>
        Run<MatchmakingDto>(async () => Ok(await matchmaking.Create(MyId(), await IsStaff(), request)), "send a matchmaking request");

    [HttpPost("CancelRequest")]
    [HasPermission(Permissions.MatchmakingUse)]
    public Task<ActionResult<MatchmakingDto>> CancelRequest(MatchmakingIdRequest request) =>
        Run<MatchmakingDto>(async () => Ok(await matchmaking.Cancel(MyId(), await IsStaff(), request.Id)), "cancel a matchmaking request");

    // admin

    [HttpGet("AdminRequests")]
    [HasPermission(Permissions.AdminMatchmaking)]
    public Task<ActionResult<List<AdminMatchmakingRequestDto>>> AdminRequests(bool includeFinished = false) =>
        Run<List<AdminMatchmakingRequestDto>>(async () => Ok(await matchmaking.AdminList(includeFinished)), "load matchmaking requests");

    [HttpPost("AdminUpdateRequest")]
    [HasPermission(Permissions.AdminMatchmaking)]
    public Task<ActionResult<List<AdminMatchmakingRequestDto>>> AdminUpdateRequest(AdminUpdateMatchmakingRequest request) =>
        Run<List<AdminMatchmakingRequestDto>>(async () =>
        {
            await matchmaking.AdminUpdate(MyId(), request);
            return Ok(await matchmaking.AdminList(includeFinished: false));
        }, "update a matchmaking request");

    [HttpGet("AdminSettings")]
    [HasPermission(Permissions.AdminMatchmaking)]
    public Task<ActionResult<MatchmakingSettingsDto>> AdminSettings() =>
        Run<MatchmakingSettingsDto>(async () => Ok(await membership.AdminSettings()), "load matchmaking settings");

    [HttpPost("AdminUpdateSettings")]
    [HasPermission(Permissions.AdminMatchmaking)]
    public Task<ActionResult<MatchmakingSettingsDto>> AdminUpdateSettings(MatchmakingSettingsDto request) =>
        Run<MatchmakingSettingsDto>(async () =>
        {
            var result = await membership.UpdateSettings(request);
            logger.LogInformation("User {AdminId} set Matchmaking to {Price}/month (on sale {On})", MyId(), result.MonthlyPrice, result.OnSale);
            return Ok(result);
        }, "update matchmaking settings");

    // staff who answer requests don't need a subscription of their own
    private async Task<bool> IsStaff() => (await permissions.For(User)).Contains(Permissions.AdminMatchmaking);

    private long MyId() => AccountService.Id(User) ?? throw new AccountException("Please sign in again.");
}
