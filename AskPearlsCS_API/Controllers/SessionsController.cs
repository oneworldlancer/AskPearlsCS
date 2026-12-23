using AskPearlsCS_BLL.app_Service;
using Microsoft.AspNetCore.Mvc;
namespace AskPearlsCS_API.Controllers;
public record WidgetSessionStartRequest(string PublicKey);
[ApiController]
[Route("api/sessions")]
public class SessionsController(IWidgetSession_Service service) : ControllerBase
{
    [WidgetRuntimeDomain]
    [HttpPost]
    public async Task<IActionResult> Start([FromBody] WidgetSessionStartRequest? request, CancellationToken ct)
    {
        var result = await service.StartAsync(request?.PublicKey, ct);
        return StatusCode(result.StatusCode, result.Body);
    }
}
