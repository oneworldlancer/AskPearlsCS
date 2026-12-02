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
    ILogger<PaddleWebhookController> logger) : ControllerBase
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

        try
        {
            logger.LogInformation(
                "Paddle webhook signature accepted. Processing event.");

            await paddle.ReceiveAsync(body, ct);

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
        catch (Exception ex)
            when (ex is not OperationCanceledException)
        {
            logger.LogError(
                ex,
                "Paddle webhook processing failed.");

            return StatusCode(
                StatusCodes.Status500InternalServerError);
        }
    }
}