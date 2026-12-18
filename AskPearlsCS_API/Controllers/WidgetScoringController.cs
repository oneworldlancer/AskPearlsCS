using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using AskPearlsCS_BLL.app_Service;
using AskPearlsCS_DAL.app_Repository;
using AskPearlsCS_DOMAIN.app_Service;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
namespace AskPearlsCS_API.Controllers;
public sealed record SaveWidgetScoringRequest(string VersionToken, string VersionNumber, IReadOnlyList<ScoringAllocation> Allocations);
[ApiController]
[Authorize(AuthenticationSchemes = "ApiJwt")]
[Route("api/widgets/{publicKey}/draft/scoring")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class WidgetScoringController(IWidgetScoring_Service scoring, ICurrentUserContext_Service currentUser) : ControllerBase
{
    [HttpGet]
    public Task<IActionResult> Get(string publicKey, CancellationToken ct) => Execute(owner => scoring.GetDraftAsync(owner, publicKey, ct));
    [HttpPut]
    public Task<IActionResult> Put(string publicKey, [FromBody] SaveWidgetScoringRequest request, CancellationToken ct) => Execute(owner => scoring.SaveDraftAsync(owner, publicKey, request.VersionToken, request.VersionNumber, request.Allocations, ct));
    private async Task<IActionResult> Execute(Func<string, Task<ScoringSnapshot>> action)
    {
        var owner = currentUser.OwnerUserTokenID;
        if (string.IsNullOrWhiteSpace(owner) || owner == "0") return Unauthorized();
        try
        {
            var snapshot = await action(owner);
            return Ok(new { success = true, versionToken = snapshot.VersionToken, versionNumber = snapshot.VersionNumber, allocations = snapshot.Allocations });
        }
        catch (KeyNotFoundException) { return NotFound(new { success = false, message = "Widget not found." }); }
        catch (ArgumentException ex) { return BadRequest(new { success = false, message = ex.Message }); }
        catch (InvalidOperationException) { return Conflict(new { success = false, message = "Scoring draft unavailable or changed. Reload and verify the draft." }); }
    }
}
