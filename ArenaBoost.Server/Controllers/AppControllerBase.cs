using ArenaBoost.Server.Models;
using ArenaBoost.Server.Services;
using Microsoft.AspNetCore.Mvc;

namespace ArenaBoost.Server.Controllers;

// turns the app's exceptions into status codes: rule broken 400, membership needed 402, forbidden 403, missing 404,
// payments or Blizzard unavailable 503, anything else 500
public abstract class AppControllerBase(ILogger logger) : ControllerBase
{
    protected async Task<ActionResult<T>> Run<T>(Func<Task<ActionResult<T>>> action, string what)
    {
        try
        {
            return await action();
        }
        catch (Exception ex) when (ex is OrderValidationException or AccountException or LfgException)
        {
            return BadRequest(ex.Message);
        }
        catch (LfgPaymentRequiredException ex)
        {
            return StatusCode(402, ex.Message);
        }
        catch (BlizzardUnavailableException ex)
        {
            return StatusCode(503, ex.Message);
        }
        catch (TicketForbiddenException ex)
        {
            return StatusCode(403, ex.Message);
        }
        catch (PaymentUnavailableException ex)
        {
            return StatusCode(503, ex.Message);
        }
        catch (OrderNotFoundException)
        {
            return NotFound();
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to {What}", what);
            return StatusCode(500, "An error occurred while processing your request.");
        }
    }
}
