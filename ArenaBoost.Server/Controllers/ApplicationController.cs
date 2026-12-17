using ArenaBoost.Server.Models;
using ArenaBoost.Server.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ArenaBoost.Server.Controllers;

// applying to coach or advertise, from the applicant's side; staff decide on Admin → Applications
[ApiController]
[Route("api/[controller]")]
public class ApplicationController(RoleApplicationService applications, ILogger<ApplicationController> logger) : AppControllerBase(logger)
{
    // the compliance rules and the contract; public, so visitors can read them before signing up
    [HttpGet("Terms")]
    public ActionResult<ApplicationTermsDto> Terms() => Ok(RoleApplicationService.Terms());

    // 204 when they haven't applied
    [HttpGet("Mine")]
    [Authorize]
    public Task<ActionResult<ApplicationDto>> Mine() =>
        Run<ApplicationDto>(async () => await applications.Mine(MyId()) is { } a ? Ok(a) : NoContent(), "load your application");

    [HttpPost("Submit")]
    [Authorize]
    public Task<ActionResult<ApplicationDto>> Submit(SubmitApplicationRequest request) =>
        Run<ApplicationDto>(async () => Ok(await applications.Submit(MyId(), request)), "submit an application");

    [HttpPost("SignContract")]
    [Authorize]
    public Task<ActionResult<ApplicationDto>> SignContract(SignContractRequest request) =>
        Run<ApplicationDto>(async () => Ok(await applications.SignContract(MyId(), request)), "sign the contract");

    private long MyId() => AccountService.Id(User) ?? throw new AccountException("Please sign in again.");
}
