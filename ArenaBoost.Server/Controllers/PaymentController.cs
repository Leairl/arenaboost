using ArenaBoost.Server.Models;
using ArenaBoost.Server.Services;
using Microsoft.AspNetCore.Mvc;
using Stripe;

namespace ArenaBoost.Server.Controllers;

[ApiController]
[Route("api/[controller]")]
public class PaymentController(PaymentService payments, OrderService orders, ILogger<PaymentController> logger) : ControllerBase
{
    // starts (or resumes) Stripe Checkout for an order and returns the page to send the customer to
    [HttpPost("StartCheckout")]
    public async Task<ActionResult<CheckoutDto>> StartCheckout(Guid trackingCode, bool acceptPolicy)
    {
        try
        {
            var url = await payments.StartCheckout(trackingCode, acceptPolicy, $"{Request.Scheme}://{Request.Host}");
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
            logger.LogError(ex, "Failed to start checkout for {TrackingCode}", trackingCode);
            return StatusCode(500, "An error occurred while processing your request.");
        }
    }

    // the customer is back from Stripe: check the payment and return the order's current status
    [HttpPost("Confirm")]
    public async Task<ActionResult<OrderStatusDto>> Confirm(Guid trackingCode)
    {
        try
        {
            await payments.Confirm(trackingCode);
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
    public async Task<IActionResult> Webhook()
    {
        string json;
        using (var reader = new StreamReader(Request.Body))
            json = await reader.ReadToEndAsync();

        try
        {
            await payments.HandleWebhook(json, Request.Headers["Stripe-Signature"].ToString());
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
