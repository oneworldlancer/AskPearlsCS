using AskPearlsCS_DAL.app_Repository;
namespace AskPearlsCS_BLL.app_Service;
public interface IWidgetSession_Service
{
    Task<WidgetSessionStartResult> StartAsync(string? publicKey, CancellationToken ct = default);
}
