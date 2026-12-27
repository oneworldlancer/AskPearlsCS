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
    private static string RequireAllocationKey(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || !Valid(value))
            throw new InvalidOperationException("Invalid scoring allocation key.");

        return value;
    }

    private static bool Valid(string? s) => !string.IsNullOrWhiteSpace(s) && s != "0" && s.Length <= 128;
    private IQueryable<AskpearlsPortalUserWebsiteWidgetScoringList> Rows(string owner, string key, AskpearlsPortalUserWebsiteWidgetVersionList draft) => new WidgetDraftVersionManager(db).ConfigurationScores(owner,key,draft.WidgetTokenId,draft.WidgetVersionTokenId);
    public async Task<ScoringSnapshot> GetDraftAsync(string owner, string publicKey, CancellationToken ct = default)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var draft = await new WidgetDraftVersionManager(db).ResolveAsync(owner, publicKey, false, ct);
        var rowsRaw = await Rows(owner, publicKey, draft).AsNoTracking().Where(x => x.IsActive == true && x.IsVisible == true).OrderBy(x => x.WidgetQuestionKey).ThenBy(x => x.WidgetAnswerKey).ThenBy(x => x.RecommendationKey).Select(x => new { x.WidgetQuestionKey, x.WidgetAnswerKey, x.RecommendationKey, x.AllocatedPoints }).ToListAsync(ct);
        var rows = rowsRaw.Select(x => new ScoringAllocation(RequireAllocationKey(x.WidgetQuestionKey), RequireAllocationKey(x.WidgetAnswerKey), RequireAllocationKey(x.RecommendationKey), x.AllocatedPoints ?? 0)).ToList();
        await tx.CommitAsync(ct);
        return new(draft.WidgetVersionTokenId!, draft.WidgetVersionNumber!, rows);
    }
    public async Task<ScoringSnapshot> SaveDraftAsync(string owner, string publicKey, string expectedVersionToken, string expectedVersionNumber, IReadOnlyList<ScoringAllocation> allocations, CancellationToken ct = default)
    {
        if (allocations is null || allocations.Count == 0 || allocations.Count > 100000 || allocations.Any(x => x is null || !Valid(x.QuestionKey) || !Valid(x.AnswerKey) || !Valid(x.RecommendationKey) || x.Points < 0 || x.Points > 50)) throw new ArgumentException("Invalid allocations.");
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var d = await new WidgetDraftVersionManager(db).ResolveAsync(owner, publicKey, false, ct);
        if (d.WidgetVersionTokenId != expectedVersionToken || d.WidgetVersionNumber != expectedVersionNumber) throw new InvalidOperationException("Draft changed. Reload scoring.");
        d = await new WidgetDraftVersionManager(db).ResolveAsync(owner, publicKey, true, ct);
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
        db.Set<AskpearlsPortalUserWebsiteWidgetScoringList>().AddRange(allocations.Select(a => new AskpearlsPortalUserWebsiteWidgetScoringList { RowViewTokenId = Guid.NewGuid(), RowDataTokenId = Guid.NewGuid().ToString("N"), WidgetScoreTokenId = Guid.NewGuid().ToString("N"), IsActive = true, IsVisible = true, OwnerUserTokenId = owner, WidgetPublicKey = publicKey, WidgetTokenId = d.WidgetTokenId!, WidgetVersionTokenId = token!, WidgetQuestionKey = a.QuestionKey, WidgetAnswerKey = a.AnswerKey, RecommendationKey = a.RecommendationKey, WidgetQuestionTokenId = qs.Single(q => q.WidgetQuestionKey == a.QuestionKey).WidgetQuestionTokenId, WidgetAnswerTokenId = ans.Single(x => x.WidgetQuestionKey == a.QuestionKey && x.WidgetAnswerKey == a.AnswerKey).WidgetAnswerTokenId, RecommendationTokenId = recs.Single(x => x.RecommendationKey == a.RecommendationKey).RecommendationTokenId, AllocatedPoints = a.Points, CreatedAtUtc = now, UpdatedAtUtc = now }));
        await db.SaveChangesAsync(ct);
        var storedRaw = await Rows(owner, publicKey, d).AsNoTracking().Where(x => x.IsActive == true && x.IsVisible == true).Select(x => new { x.WidgetQuestionKey, x.WidgetAnswerKey, x.RecommendationKey, x.AllocatedPoints }).ToListAsync(ct);
        var stored = storedRaw.Select(x => new ScoringAllocation(RequireAllocationKey(x.WidgetQuestionKey), RequireAllocationKey(x.WidgetAnswerKey), RequireAllocationKey(x.RecommendationKey), x.AllocatedPoints ?? 0)).ToList();
        var expected = allocations.ToDictionary(a => (a.QuestionKey,a.AnswerKey,a.RecommendationKey), a => a.Points);
        if (stored.Count != expected.Count || stored.Select(a => (a.QuestionKey,a.AnswerKey,a.RecommendationKey)).Distinct().Count() != expected.Count || stored.Any(a => !expected.TryGetValue((a.QuestionKey,a.AnswerKey,a.RecommendationKey), out var points) || points != a.Points))
            throw new InvalidOperationException("Stored scoring allocations do not match the requested values.");
        await tx.CommitAsync(ct);
        return new(token!, d.WidgetVersionNumber!, stored);
    }
    public async Task<IReadOnlyList<ScoringAllocation>?> GetPublishedAllocationsAsync(string publicKey, string widgetToken, string versionToken, CancellationToken ct = default)
    {
        if (!Valid(publicKey) || !Valid(widgetToken) || !Valid(versionToken)) throw new InvalidOperationException("Invalid published identity.");
        var versions = await db.AskpearlsPortalUserWebsiteWidgetVersionLists.AsNoTracking().Where(x => x.WidgetPublicKey == publicKey && x.WidgetTokenId == widgetToken && x.WidgetVersionTokenId == versionToken && x.WidgetStatusCode == "published" && x.IsActive == true && x.IsVisible == true).ToListAsync(ct);
        if (versions.Count != 1 || !Valid(versions[0].OwnerUserTokenId)) throw new InvalidOperationException("Published version changed.");
        var owner = versions[0].OwnerUserTokenId!;
        var rows = await new WidgetDraftVersionManager(db).ConfigurationScores(owner, publicKey, widgetToken, versionToken).AsNoTracking().ToListAsync(ct);
        if (rows.Count == 0) return null;
        var active = rows.Where(x => x.IsActive == true && x.IsVisible == true).ToList();
        var qs = await db.AskpearlsPortalUserWebsiteWidgetQuestionLists.AsNoTracking().Where(x => x.OwnerUserTokenId == owner && x.WidgetPublicKey == publicKey && x.WidgetTokenId == widgetToken && x.WidgetVersionTokenId == versionToken && x.IsActive == true && x.IsVisible == true).ToListAsync(ct);
        var ans = await db.AskpearlsPortalUserWebsiteWidgetQuestionAnswerLists.AsNoTracking().Where(x => x.OwnerUserTokenId == owner && x.WidgetPublicKey == publicKey && x.WidgetTokenId == widgetToken && x.WidgetVersionTokenId == versionToken && x.IsActive == true && x.IsVisible == true).ToListAsync(ct);
        var recs = await db.AskpearlsPortalUserWebsiteWidgetRecommendationLists.AsNoTracking().Where(x => x.OwnerUserTokenId == owner && x.WidgetPublicKey == publicKey && x.WidgetTokenId == widgetToken && x.WidgetVersionTokenId == versionToken && x.IsActive == true && x.IsVisible == true).ToListAsync(ct);
        var rules = await db.AskpearlsPortalUserWebsiteWidgetDecisionRuleLists.AsNoTracking().Where(x => x.OwnerUserTokenId == owner && x.WidgetPublicKey == publicKey && x.WidgetTokenId == widgetToken && x.WidgetVersionTokenId == versionToken && x.IsActive == true && x.IsVisible == true).ToListAsync(ct);
        var pairs = (from q in qs from a in ans where q.WidgetQuestionTokenId == a.WidgetQuestionTokenId select (Q:q.WidgetQuestionKey!, A:a.WidgetAnswerKey!)).ToList();
        var keys = recs.Select(x => x.RecommendationKey!).ToList();
        if (qs.Count == 0 || pairs.Count == 0 || keys.Count == 0 || pairs.Any(x => !Valid(x.Q) || !Valid(x.A)) || keys.Any(x => !Valid(x)) || pairs.Distinct().Count() != pairs.Count || keys.Distinct(StringComparer.OrdinalIgnoreCase).Count() != keys.Count || qs.Any(q => !pairs.Any(p => p.Q == q.WidgetQuestionKey))) throw new InvalidOperationException("Invalid published scoring structure.");
        var seen = new HashSet<(string,string,string)>();
        foreach (var a in active)
        {
            if (!Valid(a.WidgetQuestionKey) || !Valid(a.WidgetAnswerKey) || !Valid(a.RecommendationKey) || a.AllocatedPoints is null || a.AllocatedPoints < 0 || a.AllocatedPoints > 50 || !pairs.Contains((a.WidgetQuestionKey!,a.WidgetAnswerKey!)) || !keys.Contains(a.RecommendationKey!) || !seen.Add((a.WidgetQuestionKey!,a.WidgetAnswerKey!,a.RecommendationKey!))) throw new InvalidOperationException("Invalid published scoring allocation.");
            if (a.AllocatedPoints > 0 && !rules.Any(r => r.WidgetQuestionKey == a.WidgetQuestionKey && r.WidgetAnswerKey == a.WidgetAnswerKey && r.RecommendationKey == a.RecommendationKey)) throw new InvalidOperationException("Published allocation has no matching rule.");
        }
        foreach (var p in pairs)
            if (active.Where(x => x.WidgetQuestionKey == p.Q && x.WidgetAnswerKey == p.A).Sum(x => x.AllocatedPoints ?? 0) != 50) throw new InvalidOperationException("Incomplete published scoring allocations.");
        return active.Select(x => new ScoringAllocation(x.WidgetQuestionKey!, x.WidgetAnswerKey!, x.RecommendationKey!, x.AllocatedPoints!.Value)).ToList();
    }
}
