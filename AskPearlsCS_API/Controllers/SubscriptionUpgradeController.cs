using AskPearlsCS_BLL.app_Service;
using AskPearlsCS_DOMAIN.app_Service;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
namespace AskPearlsCS_API.Controllers;
[ApiController,Authorize(AuthenticationSchemes="ApiJwt"),Route("api/account/subscription-upgrade")]
[ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
public sealed class SubscriptionUpgradeController(SubscriptionUpgrade_Service service,ICurrentUserContext_Service current):ControllerBase
{
    public sealed record Confirmation(string AmountMinor,string Currency);
    [HttpPost("confirm/{target}")]
    public async Task<IActionResult> Confirm(string target,[FromBody] Confirmation request,CancellationToken ct)
    {
        var owner=current.OwnerUserTokenID?.Trim(); if(string.IsNullOrWhiteSpace(owner)||owner=="0") return Unauthorized();
        if(string.IsNullOrWhiteSpace(request.AmountMinor)||request.Currency!="USD") return BadRequest();
        try {var result=await service.ConfirmAsync(owner,target,request.AmountMinor,request.Currency,ct); return result==null?Conflict(new {message="Preview changed or upgrade unavailable. Refresh before confirming."}):Accepted(result);}
        catch(InvalidOperationException){return Conflict(new {message="Upgrade unavailable or awaiting reconciliation."});}
        catch(HttpRequestException){return Problem(statusCode:502,title:"Provider outcome requires reconciliation. Do not retry.");}
        catch(System.Text.Json.JsonException){return Problem(statusCode:502,title:"Provider outcome requires reconciliation.");}
        catch(OperationCanceledException) when(!ct.IsCancellationRequested){return Problem(statusCode:504,title:"Provider outcome requires reconciliation. Do not retry.");}
    }
    [HttpGet("preview/{target}")]
    public async Task<IActionResult> Preview(string target,CancellationToken ct)
    {
        var owner=current.OwnerUserTokenID?.Trim();
        if(string.IsNullOrWhiteSpace(owner)||owner=="0") return Unauthorized();
        try {var result=await service.PreviewAsync(owner,target,ct); return result==null?Conflict(new {message="Upgrade preview unavailable."}):Ok(result);}
        catch(HttpRequestException){return Problem(statusCode:502,title:"Billing provider unavailable");}
        catch(System.Text.Json.JsonException){return Problem(statusCode:502,title:"Invalid provider response");}
        catch(InvalidOperationException){return Problem(statusCode:409,title:"Subscription mapping or provider response requires review");}
        catch(KeyNotFoundException){return Problem(statusCode:502,title:"Invalid provider response");}
        catch(OperationCanceledException) when(!ct.IsCancellationRequested){return Problem(statusCode:504,title:"Provider timed out");}
    }
}
