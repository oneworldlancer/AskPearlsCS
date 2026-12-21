using AskPearlsCS_BLL.app_Service;
using AskPearlsCS_DOMAIN.app_Service;
using AskPearlsCS_DOMAIN.app_ContractsManager;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
namespace AskPearlsCS_API.Controllers;

[ApiController,Authorize(AuthenticationSchemes="ApiJwt"),Route("api/account/subscription-downgrade")]
[ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
public sealed class SubscriptionDowngradeController(SubscriptionDowngrade_Service service,ICurrentUserContext_Service current,IConfiguration config):ControllerBase
{
    private bool Enabled => config.GetValue<bool>("Paddle:DowngradeEnabled") &&
        config.GetValue<bool>("Paddle:WebhookWorkerEnabled") && config.GetValue<bool>("Paddle:IsolatedSandboxDatabase") &&
        string.Equals(config["Paddle:Environment"],"Sandbox",StringComparison.Ordinal);
    [HttpGet("preview/{target}")]
    public async Task<IActionResult> Preview(string target,CancellationToken ct)
    {
        var owner=current.OwnerUserTokenID?.Trim();
        if(string.IsNullOrWhiteSpace(owner)||owner=="0") return Unauthorized();
        if(!Enabled) return Conflict(new {message="Sandbox downgrade is disabled."});
        if(target is not ("starter" or "professional")) return BadRequest();
        try { var result=await service.PreviewAsync(owner,target,ct); return result==null?Conflict(new {message="Downgrade unavailable or a change is awaiting verification."}):Ok(result); }
        catch(InvalidOperationException){return Conflict(new {message="Subscription mapping or plan usage requires review."});}
        catch(HttpRequestException){return Problem(statusCode:502,title:"Billing provider unavailable");}
        catch(System.Text.Json.JsonException){return Problem(statusCode:502,title:"Invalid provider response");}
        catch(KeyNotFoundException){return Problem(statusCode:502,title:"Invalid provider response");}
        catch(OperationCanceledException) when(!ct.IsCancellationRequested){return Problem(statusCode:504,title:"Provider timed out");}
    }
    [HttpPost("confirm/{target}")]
    public async Task<IActionResult> Confirm(string target,[FromBody] DowngradeConfirmation request,CancellationToken ct)
    {
        var owner=current.OwnerUserTokenID?.Trim();
        if(string.IsNullOrWhiteSpace(owner)||owner=="0") return Unauthorized();
        if(!Enabled) return Conflict(new {message="Sandbox downgrade is disabled."});
        if(target is not ("starter" or "professional") || !request.AcceptImmediateAccessAndNoCredit ||
            request.Currency!="USD" || string.IsNullOrWhiteSpace(request.NextAmountMinor)) return BadRequest();
        try {var result=await service.ConfirmAsync(owner,target,request,ct); return result==null?Conflict(new {message="Preview, usage or subscription changed. Refresh."}):Accepted(result);}
        catch(InvalidOperationException){return Conflict(new {message="Downgrade unavailable or awaiting reconciliation. Do not repeat."});}
        catch(HttpRequestException){return Problem(statusCode:502,title:"Provider outcome requires reconciliation. Do not retry.");}
        catch(System.Text.Json.JsonException){return Problem(statusCode:502,title:"Provider outcome requires reconciliation. Do not retry.");}
        catch(KeyNotFoundException){return Problem(statusCode:502,title:"Provider outcome requires reconciliation. Do not retry.");}
        catch(OperationCanceledException) when(!ct.IsCancellationRequested){return Problem(statusCode:504,title:"Provider outcome requires reconciliation. Do not retry.");}
    }
}
