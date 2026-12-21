using AskPearlsCS_BLL.app_Service;

namespace AskPearlsCS_API.Workers;

public sealed class SubscriptionLifecycleNotificationWorker(
    IServiceScopeFactory scopes, IConfiguration config,
    ILogger<SubscriptionLifecycleNotificationWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        long cursor = 0;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (config.GetValue<bool>("Paddle:WebhookWorkerEnabled") &&
                    config.GetValue<bool>("Paddle:IsolatedSandboxDatabase") &&
                    config.GetValue<bool>("Paddle:LifecycleNotificationWorkerEnabled"))
                {
                    using var scope = scopes.CreateScope();
                    cursor = await scope.ServiceProvider.GetRequiredService<SubscriptionLifecycleNotification_Service>()
                        .RunBatchAsync(cursor, stoppingToken);
                }
                else cursor = 0;
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex) { logger.LogError("Subscription lifecycle worker failed: {ErrorType}", ex.GetType().Name); }
            try { await Task.Delay(cursor == 0 ? TimeSpan.FromMinutes(15) : TimeSpan.FromSeconds(10), stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
        }
    }
}
