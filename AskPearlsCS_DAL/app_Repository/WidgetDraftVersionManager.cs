using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AskPearlsCS_DAL.DBContext;
using AskPearlsCS_DAL.DBModels;
using Microsoft.EntityFrameworkCore;

namespace AskPearlsCS_DAL.app_Repository;

// All callers must own the serializable transaction, including the final edit.
public sealed class WidgetDraftVersionManager(DBContextModel db)
{
    private static string NewToken() => Guid.NewGuid().ToString("N");
    private static bool Valid(string? s) => !string.IsNullOrWhiteSpace(s) && s != "0";
    public async Task<AskpearlsPortalUserWebsiteWidgetVersionList> ResolveAsync(string owner, string key, bool create, CancellationToken ct = default)
    {
        if (db.Database.CurrentTransaction is null) throw new InvalidOperationException("Version resolution requires a transaction.");
        var widget = await db.AskpearlsPortalUserWebsiteWidgetLists.SingleOrDefaultAsync(x => x.OwnerUserTokenId == owner && x.WidgetPublicKey == key && x.IsActive == true && x.IsVisible == true, ct) ?? throw new KeyNotFoundException("Widget not found.");
        var versions = await db.AskpearlsPortalUserWebsiteWidgetVersionLists.Where(x => x.OwnerUserTokenId == owner && x.WidgetPublicKey == key && x.WidgetTokenId == widget.WidgetTokenId).ToListAsync(ct);
        var drafts = versions.Where(x => x.WidgetStatusCode == "draft" && x.IsActive == true && x.IsVisible == true).ToList();
        var live = versions.Where(x => x.WidgetStatusCode == "published" && x.IsActive == true && x.IsVisible == true).ToList();
        if (drafts.Count > 1 || live.Count > 1 || (live.Count == 1 && live[0].WidgetVersionNumber != widget.WidgetPublishedVersion)) throw new InvalidOperationException("Conflicting widget versions.");
        var source = drafts.SingleOrDefault() ?? live.SingleOrDefault() ?? throw new InvalidOperationException("No editable or published version.");
        if (!Valid(source.WidgetVersionTokenId) || !Valid(source.WidgetTokenId) || !int.TryParse(source.WidgetVersionNumber, out var number) || number <= 0 || versions.Any(x => x != source && string.Equals(x.WidgetVersionTokenId, source.WidgetVersionTokenId, StringComparison.OrdinalIgnoreCase))) throw new InvalidOperationException("Invalid or shared version token.");
        if (!create || drafts.Count == 1) return source;
        var token = NewToken();
        var next = checked(versions.Select(x => int.TryParse(x.WidgetVersionNumber, out var n) ? n : 0).DefaultIfEmpty(0).Max() + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
        var now = DateTime.UtcNow;
        T Copy<T>(T row) where T : class
        {
            var entry = db.Entry(row);
            var clone = (T)entry.CurrentValues.ToObject();
            var target = db.Entry(clone);
            foreach (var pk in target.Metadata.FindPrimaryKey()!.Properties) target.Property(pk.Name).CurrentValue = Activator.CreateInstance(pk.ClrType);
            void Set(string name, object? value) { if (target.Metadata.FindProperty(name) != null) target.Property(name).CurrentValue = value; }
            Set("RowViewTokenId", Guid.NewGuid()); Set("RowDataTokenId", NewToken()); Set("WidgetVersionTokenId", token); Set("WidgetVersionNumber", next);
            Set("WidgetVersionTokenId1", "0"); Set("WidgetVersionTokenId2", "0"); Set("WidgetVersionTokenId3", "0"); Set("WidgetVersionTokenId4", "0");
            Set("WidgetStatusCode", "draft"); Set("WidgetStatusText", "draft"); Set("WidgetStatus", "draft"); Set("IsNew", true); Set("CreatedAtUtc", now); Set("UpdatedAtUtc", now);
            return clone;
        }
        var old = source.WidgetVersionTokenId;
        var wt = source.WidgetTokenId;
        var qs = await db.AskpearlsPortalUserWebsiteWidgetQuestionLists.AsNoTracking().Where(x => x.OwnerUserTokenId == owner && x.WidgetPublicKey == key && x.WidgetTokenId == wt && x.WidgetVersionTokenId == old && x.IsVisible == true).ToListAsync(ct);
        var ans = await db.AskpearlsPortalUserWebsiteWidgetQuestionAnswerLists.AsNoTracking().Where(x => x.OwnerUserTokenId == owner && x.WidgetPublicKey == key && x.WidgetTokenId == wt && x.WidgetVersionTokenId == old && x.IsVisible == true).ToListAsync(ct);
        var recs = await db.AskpearlsPortalUserWebsiteWidgetRecommendationLists.AsNoTracking().Where(x => x.OwnerUserTokenId == owner && x.WidgetPublicKey == key && x.WidgetTokenId == wt && x.WidgetVersionTokenId == old && x.IsVisible == true).ToListAsync(ct);
        var rules = await db.AskpearlsPortalUserWebsiteWidgetDecisionRuleLists.AsNoTracking().Where(x => x.OwnerUserTokenId == owner && x.WidgetPublicKey == key && x.WidgetTokenId == wt && x.WidgetVersionTokenId == old && x.IsVisible == true).ToListAsync(ct);
        if (qs.Any(x => !Valid(x.WidgetQuestionTokenId)) || ans.Any(x => !Valid(x.WidgetAnswerTokenId)) || recs.Any(x => !Valid(x.RecommendationTokenId))) throw new InvalidOperationException("Missing content identity.");
        var qmap = qs.GroupBy(x => x.WidgetQuestionTokenId!).ToDictionary(x => x.Key, x => x.Count() == 1 ? NewToken() : throw new InvalidOperationException("Duplicate question token."));
        var amap = ans.GroupBy(x => x.WidgetAnswerTokenId!).ToDictionary(x => x.Key, x => x.Count() == 1 ? NewToken() : throw new InvalidOperationException("Duplicate answer token."));
        var rmap = recs.GroupBy(x => x.RecommendationTokenId!).ToDictionary(x => x.Key, x => x.Count() == 1 ? NewToken() : throw new InvalidOperationException("Duplicate recommendation token."));
        string? Map(Dictionary<string,string> map, string? id) => !Valid(id) ? id : map.TryGetValue(id!, out var value) ? value : throw new InvalidOperationException("Unresolved version reference.");
        var draft = Copy(source); draft.ActiveStatus = "pending"; db.Add(draft);
        foreach (var row in qs) { var c = Copy(row); c.WidgetQuestionTokenId = Map(qmap,row.WidgetQuestionTokenId); db.Add(c); }
        foreach (var row in ans) { var c = Copy(row); c.WidgetQuestionTokenId = Map(qmap,row.WidgetQuestionTokenId); c.WidgetAnswerTokenId = Map(amap,row.WidgetAnswerTokenId); db.Add(c); }
        foreach (var row in recs) { var c = Copy(row); c.RecommendationTokenId = Map(rmap,row.RecommendationTokenId); db.Add(c); }
        var groups = new Dictionary<string,string>();
        foreach (var row in rules) { var c = Copy(row); var group = row.DecisionRuleTokenId; if (!Valid(group)) throw new InvalidOperationException("Missing rule group token."); if (!groups.TryGetValue(group!, out var id)) groups[group!] = id = NewToken(); c.DecisionRuleTokenId = id; c.WidgetQuestionTokenId = Map(qmap,row.WidgetQuestionTokenId); c.WidgetAnswerTokenId = Map(amap,row.WidgetAnswerTokenId); c.RecommendationTokenId = Map(rmap,row.RecommendationTokenId); db.Add(c); }
        var scores = await ConfigurationScores(owner,key,wt,old).AsNoTracking().Where(x => x.IsActive == true && x.IsVisible == true).ToListAsync(ct);
        foreach (var row in scores) { var c = Copy(row); c.WidgetScoreTokenId = NewToken(); c.WidgetQuestionTokenId = Map(qmap,row.WidgetQuestionTokenId); c.WidgetAnswerTokenId = Map(amap,row.WidgetAnswerTokenId); c.RecommendationTokenId = Map(rmap,row.RecommendationTokenId); db.Add(c); }
        await db.SaveChangesAsync(ct);
        return draft;
    }
    public IQueryable<AskpearlsPortalUserWebsiteWidgetScoringList> ConfigurationScores(string owner,string key,string? widget,string? token) => db.Set<AskpearlsPortalUserWebsiteWidgetScoringList>().Where(x => x.OwnerUserTokenId == owner && x.WidgetPublicKey == key && x.WidgetTokenId == widget && x.WidgetVersionTokenId == token && (x.SessionTokenId == null || x.SessionTokenId == "" || x.SessionTokenId == "0") && (x.UserSessionTokenId == null || x.UserSessionTokenId == "" || x.UserSessionTokenId == "0") && (x.WidgetSessionTokenId == null || x.WidgetSessionTokenId == "" || x.WidgetSessionTokenId == "0") && (x.WidgetActivityTokenId == null || x.WidgetActivityTokenId == "" || x.WidgetActivityTokenId == "0") && (x.WidgetSessionActivityTokenId == null || x.WidgetSessionActivityTokenId == "" || x.WidgetSessionActivityTokenId == "0"));
}
