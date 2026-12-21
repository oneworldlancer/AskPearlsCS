using AskPearlsCS_DOMAIN.app_ContractsManager;
using AskPearlsCS_DOMAIN.app_Service;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace AskPearlsCS_BLL.app_Service;

// Post-commit confirmations are best-effort and use a fresh DbContext.
// A notification failure must not turn a successful primary action into a failure.
public static class NotificationDelivery
{
    public static async Task TryCreateAsync(IServiceScopeFactory scopes, ILogger logger,
        NotificationCreateRequest request)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            var service = scope.ServiceProvider.GetRequiredService<INotification_Service>();
            await service.CreateAsync(request, timeout.Token);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Unable to deliver notification {Code} after successful operation.", request.Code);
        }
    }
}
