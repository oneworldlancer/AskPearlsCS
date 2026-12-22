using AskPearlsCS_DOMAIN.app_Service;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.ViewFeatures;

namespace AskPearlsCS_Maintenance;

// Registered only in the two website hosts. API/CDN are independent hosts.
public sealed class PortalMaintenanceMiddleware(
    RequestDelegate next,
    ILogger<PortalMaintenanceMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context, IPortalStatus_Service service,
        IModelMetadataProvider metadataProvider)
    {
        // Leave static asset endpoints and non-MVC endpoints alone.
        if (context.GetEndpoint()?.Metadata.GetMetadata<ControllerActionDescriptor>() is not { } action)
        {
            await next(context);
            return;
        }

        PortalStatus status;
        try
        {
            status = await service.GetAsync(context.RequestAborted);
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            // Fail closed for website requests, with a generic message.
            logger.LogError(exception, "Unable to read the AskPearls portal status.");
            status = PortalStatus.Unavailable;
        }

        if (status.IsActive)
        {
            await next(context);
            return;
        }

        context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        context.Response.Headers["Cache-Control"] = "no-store, no-cache, max-age=0";
        context.Response.Headers["Pragma"] = "no-cache";
        context.Response.Headers["Retry-After"] = "120";

        if (HttpMethods.IsHead(context.Request.Method))
            return;

        // Do not execute mutations or return an HTML page to AJAX/API clients.
        var isApi = (context.Request.Path.Value ?? "")
            .Split('/', StringSplitOptions.RemoveEmptyEntries)
            .Any(segment => segment.Equals("api", StringComparison.OrdinalIgnoreCase));
        var acceptsJson = context.Request.Headers["Accept"].ToString()
            .Contains("json", StringComparison.OrdinalIgnoreCase);
        var isAjax = string.Equals(context.Request.Headers["X-Requested-With"].ToString(),
            "XMLHttpRequest", StringComparison.OrdinalIgnoreCase);

        if (!HttpMethods.IsGet(context.Request.Method) || isApi || acceptsJson || isAjax)
        {
            await context.Response.WriteAsJsonAsync(new
            {
                status = 503,
                code = "portal_unavailable",
                message = status.Message
            }, context.RequestAborted);
            return;
        }

        var actionContext = new ActionContext(context, context.GetRouteData(), action);
        var viewData = new ViewDataDictionary<PortalStatus>(metadataProvider, actionContext.ModelState)
        {
            Model = status
        };
        viewData["HeaderSlogan"] = "Capture. Engage. Convert.";

        // Render at the original URL, without redirecting or invoking the blocked action.
        await new ViewResult
        {
            ViewName = "~/Views/Home/Maintenance.cshtml",
            ViewData = viewData,
            StatusCode = StatusCodes.Status503ServiceUnavailable
        }.ExecuteResultAsync(actionContext);
    }
}
