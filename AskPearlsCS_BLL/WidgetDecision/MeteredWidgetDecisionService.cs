using System.Security.Cryptography;
using System.Text.Json;
using AskPearlsCS_BLL.DTOs;
using AskPearlsCS_BLL.DecisionOSManager;
using AskPearlsCS_BLL.app_Service;
using AskPearlsCS_DAL.app_Repository;

namespace AskPearlsCS_BLL.WidgetDecision;
public sealed class MeteredWidgetDecisionService(IWidgetDecisionService engine,
    IWidgetVersion_Service versions, IWidgetDecisionUsage_Repository usage)
{
    public async Task<(string Code, DecisionResult? Result)> EvaluateAsync(DecisionEvaluationRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.WidgetKey) || string.IsNullOrWhiteSpace(request.WidgetSessionTokenId)
            || request.Answers is null || request.Answers.Count == 0) return ("INVALID_REQUEST", null);
        var version = await versions.GetPublishedVersionAsync(request.WidgetKey);
        if (version is null || string.IsNullOrWhiteSpace(version.VersionTokenId)) return ("INVALID_SESSION", null);
        var result = await engine.EvaluateAsync(request);
        if (!result.Success || result.BestRecommendation is null) return ("INVALID_REQUEST", null);
        var current = await versions.GetPublishedVersionAsync(request.WidgetKey);
        if (current?.VersionTokenId != version.VersionTokenId) return ("INVALID_SESSION", null);
        var hash = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
            request.Answers.OrderBy(x => x.Key, StringComparer.Ordinal).ToArray())));
        var recorded = await usage.RecordAsync(request.WidgetKey, request.WidgetSessionTokenId,
            version.VersionTokenId, hash, JsonSerializer.Serialize(result), ct);
        return (recorded.Code, recorded.ResultJson is null ? null : JsonSerializer.Deserialize<DecisionResult>(recorded.ResultJson));
    }
}
