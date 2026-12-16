using AskPearlsCS_BLL.app_Service;
using AskPearlsCS_DOMAIN.app_ContractsManager;
using AskPearlsCS_DOMAIN.app_Service;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AskPearlsCS_API.Controllers;

[ApiController]
[Authorize(AuthenticationSchemes = "ApiJwt")]
[Route("api/widgets/{publicKey}/publishing-readiness")]
public sealed class WidgetPublishingReadinessController(IWidget_Service widgets, ICurrentUserContext_Service currentUser) : ControllerBase
{
    [HttpGet]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> Get(string publicKey)
    {
        var owner = currentUser.OwnerUserTokenID;
        if (string.IsNullOrWhiteSpace(owner) || owner == "0") return Unauthorized();
        var result = await widgets.GetPublishingReadinessAsync(owner, publicKey);
        return result.Outcome switch
        {
            WidgetOperationOutcome.Ok => Ok(result.Body),
            WidgetOperationOutcome.Conflict => Conflict(result.Body),
            WidgetOperationOutcome.NotFound => NotFound(result.Body),
            WidgetOperationOutcome.Invalid => BadRequest(result.Body),
            _ => StatusCode(500, new { success = false, message = "Unable to check publishing readiness." })
        };
    }
}
