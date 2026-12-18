using System;
using System.Collections.Generic;
using System.Linq;
using System.Data;
using System.Threading;
using System.Threading.Tasks;
using AskPearlsCS_DAL.DBContext;
using AskPearlsCS_DAL.DBModels;
using Microsoft.EntityFrameworkCore;
namespace AskPearlsCS_DAL.app_Repository;
public sealed class WidgetScoring_Repository(DBContextModel db) : IWidgetScoring_Repository
{
    private static bool Valid(string? s) => !string.IsNullOrWhiteSpace(s) && s != "0" && s.Length <= 128;
    private async Task<AskpearlsPortalUserWebsiteWidgetVersionList> Draft(string owner, string key, CancellationToken ct)
    {
        if (!Valid(owner) || !Valid(key)) throw new ArgumentException("Invalid widget identity.");
        var widget = await db.AskpearlsPortalUserWebsiteWidgetLists.AsNoTracking().SingleOrDefaultAsync(x => x.OwnerUserTokenId == owner && x.WidgetPublicKey == key && x.IsActive == true && x.IsVisible == true, ct);
        if (widget is null) throw new KeyNotFoundException("Widget not found.");
        var versions = await db.AskpearlsPortalUserWebsiteWidgetVersionLists.AsNoTracking().Where(x => x.OwnerUserTokenId == owner && x.WidgetPublicKey == key && x.WidgetTokenId == widget.WidgetTokenId && x.IsActive == true && x.IsVisible == true).ToListAsync(ct);
        var drafts = versions.Where(x => x.WidgetStatusCode == "draft").ToList();
        if (drafts.Count != 1 || !Valid(drafts[0].WidgetVersionTokenId) || !Valid(drafts[0].WidgetTokenId) || !Valid(drafts[0].WidgetVersionNumber)) throw new InvalidOperationException("A unique valid draft is required.");
        var draft = drafts[0];
        if (versions.Any(x => x.WidgetStatusCode != "draft" && string.Equals(x.WidgetVersionTokenId, draft.WidgetVersionTokenId, StringComparison.OrdinalIgnoreCase))) throw new InvalidOperationException("Draft shares a live or archived version token.");
        return draft;
    }
    private IQueryable<AskpearlsPortalUserWebsiteWidgetScoringList> Rows(string owner, string key, AskpearlsPortalUserWebsiteWidgetVersionList draft) => db.Set<AskpearlsPortalUserWebsiteWidgetScoringList>().Where(x => x.OwnerUserTokenId == owner && x.WidgetPublicKey == key && x.WidgetTokenId == draft.WidgetTokenId && x.WidgetVersionTokenId == draft.WidgetVersionTokenId);
    public async Task<ScoringSnapshot> GetDraftAsync(string owner, string publicKey, CancellationToken ct = default)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var draft = await Draft(owner, publicKey, ct);
        var rows = await Rows(owner, publicKey, draft).AsNoTracking().OrderBy(x => x.WidgetQuestionKey).ThenBy(x => x.WidgetAnswerKey).ThenBy(x => x.RecommendationKey).Select(x => new ScoringAllocation(x.WidgetQuestionKey, x.WidgetAnswerKey, x.RecommendationKey, x.AllocatedPoints ?? 0)).ToListAsync(ct);
        await tx.CommitAsync(ct);
        return new(draft.WidgetVersionTokenId!, draft.WidgetVersionNumber!, rows);
    }
    public async Task<ScoringSnapshot> SaveDraftAsync(string owner, string publicKey, string expectedVersionToken, string expectedVersionNumber, IReadOnlyList<ScoringAllocation> allocations, CancellationToken ct = default)
    {
        if (allocations is null || allocations.Count == 0 || allocations.Count > 100000 || allocations.Any(x => x is null || !Valid(x.QuestionKey) || !Valid(x.AnswerKey) || !Valid(x.RecommendationKey) || x.Points < 0 || x.Points > 50)) throw new ArgumentException("Invalid allocations.");
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var d = await Draft(owner, publicKey, ct);
        if (d.WidgetVersionTokenId != expectedVersionToken || d.WidgetVersionNumber != expectedVersionNumber) throw new InvalidOperationException("Draft changed. Reload scoring.");
        var token = d.WidgetVersionTokenId;
        var qs = await db.AskpearlsPortalUserWebsiteWidgetQuestionLists.AsNoTracking().Where(x => x.OwnerUserTokenId == owner && x.WidgetPublicKey == publicKey && x.WidgetTokenId == d.WidgetTokenId && x.WidgetVersionTokenId == token && x.IsActive == true && x.IsVisible == true).ToListAsync(ct);
        var ans = await db.AskpearlsPortalUserWebsiteWidgetQuestionAnswerLists.AsNoTracking().Where(x => x.OwnerUserTokenId == owner && x.WidgetPublicKey == publicKey && x.WidgetTokenId == d.WidgetTokenId && x.WidgetVersionTokenId == token && x.IsActive == true && x.IsVisible == true).ToListAsync(ct);
        var recs = await db.AskpearlsPortalUserWebsiteWidgetRecommendationLists.AsNoTracking().Where(x => x.OwnerUserTokenId == owner && x.WidgetPublicKey == publicKey && x.WidgetTokenId == d.WidgetTokenId && x.WidgetVersionTokenId == token && x.IsActive == true && x.IsVisible == true).ToListAsync(ct);
        var rules = await db.AskpearlsPortalUserWebsiteWidgetDecisionRuleLists.AsNoTracking().Where(x => x.OwnerUserTokenId == owner && x.WidgetPublicKey == publicKey && x.WidgetTokenId == d.WidgetTokenId && x.WidgetVersionTokenId == token && x.IsActive == true && x.IsVisible == true).ToListAsync(ct);
        // Use canonical stored identifiers, never array indexes or display text.
        var pairs = (from q in qs from a in ans where q.WidgetQuestionTokenId == a.WidgetQuestionTokenId select (Q:q.WidgetQuestionKey!, A:a.WidgetAnswerKey!)).ToList();
        var keys = recs.Select(x => x.RecommendationKey!).ToList();
        if (qs.Count == 0 || pairs.Count == 0 || keys.Count == 0 || pairs.Any(x => !Valid(x.Q) || !Valid(x.A)) || keys.Any(x => !Valid(x)) || pairs.Distinct().Count() != pairs.Count || keys.Distinct(StringComparer.OrdinalIgnoreCase).Count() != keys.Count || qs.Any(q => !pairs.Any(p => p.Q == q.WidgetQuestionKey))) throw new InvalidOperationException("Draft questions or recommendations are incomplete.");
        var seen = new HashSet<(string,string,string)>();
        foreach (var a in allocations)
        {
            if (!pairs.Contains((a.QuestionKey,a.AnswerKey)) || !keys.Contains(a.RecommendationKey) || !seen.Add((a.QuestionKey,a.AnswerKey,a.RecommendationKey))) throw new ArgumentException("Unknown or duplicate allocation key.");
            if (a.Points > 0 && !rules.Any(r => r.WidgetQuestionKey == a.QuestionKey && r.WidgetAnswerKey == a.AnswerKey && r.RecommendationKey == a.RecommendationKey)) throw new ArgumentException("Positive allocation requires a matching rule condition.");
        }
        foreach (var p in pairs)
            if (allocations.Where(x => x.QuestionKey == p.Q && x.AnswerKey == p.A).Sum(x => x.Points) != 50) throw new ArgumentException($"Answer {p.Q}/{p.A} must allocate exactly 50 points.");
        await Rows(owner, publicKey, d).ExecuteDeleteAsync(ct);
        var now = DateTime.UtcNow;
        db.Set<AskpearlsPortalUserWebsiteWidgetScoringList>().AddRange(allocations.Select(a => new AskpearlsPortalUserWebsiteWidgetScoringList { RowViewTokenId = Guid.NewGuid(), OwnerUserTokenId = owner, WidgetPublicKey = publicKey, WidgetTokenId = d.WidgetTokenId!, WidgetVersionTokenId = token!, WidgetQuestionKey = a.QuestionKey, WidgetAnswerKey = a.AnswerKey, RecommendationKey = a.RecommendationKey, AllocatedPoints = a.Points, CreatedAtUtc = now, UpdatedAtUtc = now }));
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return new(token!, d.WidgetVersionNumber!, allocations.ToArray());
    }
}
