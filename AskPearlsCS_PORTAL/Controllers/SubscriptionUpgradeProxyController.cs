using System.Net.Http.Headers;
using AskPearlsCS_DOMAIN.app_Service;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
namespace AskPearlsCS_PORTAL.Controllers;
[Authorize,Route("Account/Api/subscription-upgrade")]
[ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
public sealed class SubscriptionUpgradeProxyController(IHttpClientFactory clients,IConfiguration configuration,ICurrentUserContext_Service current,IApiJwtToken_Service jwt):Controller
{
    [HttpGet("preview/{target}")]
    public async Task<IActionResult> Preview(string target,CancellationToken ct)
    {
        if(!current.IsAuthenticated || string.IsNullOrWhiteSpace(current.OwnerUserTokenID)||current.OwnerUserTokenID.Trim()=="0")return Unauthorized();
        if(target is not ("professional" or "premium"))return BadRequest();
        if(!Uri.TryCreate(configuration["AskPearlsApi:BaseUrl"]?.TrimEnd('/'),UriKind.Absolute,out var origin)||origin.Scheme!="https"||origin.AbsolutePath!="/"||origin.Query.Length!=0||origin.Fragment.Length!=0||origin.UserInfo.Length!=0)return Problem(statusCode:500,title:"Invalid API origin");
        using var req=new HttpRequestMessage(HttpMethod.Get,new Uri(origin,"api/account/subscription-upgrade/preview/"+target));
        try {req.Headers.Authorization=new AuthenticationHeaderValue("Bearer",jwt.CreateForCurrentUser());using var res=await clients.CreateClient().SendAsync(req,ct);return new ContentResult{StatusCode=(int)res.StatusCode,ContentType="application/json",Content=await res.Content.ReadAsStringAsync(ct)};}
        catch(UnauthorizedAccessException){return Unauthorized();}catch(InvalidOperationException){return Problem(statusCode:500,title:"Invalid configuration");}catch(HttpRequestException){return Problem(statusCode:502,title:"API unavailable");}catch(OperationCanceledException) when(!ct.IsCancellationRequested){return Problem(statusCode:504,title:"API timed out");}
    }
}
