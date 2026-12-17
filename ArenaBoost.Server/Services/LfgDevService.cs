using ArenaBoost.Server.Data;
using ArenaBoost.Server.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace ArenaBoost.Server.Services;

// Development only (Blizzard:Fake): test players to queue against, so one person signed in as a buyer can try the
// LFG queue with characters of different experience and see who each one is matched with.
//
// Test players sit in rating bands 150 apart, all within 30 of their band, so any rated character has a band within
// the default ±100. They queue with the widest rating range, so the range the real player picks is the one that
// counts. Groups only form when the others are one of the compositions each player listed, so each band's
// test players are given compositions that never make a group of test players alone, only one with you:
//   2v2: a Restoration Druid who takes any DPS but Fury, and a Fury Warrior who takes any healer
//        → a DPS gets the Druid, a healer gets the Warrior
//   3v3: a Holy Paladin who takes any DPS (but Havoc or Marksmanship) with a Windwalker; a Windwalker who takes the
//        Paladin with any DPS (but those two); Havoc and Marksmanship who take any healer with each other
//        → a healer gets Havoc + Marksmanship, a DPS gets the Paladin + Windwalker
//        and a Restoration Druid and a Fury Warrior who take each other with any DPS but the other test players'
//        → a DPS can also ask for Restoration Druid + Fury Warrior
// They accept every group they're offered (LfgDevBots).
public class LfgDevService(
    AppDbContext db,
    UserManager<AppUser> users,
    IBlizzardApi blizzard,
    IWebHostEnvironment env,
    BattleNetService battleNet,
    LfgPostingService postings,
    LfgQueueService queue,
    ILogger<LfgDevService> logger)
{
    public const string EmailDomain = "lfg-test.invalid";
    public static readonly int[] Bands = [.. Enumerable.Range(0, 10).Select(i => 1400 + i * 150)];

    public bool Enabled => env.IsDevelopment() && blizzard is FakeBlizzardApi;

    private record Slot(string Email, LfgBracket Bracket, string BotKey, int Rating, List<List<string>> Comps);

    private static string Key(string botKey)
    {
        var bot = FakeBlizzardApi.BotPersonas.First(p => p.Key == botKey);
        return LfgCatalog.SpecKey(bot.ClassName, bot.Spec);
    }

    private static IEnumerable<string> DpsBut(params string[] botKeys)
    {
        var left = botKeys.Select(Key).ToHashSet();
        return LfgCatalog.DpsSpecs().Where(k => !left.Contains(k));
    }

    // the test players: who they are, which bracket, at what rating, and the compositions they queue in
    private static IEnumerable<Slot> Slots()
    {
        const LfgBracket two = LfgBracket.TwoVsTwo, three = LfgBracket.ThreeVsThree;
        foreach (var band in Bands)
        {
            yield return new($"2v2-{band}-healer@{EmailDomain}", two, "Grove", band, DpsBut("Fury").Select(k => new List<string> { k }).ToList());
            yield return new($"2v2-{band}-dps@{EmailDomain}", two, "Fury", band + 10, [[LfgCatalog.AnyHealer]]);
            yield return new($"3v3-{band}-healer@{EmailDomain}", three, "Holy", band,
                DpsBut("Havoc", "Marks", "Wind").Select(k => new List<string> { k, Key("Wind") }).ToList());
            yield return new($"3v3-{band}-havoc@{EmailDomain}", three, "Havoc", band + 10, [[LfgCatalog.AnyHealer, Key("Marks")]]);
            yield return new($"3v3-{band}-marks@{EmailDomain}", three, "Marks", band + 20, [[LfgCatalog.AnyHealer, Key("Havoc")]]);
            yield return new($"3v3-{band}-wind@{EmailDomain}", three, "Wind", band + 30,
                DpsBut("Havoc", "Marks").Select(k => new List<string> { Key("Holy"), k }).ToList());
            // 5 and 15 above the band, so their names differ from the 2v2 Druid and Warrior's
            yield return new($"3v3-{band}-druid@{EmailDomain}", three, "Grove", band + 5,
                DpsBut("Havoc", "Marks", "Wind", "Fury").Select(k => new List<string> { k, Key("Fury") }).ToList());
            yield return new($"3v3-{band}-fury@{EmailDomain}", three, "Fury", band + 15,
                DpsBut("Havoc", "Marks", "Wind").Select(k => new List<string> { Key("Grove"), k }).ToList());
        }
    }

    private void EnsureEnabled()
    {
        if (!Enabled) throw new LfgException("LFG test tools only run in development with Blizzard:Fake=true.");
    }

    public async Task<List<long>> BotIds() =>
        await db.Users.AsNoTracking().Where(u => u.Email!.EndsWith("@" + EmailDomain)).Select(u => u.Id).ToListAsync();

    public async Task<LfgDevStatusDto> Status()
    {
        if (!Enabled) return new LfgDevStatusDto();
        var result = new LfgDevStatusDto
        {
            Enabled = true,
            Bands = [.. Bands],
            Personas = FakeBlizzardApi.Personas.Select(p => new LfgDevPersonaDto
            {
                Name = p.Key, ClassName = p.ClassName, Spec = p.Spec, Experience = p.Experience,
                Rating2v2 = p.Rating2v2, Rating3v3 = p.Rating3v3, Shuffle = p.Shuffle, Best2v2 = p.Best2v2, Best3v3 = p.Best3v3,
            }).ToList(),
        };
        foreach (var id in await BotIds())
        {
            var posting = (await postings.Mine(id)).FirstOrDefault();
            if (posting is null) continue;
            var entry = (await queue.Mine(id)).FirstOrDefault();
            result.Players.Add(new LfgDevPlayerDto
            {
                Character = posting.Character.Name,
                ClassName = posting.Character.ClassName,
                Spec = posting.Spec,
                Role = posting.Role,
                Bracket = posting.Bracket,
                Rating = posting.MatchRating,
                State = entry is null ? "Not queued"
                    : entry.Status == LfgQueueStatus.Queued ? "Searching"
                    : entry.GroupStatus == LfgGroupStatus.Proposed ? "In a group waiting for answers" : "In a group",
                GroupId = entry?.GroupId,
            });
        }
        result.Players = result.Players.OrderBy(p => p.Bracket).ThenBy(p => p.Rating).ToList();
        return result;
    }

    // creates the test players (or resets them): fresh postings, back in the queue, out of any old group
    public async Task<LfgDevStatusDto> Seed()
    {
        EnsureEnabled();
        await Clear();
        foreach (var slot in Slots())
        {
            var user = await users.FindByEmailAsync(slot.Email);
            if (user is null)
            {
                user = new AppUser
                {
                    UserName = slot.Email,
                    Email = slot.Email,
                    EmailConfirmed = true,
                    DisplayName = $"Test player ({LfgPostingService.Label(slot.Bracket)} {slot.Rating})",
                    DiscordId = "test-player",
                    CreatedAt = DateTimeOffset.UtcNow,
                };
                var created = await users.CreateAsync(user);
                if (!created.Succeeded) throw new LfgException(string.Join(" ", created.Errors.Select(e => e.Description)));
                await users.AddToRoleAsync(user, RoleNames.Buyer);
            }

            var persona = FakeBlizzardApi.BotPersonas.First(p => p.Key == slot.BotKey);
            await battleNet.SaveAccount(user.Id, "us", FakeBlizzardApi.BotAccount(user.Id, persona, slot.Rating));
            var character = (await battleNet.Characters(user.Id)).First(c => c.OnAccount);
            await battleNet.RefreshPvp(character.Id, force: true);
            var posting = await postings.Create(user.Id, new CreateLfgPostingRequest
            {
                CharacterId = character.Id,
                Bracket = slot.Bracket,
                Spec = persona.Spec,
                Comps = slot.Comps,
                Note = "Test player: accepts every group.",
            });
            await queue.Enqueue(user.Id, posting.Id, exempt: true, ratingRange: LfgQueueService.Ranges.Max());
        }
        await AcceptForBots();
        logger.LogInformation("LFG test players seeded");
        return await Status();
    }

    // takes the test players off the board and out of the queue; groups they're in are closed
    public async Task<LfgDevStatusDto> Clear()
    {
        EnsureEnabled();
        var bots = await BotIds();
        var groupIds = await db.LfgGroupMembers.AsNoTracking()
            .Where(m => bots.Contains(m.UserId) && db.LfgGroups.Any(g => g.Id == m.GroupId && g.Status != LfgGroupStatus.Disbanded))
            .Select(m => m.GroupId).Distinct().ToListAsync();
        foreach (var id in groupIds) await queue.AdminClose(id);
        foreach (var id in bots)
        {
            await queue.LeaveAll(id);
            await postings.CloseAll(id);
        }
        return await Status();
    }

    // test players say yes to every group they're offered
    public async Task AcceptForBots()
    {
        if (!Enabled) return;
        var bots = await BotIds();
        var waiting = await db.LfgGroupMembers.AsNoTracking()
            .Where(m => bots.Contains(m.UserId) && m.Accepted == null
                && db.LfgGroups.Any(g => g.Id == m.GroupId && g.Status == LfgGroupStatus.Proposed))
            .Select(m => new { m.UserId, m.GroupId }).ToListAsync();
        foreach (var w in waiting)
        {
            try { await queue.Respond(w.UserId, w.GroupId, accept: true); }
            catch (LfgException) { /* the group changed meanwhile */ }
        }
    }
}

// accepts groups for the test players every few seconds (development with Blizzard:Fake only)
public class LfgDevBots(IServiceScopeFactory scopes, ILogger<LfgDevBots> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(5));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                using var scope = scopes.CreateScope();
                await scope.ServiceProvider.GetRequiredService<LfgDevService>().AcceptForBots();
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(ex, "LFG test players couldn't answer their groups");
            }
        }
    }
}
