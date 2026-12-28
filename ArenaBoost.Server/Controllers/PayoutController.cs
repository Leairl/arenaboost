using ArenaBoost.Server.Authorization;
using ArenaBoost.Server.Data;
using ArenaBoost.Server.Models;
using ArenaBoost.Server.Services;
using Microsoft.AspNetCore.Mvc;

namespace ArenaBoost.Server.Controllers;

// a coach's or advertiser's own Stripe account and what they've been paid
[ApiController]
[Route("api/[controller]")]
[HasPermission(Permissions.EarningsView)]
public class PayoutController(ConnectService connect, ILogger<PayoutController> logger) : AppControllerBase(logger)
{
    [HttpGet("Mine")]
    public Task<ActionResult<PayoutsDto>> Mine() =>
        Run<PayoutsDto>(async () => Ok(await connect.Mine(MyId())), "load payouts");

    // back from Stripe: checks the account there instead of waiting for the webhook
    [HttpPost("Refresh")]
    public Task<ActionResult<PayoutsDto>> Refresh() =>
        Run<PayoutsDto>(async () => Ok(await connect.Refresh(MyId())), "refresh a Stripe account");

    // starts or resumes onboarding
    [HttpPost("SetupLink")]
    public Task<ActionResult<StripeLinkDto>> SetupLink() =>
        Run<StripeLinkDto>(async () => Ok(new StripeLinkDto
        {
            Url = await connect.SetupLink(MyId(), Origin),
        }), "open Stripe setup");

    // where to send their part of tickets paid with PayPal or Venmo
    [HttpPost("SavePayPal")]
    public Task<ActionResult<PayoutsDto>> SavePayPal(SavePayPalPayoutRequest request) =>
        Run<PayoutsDto>(async () => Ok(await connect.SavePayPal(MyId(), request)), "save where PayPal payouts go");

    [HttpPost("DashboardLink")]
    public Task<ActionResult<StripeLinkDto>> DashboardLink() =>
        Run<StripeLinkDto>(async () => Ok(new StripeLinkDto { Url = await connect.DashboardLink(MyId(), Origin) }), "open a Stripe dashboard");

    private string Origin => $"{Request.Scheme}://{Request.Host}";

    private long MyId() => AccountService.Id(User) ?? throw new AccountException("Please sign in again.");
}
