using System.Globalization;
using System.Threading.RateLimiting;
using AskPearlsCS_API.Controllers;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.RateLimiting;

namespace AskPearlsCS_API.Infrastructure;

public static class WidgetRuntimeRateLimiting
{
    public static IServiceCollection AddWidgetRuntimeRateLimiting(
        this IServiceCollection services, IConfiguration configuration)
    {
        var window = TimeSpan.FromSeconds(ReadSetting(configuration, "WindowSeconds", 60, 3600));
        var reads = ReadSetting(configuration, "ReadPermitLimit", 300, 100000);
        var sessions = ReadSetting(configuration, "SessionPermitLimit", 60, 100000);
        var evaluations = ReadSetting(configuration, "EvaluationPermitLimit", 60, 100000);
        var events = ReadSetting(configuration, "EventPermitLimit", 600, 100000);

        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, (string Group, string Client)>(context =>
            {
                // Limit only actions explicitly marked as public widget runtime endpoints.
                var action = context.GetEndpoint()?.Metadata.GetMetadata<ControllerActionDescriptor>();
                if (action is null || HttpMethods.IsOptions(context.Request.Method) ||
                    !action.MethodInfo.IsDefined(typeof(WidgetRuntimeDomainAttribute), inherit: true))
                {
                    return RateLimitPartition.GetNoLimiter(("unlimited", ""));
                }

                var controller = action.ControllerTypeInfo.AsType();
                var (group, limit) = controller == typeof(SessionsController) ? ("session", sessions)
                    : controller == typeof(DecisionsController) ? ("evaluation", evaluations)
                    : controller == typeof(EventsController) ? ("event", events)
                    : ("read", reads);

                // Use the server's connection address, not untrusted forwarding headers.
                var address = context.Connection.RemoteIpAddress;
                if (address?.IsIPv4MappedToIPv6 == true)
                    address = address.MapToIPv4();
                var client = address?.ToString() ?? "unknown";

                return RateLimitPartition.GetFixedWindowLimiter((group, client), _ =>
                    new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = limit,
                        Window = window,
                        QueueLimit = 0,
                        AutoReplenishment = true
                    });
            });

            options.OnRejected = async (context, cancellationToken) =>
            {
                var retryAfter = context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var remaining)
                    ? remaining : window;
                var seconds = Math.Max(1, (int)Math.Ceiling(retryAfter.TotalSeconds));
                var response = context.HttpContext.Response;
                response.Headers["Retry-After"] = seconds.ToString(CultureInfo.InvariantCulture);
                response.Headers["Cache-Control"] = "no-store";
                await response.WriteAsJsonAsync(new
                {
                    success = false,
                    code = "RATE_LIMIT_EXCEEDED",
                    message = "Too many widget requests. Please try again later.",
                    retryAfterSeconds = seconds
                }, cancellationToken: cancellationToken);
            };
        });
        return services;
    }

    private static int ReadSetting(IConfiguration config, string name, int fallback, int maximum)
    {
        var key = $"WidgetRateLimiting:{name}";
        var value = config.GetValue<int?>(key) ?? fallback;
        if (value < 1 || value > maximum)
            throw new InvalidOperationException($"{key} must be between 1 and {maximum}.");
        return value;
    }
}
