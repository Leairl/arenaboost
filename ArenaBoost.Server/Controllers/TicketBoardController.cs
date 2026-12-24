using ArenaBoost.Server.Authorization;
using ArenaBoost.Server.Data;
using ArenaBoost.Server.Models;
using ArenaBoost.Server.Services;
using Microsoft.AspNetCore.Mvc;

namespace ArenaBoost.Server.Controllers;

// what advertisers and boosters see of the tickets they work on
[ApiController]
[Route("api/[controller]")]
public class TicketBoardController(
    OrderService orders,
    TicketRequestService requests,
    AccountService accounts,
    PermissionService permissions,
    TicketMessageService messages,
    TicketEvidenceService evidence,
    NotificationService notify,
    ILogger<TicketBoardController> logger) : AppControllerBase(logger)
{
    [HttpGet("Advertiser")]
    [HasPermission(Permissions.TicketsViewReferred)]
    public Task<ActionResult<AdvertiserDashboardDto>> Advertiser() =>
        Run<AdvertiserDashboardDto>(async () =>
        {
            var me = await Me();
            var withEarnings = await Can(Permissions.EarningsView);
            var (tickets, earnings) = await orders.ListAdvertised(me.Id, withEarnings);
            return Ok(new AdvertiserDashboardDto
            {
                ReferralCode = await accounts.ReferralCode(User),
                Tickets = tickets,
                Earnings = withEarnings ? earnings : null,
            });
        }, "load the advertiser dashboard");

    [HttpGet("Open")]
    [HasPermission(Permissions.TicketsViewOpen)]
    public Task<ActionResult<List<BoardTicketDto>>> Open() =>
        Run<List<BoardTicketDto>>(async () =>
            Ok(await requests.Board((await Me()).Id, await Can(Permissions.EarningsView))), "load open tickets");

    [HttpPost("Request")]
    [HasPermission(Permissions.TicketsRequest)]
    public Task<ActionResult<List<BoardTicketDto>>> RequestTicket(RequestTicketRequest request) =>
        Run<List<BoardTicketDto>>(async () =>
        {
            var me = await Me();
            await requests.Request(request.Reference, me);
            return Ok(await requests.Board(me.Id, await Can(Permissions.EarningsView)));
        }, "request a ticket");

    // the coach says the job is done; it shows up for admins to confirm
    [HttpPost("MarkFinished")]
    [HasPermission(Permissions.TicketsViewAssigned)]
    public Task<ActionResult<BoosterJobsDto>> MarkFinished(RequestTicketRequest request) =>
        Run<BoosterJobsDto>(async () =>
        {
            var me = await Me();
            // delivery has to be on record first: it's what answers a chargeback. Someone else's ticket falls through to
            // MarkFinishedByCoach, which refuses it without saying anything about it
            if (await orders.FindByReference(request.Reference) is { Status: OrderStatus.InProgress, CoachFinishedAt: null } job
                && job.HasCoach(me.Id) && !await evidence.HasSession(job.Id))
                throw new OrderValidationException("Log at least one session, with proof, before you mark this ticket finished.");
            var order = await orders.MarkFinishedByCoach(request.Reference, me.Id);
            await evidence.Record(order.Id, TicketEventKinds.CoachFinished, "Marked the work finished", TicketEvidenceService.CoachRole, me.Id);
            return Ok(await Jobs(me.Id));
        }, "mark a job finished");

    // the coach logs a session they held; the customer is asked to confirm it
    [HttpPost("LogSession")]
    [HasPermission(Permissions.TicketsViewAssigned)]
    public Task<ActionResult<TicketSessionsDto>> LogSession(LogSessionRequest request) =>
        Run<TicketSessionsDto>(async () =>
        {
            var me = await Me();
            var order = await CoachOrder(request.Reference, me.Id);
            var session = await evidence.LogSession(order, me.Id, request);
            await notify.SessionLogged(order, session.HeldAt, session.Minutes);
            return Ok(new TicketSessionsDto { Sessions = await evidence.Sessions(order.Id) });
        }, "log a session");

    [HttpGet("JobSessions")]
    [HasPermission(Permissions.TicketsViewAssigned)]
    public Task<ActionResult<TicketSessionsDto>> JobSessions(string reference) =>
        Run<TicketSessionsDto>(async () =>
        {
            var order = await CoachOrder(reference, (await Me()).Id);
            return Ok(new TicketSessionsDto { Sessions = await evidence.Sessions(order.Id) });
        }, "load a job's sessions");

    // a ticket that isn't the coach's looks the same as one that doesn't exist
    private async Task<Order> CoachOrder(string reference, long coachId) =>
        await orders.FindByReference(reference) is { } o && o.HasCoach(coachId) ? o : throw new OrderNotFoundException();

    [HttpGet("MyJobs")]
    [HasPermission(Permissions.TicketsViewAssigned)]
    public Task<ActionResult<BoosterJobsDto>> MyJobs() =>
        Run<BoosterJobsDto>(async () => Ok(await Jobs((await Me()).Id)), "load the booster's jobs");

    // the conversation on a job: the coach talks with the customer and admins
    [HttpGet("JobMessages")]
    [HasPermission(Permissions.TicketsViewAssigned)]
    public Task<ActionResult<List<TicketMessageDto>>> JobMessages(string reference) =>
        Run<List<TicketMessageDto>>(async () => Ok(await messages.ListForCoach(reference, (await Me()).Id)), "load a job's messages");

    [HttpPost("PostJobMessage")]
    [HasPermission(Permissions.TicketsViewAssigned)]
    public Task<ActionResult<TicketMessageDto>> PostJobMessage(PostJobMessageRequest request) =>
        Run<TicketMessageDto>(async () => Ok(await messages.PostForCoach(request, await Me())), "post a message on a job");

    // the coach's jobs, with earnings when they may see them and new messages per job
    private async Task<BoosterJobsDto> Jobs(long coachId)
    {
        var withEarnings = await Can(Permissions.EarningsView);
        var (jobs, past, earnings) = await orders.ListAssigned(coachId, withEarnings);
        var unread = await messages.Unread(jobs.Select(j => j.Reference), coachId, TicketMessageService.ForCoaches);
        foreach (var j in jobs) j.UnreadMessages = unread.GetValueOrDefault(j.Reference);
        return new BoosterJobsDto { Jobs = jobs, PastJobs = withEarnings ? past : null, Earnings = withEarnings ? earnings : null };
    }

    private async Task<bool> Can(string permission) => (await permissions.For(User)).Contains(permission);

    private async Task<AppUser> Me() =>
        await accounts.Get(User) ?? throw new AccountException("Please sign in again.");
}
