using ArenaBoost.Server.Authorization;
using ArenaBoost.Server.Data;
using ArenaBoost.Server.Models;
using ArenaBoost.Server.Services;
using Microsoft.AspNetCore.Mvc;

namespace ArenaBoost.Server.Controllers;

// development only (Blizzard:Fake): test players to try the LFG queue against. Everywhere else Status says the
// tools are off and the other actions answer 400.
[ApiController]
[Route("api/[controller]")]
public class LfgDevController(LfgDevService dev, ILogger<LfgDevController> logger) : AppControllerBase(logger)
{
    [HttpGet("Status")]
    [HasPermission(Permissions.LfgUse)]
    public Task<ActionResult<LfgDevStatusDto>> Status() =>
        Run<LfgDevStatusDto>(async () => Ok(await dev.Status()), "load the LFG test tools");

    // creates the test players, or resets them: fresh postings, back in the queue, out of any old group
    [HttpPost("SeedPlayers")]
    [HasPermission(Permissions.LfgUse)]
    public Task<ActionResult<LfgDevStatusDto>> SeedPlayers() =>
        Run<LfgDevStatusDto>(async () => Ok(await dev.Seed()), "add LFG test players");

    [HttpPost("ClearPlayers")]
    [HasPermission(Permissions.LfgUse)]
    public Task<ActionResult<LfgDevStatusDto>> ClearPlayers() =>
        Run<LfgDevStatusDto>(async () => Ok(await dev.Clear()), "remove LFG test players");
}
