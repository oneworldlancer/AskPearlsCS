using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
namespace AskPearlsCS_DAL.app_Repository;
public sealed record ScoringAllocation(string QuestionKey, string AnswerKey, string RecommendationKey, int Points);
public sealed record ScoringSnapshot(string VersionToken, string VersionNumber, IReadOnlyList<ScoringAllocation> Allocations);
public interface IWidgetScoring_Repository
{
    Task<ScoringSnapshot> GetDraftAsync(string owner, string publicKey, CancellationToken ct = default);
    Task<ScoringSnapshot> SaveDraftAsync(string owner, string publicKey, string expectedVersionToken, string expectedVersionNumber, IReadOnlyList<ScoringAllocation> allocations, CancellationToken ct = default);
    // Null means a valid published legacy version with no configuration allocations.
    Task<IReadOnlyList<ScoringAllocation>?> GetPublishedAllocationsAsync(string publicKey, string widgetToken, string versionToken, CancellationToken ct = default);
}
