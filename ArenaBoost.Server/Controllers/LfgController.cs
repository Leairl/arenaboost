using ArenaBoost.Server.Authorization;
using ArenaBoost.Server.Data;
using ArenaBoost.Server.Models;
using ArenaBoost.Server.Services;
using Microsoft.AspNetCore.Mvc;

namespace ArenaBoost.Server.Controllers;

// LFG: verified postings, the queue that groups players, and the groups themselves
[ApiController]
[Route("api/[controller]")]
public class LfgController(
    BattleNetService battleNet,
    LfgPostingService postings,
    LfgQueueService queue,
    LfgPaywallService paywall,
    ProfilePictureService pictures,
    AccountService accounts,
    PermissionService permissions,
    IConfiguration config,
    ILogger<LfgController> logger) : AppControllerBase(logger)
{
    // classes, specs, compositions and regions, for the forms and filters
    [HttpGet("Catalog")]
    public ActionResult<LfgCatalogDto> Catalog() => Ok(new LfgCatalogDto
    {
        Classes = LfgCatalog.Classes.Select(c => new LfgClassDto
        {
            Name = c.Name,
            Color = c.Color,
            Specs = c.Specs.Select(s => new LfgSpecDto { Key = LfgCatalog.SpecKey(c.Name, s.Name), Name = s.Name, Role = s.Role }).ToList(),
        }).ToList(),
        Comps = LfgCatalog.Comps.Select(c => new LfgCompDto { Key = c.Key, Bracket = c.Bracket, Label = c.Label, Slots = c.Slots.ToList() }).ToList(),
        Regions = BattleNetRegions.All.ToList(),
        DefaultRatingRange = queue.DefaultRatingRange,
        RatingRanges = LfgQueueService.Ranges.ToList(),
    });

    // the public board of active postings
    [HttpGet("Board")]
    public Task<ActionResult<LfgBoardDto>> Board(LfgBracket? bracket, LfgRole? role, string? region, string? className,
        int? minRating, int? maxRating, int page = 1, int pageSize = 30, LfgBoardSort sort = LfgBoardSort.Newest) =>
        Run<LfgBoardDto>(async () =>
        {
            var (items, total) = await postings.Board(bracket, role, region, className, minRating, maxRating, page, pageSize,
                AccountService.Id(User), sort);
            var (two, three) = await queue.Waiting();
            return Ok(new LfgBoardDto { Items = items, Total = total, Queued2v2 = two, Queued3v3 = three });
        }, "load the LFG board");

    // the player's Battle.net link, characters and postings
    [HttpGet("Me")]
    [HasPermission(Permissions.LfgUse)]
    public Task<ActionResult<LfgMeDto>> Me() =>
        Run<LfgMeDto>(async () => Ok(await Describe(MyId())), "load your LFG details");

    // starts the Battle.net sign-in; the browser goes here directly, not through the API client
    [HttpGet("ConnectBattleNet")]
    [HasPermission(Permissions.LfgUse)]
    [ApiExplorerSettings(IgnoreApi = true)]
    public IActionResult ConnectBattleNet(string region = "us")
    {
        try
        {
            return Redirect(battleNet.StartLink(MyId(), region.ToLowerInvariant(), CallbackUrl()));
        }
        catch (LfgException ex)
        {
            return Redirect($"/lfg?error={Uri.EscapeDataString(ex.Message)}");
        }
    }

    // Battle.net sends the player back here (register this URL on the Blizzard client)
    [HttpGet("BattleNetCallback")]
    [HasPermission(Permissions.LfgUse)]
    [ApiExplorerSettings(IgnoreApi = true)]
    public async Task<IActionResult> BattleNetCallback(string? code, string? state, string? error)
    {
        if (error is not null || code is null || state is null)
            return Redirect($"/lfg?error={Uri.EscapeDataString("Battle.net sign-in was cancelled.")}");
        try
        {
            var count = await battleNet.CompleteLink(MyId(), state, code, CallbackUrl());
            return Redirect($"/lfg?linked={count}");
        }
        catch (Exception ex) when (ex is LfgException or BlizzardUnavailableException)
        {
            return Redirect($"/lfg?error={Uri.EscapeDataString(ex.Message)}");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to link a Battle.net account");
            return Redirect($"/lfg?error={Uri.EscapeDataString("Linking Battle.net failed. Please try again.")}");
        }
    }

    // reads a character's PvP record from Blizzard again
    [HttpPost("RefreshCharacter")]
    [HasPermission(Permissions.LfgUse)]
    public Task<ActionResult<LfgCharacterDto>> RefreshCharacter(LfgIdRequest request) =>
        Run<LfgCharacterDto>(async () =>
        {
            var mine = await battleNet.Own(MyId(), request.Id);
            return Ok(BattleNetService.ToDto(await battleNet.RefreshPvp(mine.Id, force: true)));
        }, "refresh a character");

    [HttpPost("CreatePosting")]
    [HasPermission(Permissions.LfgUse)]
    public Task<ActionResult<LfgPostingDto>> CreatePosting(CreateLfgPostingRequest request) =>
        Run<LfgPostingDto>(async () => Ok(await postings.Create(MyId(), request)), "create an LFG posting");

    [HttpPost("ClosePosting")]
    [HasPermission(Permissions.LfgUse)]
    public Task<ActionResult<LfgMeDto>> ClosePosting(LfgIdRequest request) =>
        Run<LfgMeDto>(async () =>
        {
            await queue.LeaveForPosting(MyId(), request.Id);
            await postings.Close(MyId(), request.Id);
            return Ok(await Describe(MyId()));
        }, "close an LFG posting");

    // queue

    [HttpPost("Queue")]
    [HasPermission(Permissions.LfgUse)]
    public Task<ActionResult<LfgMeDto>> Queue(LfgQueueRequest request) =>
        Run<LfgMeDto>(async () =>
        {
            await queue.Enqueue(MyId(), request.Id, await IsLfgAdmin(), request.RatingRange);
            return Ok(await Describe(MyId()));
        }, "queue for LFG");

    // how far apart the group's ratings may be, changed while searching
    [HttpPost("SetQueueRange")]
    [HasPermission(Permissions.LfgUse)]
    public Task<ActionResult<LfgMeDto>> SetQueueRange(LfgQueueRangeRequest request) =>
        Run<LfgMeDto>(async () =>
        {
            await queue.SetRange(MyId(), request.Id, request.RatingRange);
            return Ok(await Describe(MyId()));
        }, "change your rating range");

    // leaves the queue, or declines a group that's still forming
    [HttpPost("LeaveQueue")]
    [HasPermission(Permissions.LfgUse)]
    public Task<ActionResult<LfgMeDto>> LeaveQueue(LfgIdRequest request) =>
        Run<LfgMeDto>(async () =>
        {
            await queue.Leave(MyId(), request.Id);
            return Ok(await Describe(MyId()));
        }, "leave the LFG queue");

    // groups

    [HttpGet("Group")]
    [HasPermission(Permissions.LfgUse)]
    public Task<ActionResult<LfgGroupDto>> Group(long id) =>
        Run<LfgGroupDto>(async () => Ok(await queue.Group(id, MyId(), await IsLfgAdmin())), "load an LFG group");

    [HttpPost("RespondToGroup")]
    [HasPermission(Permissions.LfgUse)]
    public Task<ActionResult<LfgGroupDto>> RespondToGroup(LfgRespondRequest request) =>
        Run<LfgGroupDto>(async () => Ok(await queue.Respond(MyId(), request.GroupId, request.Accept)), "answer an LFG group");

    [HttpGet("GroupMessages")]
    [HasPermission(Permissions.LfgUse)]
    public Task<ActionResult<List<TicketMessageDto>>> GroupMessages(long id) =>
        Run<List<TicketMessageDto>>(async () => Ok(await queue.Messages(MyId(), await IsLfgAdmin(), id)), "load group messages");

    [HttpPost("PostGroupMessage")]
    [HasPermission(Permissions.LfgUse)]
    public Task<ActionResult<TicketMessageDto>> PostGroupMessage(LfgGroupMessageRequest request) =>
        Run<TicketMessageDto>(async () =>
        {
            var me = await accounts.Get(User) ?? throw new AccountException("Please sign in again.");
            return Ok(await queue.PostMessage(me.Id, await IsLfgAdmin(), me.DisplayName, request));
        }, "post a group message");

    // a member or an admin shares the Discord invite and marks the Discord group as set up
    [HttpPost("SetGroupDiscord")]
    [HasPermission(Permissions.LfgUse)]
    public Task<ActionResult<LfgGroupDto>> SetGroupDiscord(LfgDiscordRequest request) =>
        Run<LfgGroupDto>(async () =>
        {
            var me = await accounts.Get(User) ?? throw new AccountException("Please sign in again.");
            return Ok(await queue.SetDiscord(me.Id, await IsLfgAdmin(), me.DisplayName, request));
        }, "set a group's Discord");

    // membership (the queue's paywall)

    // starts Stripe Checkout for the monthly membership and returns the page to send the player to
    [HttpPost("Subscribe")]
    [HasPermission(Permissions.LfgUse)]
    public Task<ActionResult<CheckoutDto>> Subscribe() =>
        Run<CheckoutDto>(async () =>
        {
            var me = await accounts.Get(User) ?? throw new AccountException("Please sign in again.");
            return Ok(new CheckoutDto { Url = await paywall.StartCheckout(me, $"{Request.Scheme}://{Request.Host}") });
        }, "start an LFG membership");

    // back from Stripe: checks the payment and returns the player's LFG details
    [HttpPost("ConfirmSubscription")]
    [HasPermission(Permissions.LfgUse)]
    public Task<ActionResult<LfgMeDto>> ConfirmSubscription() =>
        Run<LfgMeDto>(async () =>
        {
            await paywall.Confirm(MyId());
            return Ok(await Describe(MyId()));
        }, "confirm an LFG membership");

    [HttpPost("CancelSubscription")]
    [HasPermission(Permissions.LfgUse)]
    public Task<ActionResult<LfgMeDto>> CancelSubscription() =>
        Run<LfgMeDto>(async () =>
        {
            await paywall.SetCancelAtPeriodEnd(MyId(), cancel: true);
            return Ok(await Describe(MyId()));
        }, "cancel an LFG membership");

    [HttpPost("ResumeSubscription")]
    [HasPermission(Permissions.LfgUse)]
    public Task<ActionResult<LfgMeDto>> ResumeSubscription() =>
        Run<LfgMeDto>(async () =>
        {
            await paywall.SetCancelAtPeriodEnd(MyId(), cancel: false);
            return Ok(await Describe(MyId()));
        }, "resume an LFG membership");

    // admin

    [HttpGet("AdminSettings")]
    [HasPermission(Permissions.AdminLfg)]
    public Task<ActionResult<LfgSettingsDto>> AdminSettings() =>
        Run<LfgSettingsDto>(async () => Ok(await paywall.AdminSettings()), "load LFG settings");

    [HttpPost("AdminUpdateSettings")]
    [HasPermission(Permissions.AdminLfg)]
    public Task<ActionResult<LfgSettingsDto>> AdminUpdateSettings(LfgSettingsDto request) =>
        Run<LfgSettingsDto>(async () =>
        {
            var result = await paywall.UpdateSettings(request);
            logger.LogInformation("User {AdminId} set the LFG membership to {Price}/month (paywall {On})", MyId(), result.MonthlyPrice, result.PaywallEnabled);
            return Ok(result);
        }, "update LFG settings");

    [HttpGet("AdminGroups")]
    [HasPermission(Permissions.AdminLfg)]
    public Task<ActionResult<LfgAdminGroupsDto>> AdminGroups() =>
        Run<LfgAdminGroupsDto>(async () => Ok(new LfgAdminGroupsDto { Groups = await queue.AdminGroups() }), "load LFG groups");

    [HttpPost("AdminCloseGroup")]
    [HasPermission(Permissions.AdminLfg)]
    public Task<ActionResult<LfgAdminGroupsDto>> AdminCloseGroup(LfgIdRequest request) =>
        Run<LfgAdminGroupsDto>(async () =>
        {
            await queue.AdminClose(request.Id);
            logger.LogInformation("User {AdminId} closed LFG group {GroupId}", MyId(), request.Id);
            return Ok(new LfgAdminGroupsDto { Groups = await queue.AdminGroups() });
        }, "close an LFG group");

    // takes down the poster's profile picture when it doesn't belong on the board
    [HttpPost("AdminRemovePostingPicture")]
    [HasPermission(Permissions.AdminLfg)]
    public Task<ActionResult<bool>> AdminRemovePostingPicture(LfgIdRequest request) =>
        Run<bool>(async () =>
        {
            var posterId = await postings.PosterOf(request.Id);
            await pictures.Remove(posterId);
            logger.LogInformation("User {AdminId} removed the profile picture of user {UserId} (LFG posting {PostingId})",
                MyId(), posterId, request.Id);
            return Ok(true);
        }, "remove a profile picture");

    private async Task<LfgMeDto> Describe(long userId)
    {
        var link = await battleNet.Link(userId);
        return new LfgMeDto
        {
            BlizzardEnabled = battleNet.Enabled,
            BattleTag = link?.BattleTag,
            Region = link?.Region,
            LinkedAt = link?.LinkedAt,
            Characters = (await battleNet.Characters(userId)).Select(BattleNetService.ToDto).ToList(),
            Postings = await postings.Mine(userId),
            Queue = await queue.Mine(userId),
            Subscription = await paywall.Status(userId, await IsLfgAdmin()),
        };
    }

    // the public address when set, so it matches the redirect URI registered with Blizzard
    private string CallbackUrl() =>
        $"{(string.IsNullOrWhiteSpace(config["App:PublicUrl"]) ? $"{Request.Scheme}://{Request.Host}" : config["App:PublicUrl"]!.TrimEnd('/'))}/api/Lfg/BattleNetCallback";

    private async Task<bool> IsLfgAdmin() => (await permissions.For(User)).Contains(Permissions.AdminLfg);


    private long MyId() => AccountService.Id(User) ?? throw new AccountException("Please sign in again.");
}
