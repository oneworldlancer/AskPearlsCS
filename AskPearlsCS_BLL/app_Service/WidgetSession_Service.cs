using AskPearlsCS_DAL.app_Repository;
namespace AskPearlsCS_BLL.app_Service;
public sealed class WidgetSession_Service(IWidgetSession_Repository repository) : IWidgetSession_Service
{
    public Task<WidgetSessionStartResult> StartAsync(string? publicKey, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(publicKey))
            return Task.FromResult(new WidgetSessionStartResult(400, new { success = false, message = "PublicKey is required." }));
        return repository.StartAsync(publicKey.Trim(), ct);
    }
}
