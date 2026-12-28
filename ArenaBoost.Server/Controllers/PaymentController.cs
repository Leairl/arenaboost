using ArenaBoost.Server.Models;
using ArenaBoost.Server.Services;
using Microsoft.AspNetCore.Mvc;
using Stripe;

namespace ArenaBoost.Server.Controllers;

[ApiController]
[Route("api/[controller]")]
public class PaymentController(PaymentService payments, PayPalService payPal, OrderService orders, ConnectService connect, ILogger<PaymentController> logger) : ControllerBase
{
    // starts (or resumes) Stripe Checkout for an order and returns the page to send the customer to, once
    // they've ticked both boxes and signed the coaching agreement
    [HttpPost("StartCheckout")]
    public async Task<ActionResult<CheckoutDto>> StartCheckout(StartCheckoutRequest request)
    {
        try
        {
            var url = await payments.StartCheckout(request, $"{Request.Scheme}://{Request.Host}");
            return Ok(new CheckoutDto { Url = url });
        }
        catch (OrderNotFoundException)
        {
            return NotFound();
        }
        catch (OrderValidationException ex)
        {
            return BadRequest(ex.Message);
        }
        catch (PaymentUnavailableException ex)
        {
            return StatusCode(503, ex.Message);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to start checkout for {TrackingCode}", request.TrackingCode);
            return StatusCode(500, "An error occurred while processing your request.");
        }
    }

    [HttpGet("PayPalConfig")]
    public ActionResult<PayPalConfigDto> PayPalConfig() => Ok(payPal.Config());

    // the PayPal or Venmo button was pressed: opens an order at PayPal, after the same checks as StartCheckout
    [HttpPost("StartPayPal")]
    public Task<ActionResult<PayPalOrderDto>> StartPayPal(StartCheckoutRequest request) =>
        PayPal<PayPalOrderDto>(request.TrackingCode, async () => new PayPalOrderDto { OrderId = await payPal.Start(request) });

    // the customer approved it in PayPal's window: take the money
    [HttpPost("CapturePayPal")]
    public Task<ActionResult<PayPalResultDto>> CapturePayPal(CapturePayPalRequest request) =>
        PayPal<PayPalResultDto>(request.TrackingCode, async () =>
            new PayPalResultDto { TryAnotherMethod = !await payPal.Capture(request.TrackingCode, request.OrderId) });

    private async Task<ActionResult<T>> PayPal<T>(Guid trackingCode, Func<Task<T>> action)
    {
        try
        {
            return Ok(await action());
        }
        catch (OrderNotFoundException)
        {
            return NotFound();
        }
        catch (OrderValidationException ex)
        {
            return BadRequest(ex.Message);
        }
        catch (PaymentUnavailableException ex)
        {
            return StatusCode(503, ex.Message);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "PayPal payment failed for {TrackingCode}", trackingCode);
            return StatusCode(500, "An error occurred while processing your request.");
        }
    }

    // PayPal calls this; register https://<site>/api/Payment/PayPalWebhook in the PayPal app
    [HttpPost("PayPalWebhook")]
    [ApiExplorerSettings(IgnoreApi = true)]
    public async Task<IActionResult> PayPalWebhook()
    {
        using var reader = new StreamReader(Request.Body);
        var body = await reader.ReadToEndAsync();
        try
        {
            if (await payPal.HandleWebhook(body, Request.Headers)) return Ok();
            logger.LogWarning("Rejected a PayPal webhook that didn't check out");
            return BadRequest();
        }
        catch (PaymentUnavailableException)
        {
            return StatusCode(503);
        }
        catch (Exception ex)
        {
            // a 500 makes PayPal retry later
            logger.LogError(ex, "Failed to handle PayPal webhook");
            return StatusCode(500);
        }
    }

    // the customer is back from Stripe: check the payment and return the order's current status
    [HttpPost("Confirm")]
    public async Task<ActionResult<OrderStatusDto>> Confirm(Guid trackingCode)
    {
        try
        {
            await payments.Confirm(trackingCode);
            await payPal.Sync(trackingCode);
            var order = await orders.GetByTrackingCode(trackingCode);
            return order is null ? NotFound() : Ok(order);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to confirm payment for {TrackingCode}", trackingCode);
            return StatusCode(500, "An error occurred while processing your request.");
        }
    }

    // Stripe calls this; register https://<site>/api/Payment/Webhook in the Stripe dashboard
    [HttpPost("Webhook")]
    [ApiExplorerSettings(IgnoreApi = true)]
    public Task<IActionResult> Webhook() => Receive(payments.HandleWebhook);

    // the same for coaches' and referrers' accounts (account.updated); a second endpoint in Stripe, listening to
    // "Connected accounts", with its own signing secret
    [HttpPost("ConnectWebhook")]
    [ApiExplorerSettings(IgnoreApi = true)]
    public Task<IActionResult> ConnectWebhook() => Receive(connect.HandleWebhook);

    private async Task<IActionResult> Receive(Func<string, string, Task> handle)
    {
        string json;
        using (var reader = new StreamReader(Request.Body))
            json = await reader.ReadToEndAsync();

        try
        {
            await handle(json, Request.Headers["Stripe-Signature"].ToString());
            return Ok();
        }
        catch (StripeException ex)
        {
            logger.LogWarning("Rejected Stripe webhook: {Message}", ex.Message);
            return BadRequest();
        }
        catch (PaymentUnavailableException)
        {
            return StatusCode(503);
        }
        catch (Exception ex)
        {
            // a 500 makes Stripe retry later
            logger.LogError(ex, "Failed to handle Stripe webhook");
            return StatusCode(500);
        }
    }
}
