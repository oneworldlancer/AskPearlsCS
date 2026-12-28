using System.Net.Http.Headers;
using AskPearlsCS_DOMAIN.app_Service;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
namespace AskPearlsCS_PORTAL.Controllers;
[Authorize, Route("Account/Api/billing-management")]
[ResponseCache(NoStore=true, Location=ResponseCacheLocation.None)]
public sealed class BillingManagementProxyController(IHttpClientFactory clients,IConfiguration configuration,ICurrentUserContext_Service current,IApiJwtToken_Service jwt) : Controller
{
    [HttpGet("availability")] public Task<IActionResult> Availability(CancellationToken ct)=>Forward(HttpMethod.Get,"availability",ct);
    [HttpGet("transactions")] public Task<IActionResult> Transactions(CancellationToken ct)=>Forward(HttpMethod.Get,"transactions",ct);
    [HttpGet("invoice/{id}")] public Task<IActionResult> Invoice(string id,CancellationToken ct)=>Forward(HttpMethod.Get,"invoice/"+Uri.EscapeDataString(id),ct);
    [HttpPost("portal"),ValidateAntiForgeryToken] public Task<IActionResult> Portal(CancellationToken ct)=>Forward(HttpMethod.Post,"portal",ct);
    [HttpPost("cancel"),ValidateAntiForgeryToken] public Task<IActionResult> Cancel(CancellationToken ct)=>Forward(HttpMethod.Post,"cancel",ct);
    [HttpPost("reactivate"),ValidateAntiForgeryToken] public Task<IActionResult> Reactivate(CancellationToken ct)=>Forward(HttpMethod.Post,"reactivate",ct);
    private async Task<IActionResult> Forward(HttpMethod method,string path,CancellationToken ct)
    {
        if(!current.IsAuthenticated || string.IsNullOrWhiteSpace(current.OwnerUserTokenID)||current.OwnerUserTokenID.Trim()=="0")return Unauthorized();
        if(!Uri.TryCreate(configuration["AskPearlsApi:BaseUrl"]?.TrimEnd('/'),UriKind.Absolute,out var origin)||origin.Scheme!="https"||origin.AbsolutePath!="/"||origin.Query.Length!=0||origin.Fragment.Length!=0||origin.UserInfo.Length!=0)return Problem(statusCode:500,title:"Invalid API origin");
        using var req=new HttpRequestMessage(method,new Uri(origin,"api/account/billing-management/"+path));
        try { req.Headers.Authorization=new AuthenticationHeaderValue("Bearer",jwt.CreateForCurrentUser()); using var res=await clients.CreateClient().SendAsync(req,ct); return new ContentResult {StatusCode=(int)res.StatusCode,ContentType="application/json",Content=await res.Content.ReadAsStringAsync(ct)}; }
        catch(UnauthorizedAccessException){return Unauthorized();} catch(InvalidOperationException){return Problem(statusCode:500,title:"Invalid configuration");} catch(HttpRequestException){return Problem(statusCode:502,title:"API unavailable");} catch(OperationCanceledException) when(!ct.IsCancellationRequested){return Problem(statusCode:504,title:"API timed out");}
    }
}

