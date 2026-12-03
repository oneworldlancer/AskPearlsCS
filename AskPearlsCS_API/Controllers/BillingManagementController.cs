using AskPearlsCS_BLL.app_Service;
using AskPearlsCS_DOMAIN.app_Service;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
namespace AskPearlsCS_API.Controllers;
[ApiController, Authorize(AuthenticationSchemes="ApiJwt"), Route("api/account/billing-management")]
[ResponseCache(NoStore=true, Location=ResponseCacheLocation.None)]
public sealed class BillingManagementController(BillingManagement_Service billing, ICurrentUserContext_Service current) : ControllerBase
{
    [HttpGet("transactions")] public Task<IActionResult> Transactions(CancellationToken ct) => Run(async o => await billing.TransactionsAsync(o,ct));
    [HttpGet("invoice/{id}")] public Task<IActionResult> Invoice(string id, CancellationToken ct) => Run(async o => { var url=await billing.InvoiceAsync(o,id,ct); return url == null ? null : new { url }; });
    [HttpPost("portal")] public Task<IActionResult> Portal(CancellationToken ct) => Run(async o => { var url=await billing.PortalAsync(o,ct); return url == null ? null : new { url }; });
    private async Task<IActionResult> Run(Func<string,Task<object?>> action)
    {
        var owner=current.OwnerUserTokenID?.Trim(); if(string.IsNullOrWhiteSpace(owner)||owner=="0") return Unauthorized();
        try { var result=await action(owner); return result==null ? NotFound() : Ok(result); }
        catch(HttpRequestException) { return Problem(statusCode:502,title:"Billing provider unavailable"); }
        catch(System.Text.Json.JsonException) { return Problem(statusCode:502,title:"Invalid billing provider response"); }
        catch(KeyNotFoundException) { return Problem(statusCode:502,title:"Invalid billing provider response"); }
        catch(OperationCanceledException) when(!HttpContext.RequestAborted.IsCancellationRequested) { return Problem(statusCode:504,title:"Billing provider timed out"); }
    }
}
