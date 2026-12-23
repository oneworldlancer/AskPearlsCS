using AskPearlsCS_BLL.app_Service;
using AskPearlsCS_DOMAIN.app_ContractsManager;
using AskPearlsCS_DOMAIN.app_Service;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
namespace AskPearlsCS_API.Controllers;

[ApiController]
[Authorize(AuthenticationSchemes = "ApiJwt")]
[Route("api/widgets")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class WidgetBrandingController(IWidget_Service widgets, ICurrentUserContext_Service user) : ControllerBase
{
    [HttpGet("branding-permissions")]
    public async Task<IActionResult> Permissions()
    {
        var owner = user.OwnerUserTokenID;
        if (string.IsNullOrWhiteSpace(owner) || owner == "0") return Unauthorized();
        return Result(await widgets.GetBrandingPermissionsAsync(owner));
    }
    [AllowAnonymous]
    [WidgetRuntimeDomain]
    [HttpGet("{publicKey}/effective-design")]
    public async Task<IActionResult> EffectiveDesign(string publicKey) => Result(await widgets.GetEffectivePublishedDesignAsync(publicKey));
    private IActionResult Result(WidgetOperationResult result) => result.Outcome switch
    {
        WidgetOperationOutcome.Ok => Ok(result.Body),
        WidgetOperationOutcome.NotFound => NotFound(result.Body),
        WidgetOperationOutcome.Conflict => Conflict(result.Body),
        WidgetOperationOutcome.Invalid => BadRequest(result.Body),
        _ => StatusCode(500)
    };
}
