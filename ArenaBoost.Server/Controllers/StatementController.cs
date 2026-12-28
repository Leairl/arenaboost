using ArenaBoost.Server.Authorization;
using ArenaBoost.Server.Data;
using ArenaBoost.Server.Models;
using ArenaBoost.Server.Services;
using Microsoft.AspNetCore.Mvc;

namespace ArenaBoost.Server.Controllers;

// what the business was paid, for which service and by whom
[ApiController]
[Route("api/[controller]")]
[HasPermission(Permissions.AdminTickets)]
public class StatementController(StatementService statements, ILogger<StatementController> logger) : AppControllerBase(logger)
{
    [HttpGet("Get")]
    public Task<ActionResult<StatementDto>> Get(DateTimeOffset from, DateTimeOffset to) =>
        Run<StatementDto>(async () => Ok(await statements.Get(from, to)), "load the statement");
}
