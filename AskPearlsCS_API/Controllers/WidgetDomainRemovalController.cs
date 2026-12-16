using AskPearlsCS_BLL.app_Service;
using AskPearlsCS_DOMAIN.app_ContractsManager;
using AskPearlsCS_DOMAIN.app_Service;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
namespace AskPearlsCS_API.Controllers;

[ApiController]
[Authorize(AuthenticationSchemes = "ApiJwt")]
[Route("api/widgets/{publicKey}/domains/{domain}")]
public sealed class WidgetDomainRemovalController(IWidgetDomain_Service domains, ICurrentUserContext_Service currentUser) : ControllerBase
{
    [HttpGet("removal-impact")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> Impact(string publicKey, string domain)
    {
        var owner = currentUser.OwnerUserTokenID;
        if (string.IsNullOrWhiteSpace(owner)) return Unauthorized();
        return Result(await domains.GetRemovalImpactAsync(owner, publicKey, domain));
    }
    [HttpPost("remove")]
    public async Task<IActionResult> Remove(string publicKey, string domain, [FromBody] DomainRemovalRequest request)
    {
        var owner = currentUser.OwnerUserTokenID;
        if (string.IsNullOrWhiteSpace(owner)) return Unauthorized();
        return Result(await domains.DeleteDomainAsync(owner, publicKey, domain, request.ConfirmationToken));
    }
    private IActionResult Result(WidgetOperationResult result) => result.Outcome switch
    {
        WidgetOperationOutcome.Ok => Ok(result.Body),
        WidgetOperationOutcome.Invalid => BadRequest(result.Body),
        WidgetOperationOutcome.NotFound => NotFound(result.Body),
        WidgetOperationOutcome.Conflict => Conflict(result.Body),
        _ => StatusCode(500, new { success = false, message = "Unexpected domain removal outcome." })
    };
}
