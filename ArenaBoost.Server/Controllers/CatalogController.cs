using ArenaBoost.Server.Data;
using ArenaBoost.Server.Services;
using Microsoft.AspNetCore.Mvc;

namespace ArenaBoost.Server.Controllers;

[ApiController]
[Route("api/[controller]")]
public class CatalogController(CatalogService catalog, ILogger<CatalogController> logger) : ControllerBase
{
    [HttpGet("GetServices")]
    public async Task<ActionResult<List<BoostService>>> GetServices()
    {
        try
        {
            return Ok(await catalog.GetActive());
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to load services");
            return StatusCode(500, "An error occurred while processing your request.");
        }
    }
}
