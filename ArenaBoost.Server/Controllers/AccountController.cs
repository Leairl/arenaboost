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

    [HttpPost("ConfirmEmail")]
    public async Task<IActionResult> ConfirmEmail(ConfirmEmailRequest request) =>
        await accounts.ConfirmEmail(request.UserId, request.Token)
            ? NoContent()
            : BadRequest("This confirmation link is invalid or has expired. Sign in and ask for a new one from your profile.");

    [HttpPost("ResendConfirmation")]
    [Authorize]
    public async Task<IActionResult> ResendConfirmation()
    {
        try
        {
            await accounts.ResendConfirmation(User);
            return NoContent();
        }
        catch (AccountException ex)
        {
            return BadRequest(ex.Message);
        }
    }

    // always 204, whether or not the email has an account
    [HttpPost("ForgotPassword")]
    public async Task<IActionResult> ForgotPassword(ForgotPasswordRequest request)
    {
        await accounts.ForgotPassword(request.Email);
        return NoContent();
    }

    [HttpPost("ResetPassword")]
    public async Task<IActionResult> ResetPassword(ResetPasswordRequest request)
    {
        try
        {
            await accounts.ResetPassword(request.Email, request.Token, request.NewPassword);
            return NoContent();
        }
        catch (AccountException ex)
        {
            return BadRequest(ex.Message);
        }
    }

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
