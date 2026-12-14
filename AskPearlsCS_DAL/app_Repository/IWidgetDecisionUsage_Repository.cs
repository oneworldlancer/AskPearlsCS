namespace AskPearlsCS_DAL.app_Repository;
public interface IWidgetDecisionUsage_Repository
{
    Task<(string Code, string? ResultJson)> RecordAsync(string key, string sessionToken,
        string versionToken, string requestHash, string resultJson, CancellationToken ct = default);
}
