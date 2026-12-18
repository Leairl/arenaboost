using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ArenaBoost.Server.Controllers;

// Wowhead's 3D model files for the Elite set preview (arenaboost.client/public/elite-set.html). Wowhead doesn't serve
// them to other sites' pages, so they pass through here. Only its model viewer folder is reachable, read only, and
// nothing about the visitor is sent along.
[ApiController]
[AllowAnonymous]
[ApiExplorerSettings(IgnoreApi = true)]
[Route("api/WowModels")]
public partial class WowModelsController(IHttpClientFactory http, ILogger<WowModelsController> logger) : ControllerBase
{
    public const string Client = "wow-models";

    [GeneratedRegex(@"^[A-Za-z0-9_-]+(/[A-Za-z0-9_-]+)*(\.[A-Za-z0-9_-]+)+$")]
    private static partial Regex SafePath();

    // the viewer's requests carry a header of its own, so the browser asks first
    [HttpOptions("{**path}")]
    public IActionResult Preflight()
    {
        Response.Headers.AccessControlAllowOrigin = "*";
        Response.Headers.AccessControlAllowMethods = "GET";
        Response.Headers.AccessControlAllowHeaders = "*";
        Response.Headers.AccessControlMaxAge = "86400";
        return NoContent();
    }

    [HttpGet("{**path}")]
    public async Task<IActionResult> Get(string path)
    {
        // plain file paths only: no "..", no empty segments, no other host
        if (path.Length > 200 || !SafePath().IsMatch(path)) return NotFound();
        // the preview runs in a sandboxed frame, which has no origin of its own
        Response.Headers.AccessControlAllowOrigin = "*";
        try
        {
            var response = await http.CreateClient(Client)
                .GetAsync(path, HttpCompletionOption.ResponseHeadersRead, HttpContext.RequestAborted);
            HttpContext.Response.RegisterForDispose(response);
            if (!response.IsSuccessStatusCode) return NotFound();
            Response.Headers.CacheControl = "public, max-age=604800";
            Response.ContentLength = response.Content.Headers.ContentLength;
            return File(await response.Content.ReadAsStreamAsync(HttpContext.RequestAborted),
                response.Content.Headers.ContentType?.ToString() ?? "application/octet-stream");
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            if (!HttpContext.RequestAborted.IsCancellationRequested) logger.LogWarning(e, "Wowhead model file {Path} failed", path);
            return StatusCode(StatusCodes.Status502BadGateway);
        }
    }
}
