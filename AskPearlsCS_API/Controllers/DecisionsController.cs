using AskPearlsCS_BLL.DTOs;
using AskPearlsCS_BLL.WidgetDecision;
using Microsoft.AspNetCore.Mvc;
namespace AskPearlsCS_API.Controllers;
[ApiController]
[Route("api/decisions")]
public sealed class DecisionsController(MeteredWidgetDecisionService service) : ControllerBase
{
    [WidgetRuntimeDomain]
    [HttpPost("evaluate")]
    public async Task<IActionResult> Evaluate([FromBody] DecisionEvaluationRequest request, CancellationToken ct)
    {
        if (request is null) return BadRequest(new { success = false, code = "INVALID_REQUEST" });
        var result = await service.EvaluateAsync(request, ct);
        if (result.Code == "OK") return Ok(result.Result);
        var error = new { success = false, code = result.Code, message = "Unable to complete this recommendation." };
        return result.Code == "INVALID_REQUEST" ? BadRequest(error) : Conflict(error);
    }
}
