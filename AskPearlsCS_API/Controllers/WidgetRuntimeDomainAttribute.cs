using AskPearlsCS_BLL.app_Service;
using AskPearlsCS_BLL.DTOs;
using AskPearlsCS_DOMAIN.app_Service;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Configuration;

using System.Net;



namespace AskPearlsCS_API.Controllers;

// Only explicitly marked public widget runtime actions use this filter.
// TypeFilter resolves the existing scoped BLL service via dependency injection.
[AttributeUsage(AttributeTargets.Method)]
public sealed class WidgetRuntimeDomainAttribute : TypeFilterAttribute
{
    public WidgetRuntimeDomainAttribute() : base(typeof(WidgetRuntimeDomainFilter)) { }
}

public sealed class WidgetRuntimeDomainFilter(
    IWidgetDomain_Service domains,
    IWebHostEnvironment environment,
    IConfiguration configuration)
    : IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var http = context.HttpContext;
        // Do not allow shared caches to replay content across origins.
        http.Response.Headers["Cache-Control"] = "no-store";
        http.Response.Headers.Append("Vary", "Origin");

        string? key = context.ActionArguments.TryGetValue("publicKey", out var routeKey)
            ? routeKey as string : null;
        if (key is null && context.ActionArguments.TryGetValue("request", out var body))
        {
            key = body switch
            {
                WidgetSessionStartRequest session => session.PublicKey,
                EventRequest activity => activity.PublicKey,
                DecisionEvaluationRequest decision => decision.WidgetKey,
                _ => null
            };
        }
        if (string.IsNullOrWhiteSpace(key))
        {
            context.Result = new BadRequestObjectResult(new { success = false, code = "INVALID_REQUEST" });
            return;
        }

        var origins = http.Request.Headers["Origin"];
        // The Portal forwards a short-lived API JWT without Origin. Permit owner
        // READS only, using the validated named bearer scheme and owner claim.
        // A bearer token never bypasses the runtime checks for POST requests.
        if (origins.Count == 0 && HttpMethods.IsGet(http.Request.Method) &&
            http.Request.Headers["Authorization"].ToString().StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            var auth = await http.AuthenticateAsync("ApiJwt");
            var owner = auth.Principal?.FindFirst(AskPearlsClaimTypes.ASKPEARLS_USER_ID)?.Value;
            if (auth.Succeeded && !string.IsNullOrWhiteSpace(owner) && owner != "0" &&
                await domains.IsRuntimeWidgetOwnerAsync(key, owner, http.RequestAborted))
            {
                await next();
                return;
            }
        }


        if (environment.IsDevelopment() &&
    configuration.GetValue<bool>("LocalWidgetQA:Enabled") &&
    http.Connection.RemoteIpAddress is { } remoteIp &&
    IPAddress.IsLoopback(remoteIp) &&
    origins.Count == 1 &&
    TryGetHost(origins[0], out var qaHost) &&
    string.Equals(qaHost, "localhost",
        StringComparison.OrdinalIgnoreCase) &&
    string.Equals(origins[0],
        configuration["LocalWidgetQA:Origin"],
        StringComparison.OrdinalIgnoreCase) &&
    string.Equals(key,
        configuration["LocalWidgetQA:PublicKey"],
        StringComparison.Ordinal))
        {
            await next();
            return;
        }

        // Reject missing, opaque, multiple and malformed Origin values. Never
        // trust a hostname supplied by the widget's request body or query string.
        if (origins.Count == 1 && TryGetHost(origins[0], out var host) &&
            await domains.IsRuntimeDomainAllowedAsync(key, host, http.RequestAborted))
        {
            await next();
            return;
        }

        context.Result = new ObjectResult(new
        {
            success = false,
            code = "WIDGET_DOMAIN_NOT_ALLOWED",
            message = "This widget is not available on this website."
        }) { StatusCode = StatusCodes.Status403Forbidden };
    }

    private static bool TryGetHost(string? value, out string host)
    {
        host = string.Empty;
        if (string.IsNullOrWhiteSpace(value)) return false;
        var separator = value.IndexOf("://", StringComparison.Ordinal);
        if (separator <= 0 || value[(separator + 3)..].IndexOfAny(new[] { '/', '?', '#' }) >= 0)
            return false;
        if (value.Any(char.IsWhiteSpace) ||
            value.Contains(',') || value.Contains('\\') ||
            !Uri.TryCreate(value, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) ||
            uri.HostNameType != UriHostNameType.Dns || uri.UserInfo.Length != 0 ||
            uri.AbsolutePath != "/" || uri.Query.Length != 0 || uri.Fragment.Length != 0)
            return false;
        host = uri.IdnHost;
        return host.Length > 0;
    }
}
