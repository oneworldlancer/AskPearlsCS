
using System.Text.Json;

using AskPearlsCS_BLL.app_Service;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AskPearlsCS_API.Controllers;

[ApiController]
[AllowAnonymous]
[Route("api/webhooks/paddle")]
public sealed class PaddleWebhookController(
    Paddle_Service paddle,
    ILogger<PaddleWebhookController> logger,
    IHostApplicationLifetime applicationLifetime) : ControllerBase
{
    [HttpPost]
    [RequestSizeLimit(1048576)]
    public async Task<IActionResult> Receive(
        CancellationToken ct)
    {
        using var stream = new MemoryStream();

        await Request.Body.CopyToAsync(stream, ct);

        var body = stream.ToArray();

        var signature = Request.Headers[
            "Paddle-Signature"].ToString();

        if (!paddle.Verify(body, signature))
        {
            logger.LogWarning(
                "Paddle webhook signature verification failed.");

            return Unauthorized();
        }

        // Independent, bounded database storage timeout.
        // Do not cancel verified event storage simply
        // because the HTTP client disconnects.

        using var storageCts =
            CancellationTokenSource.CreateLinkedTokenSource(
                applicationLifetime.ApplicationStopping);

        storageCts.CancelAfter(TimeSpan.FromSeconds(30));

        try
        {
            logger.LogInformation(
                "Paddle webhook signature accepted. Processing event.");

            await paddle.ReceiveAsync(
                body,
                storageCts.Token);

            logger.LogInformation(
                "Paddle webhook event stored successfully.");

            return Ok();
        }
        catch (JsonException ex)
        {
            logger.LogWarning(
                ex,
                "Paddle webhook JSON processing failed.");

            return BadRequest();
        }
        catch (OperationCanceledException ex)
        {
            logger.LogError(
                ex,
                "Paddle webhook storage canceled or timed out.");

            return StatusCode(
                StatusCodes.Status503ServiceUnavailable);
        }
        catch (Exception ex)
        {
            logger.LogError(
                ex,
                "Paddle webhook processing failed.");

            return StatusCode(
                StatusCodes.Status500InternalServerError);
        }
    }
}
