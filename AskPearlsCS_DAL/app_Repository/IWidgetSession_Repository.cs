namespace AskPearlsCS_DAL.app_Repository;

public sealed record WidgetSessionStartResult(int StatusCode, object Body);

public interface IWidgetSession_Repository
{
    Task<WidgetSessionStartResult> StartAsync(string publicKey, CancellationToken ct = default);
}
