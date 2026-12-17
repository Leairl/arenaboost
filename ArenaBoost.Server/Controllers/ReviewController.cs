using ArenaBoost.Server.Models;
using ArenaBoost.Server.Services;
using Microsoft.AspNetCore.Mvc;

namespace ArenaBoost.Server.Controllers;

// customer reviews: written with a completed ticket's tracking code, shown on the home page
[ApiController]
[Route("api/[controller]")]
public class ReviewController(ReviewService reviews, ILogger<ReviewController> logger) : AppControllerBase(logger)
{
    [HttpGet("Public")]
    public Task<ActionResult<ReviewSummaryDto>> Public() =>
        Run<ReviewSummaryDto>(async () => Ok(await reviews.Public()), "load reviews");

    // 204 when the ticket has no review yet
    [HttpGet("ForTicket")]
    public Task<ActionResult<ReviewDto>> ForTicket(Guid trackingCode) =>
        Run<ReviewDto>(async () => await reviews.ForTicket(trackingCode) is { } r ? Ok(r) : NoContent(), "load a ticket's review");

    [HttpPost("Create")]
    public Task<ActionResult<ReviewDto>> Create(CreateReviewRequest request) =>
        Run<ReviewDto>(async () => Ok(await reviews.Create(request)), "add a review");

    // an invite link a customer we served off the site opened: who it's for, and their review if they wrote one
    [HttpGet("Invite")]
    public Task<ActionResult<ReviewInviteInfoDto>> Invite(string token) =>
        Run<ReviewInviteInfoDto>(async () => Ok(await reviews.InviteInfo(token)), "load a review invite");

    [HttpPost("CreateFromInvite")]
    public Task<ActionResult<ReviewDto>> CreateFromInvite(CreateInvitedReviewRequest request) =>
        Run<ReviewDto>(async () => Ok(await reviews.CreateFromInvite(request)), "add an invited review");
}
