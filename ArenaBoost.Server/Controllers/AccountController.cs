using ArenaBoost.Server.Models;
using ArenaBoost.Server.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ArenaBoost.Server.Controllers;

[ApiController]
[Route("api/[controller]")]
public class AccountController(AccountService accounts, OrderService orders, ILogger<AccountController> logger) : ControllerBase
{
    [HttpPost("Register")]
    public Task<ActionResult<CurrentUserDto>> Register(RegisterRequest request) =>
        Run(() => accounts.Register(request), "register");

    [HttpPost("Login")]
    public Task<ActionResult<CurrentUserDto>> Login(LoginRequest request) =>
        Run(() => accounts.Login(request), "sign in");

    [HttpPost("Logout")]
    public async Task<IActionResult> Logout()
    {
        await accounts.Logout();
        return NoContent();
    }

    [HttpPost("UpdateProfile")]
    [Authorize]
    public Task<ActionResult<CurrentUserDto>> UpdateProfile(UpdateProfileRequest request) =>
        Run(() => accounts.UpdateProfile(User, request), "update a profile");

    // a buyer who signed up without an advertiser's link enters the advertiser's code here
    [HttpPost("AddReferral")]
    [Authorize]
    public Task<ActionResult<CurrentUserDto>> AddReferral(AddReferralRequest request) =>
        Run(async () =>
        {
            var (user, advertiserId) = await accounts.AddReferral(User, request.Code);
            await orders.CreditUnpaidToAdvertiser(AccountService.Id(User)!.Value, advertiserId);
            return user;
        }, "add a referral");

    [HttpGet("Me")]
    public Task<ActionResult<CurrentUserDto>> Me() =>
        Run(() => accounts.Current(User), "load the current user");

    private async Task<ActionResult<CurrentUserDto>> Run(Func<Task<CurrentUserDto>> action, string what)
    {
        try
        {
            return Ok(await action());
        }
        catch (AccountException ex)
        {
            return BadRequest(ex.Message);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to {What}", what);
            return StatusCode(500, "An error occurred while processing your request.");
        }
    }
}
