using AskPearlsCS_DAL.DBContext;
using AskPearlsCS_DOMAIN.app_ContractsManager;
using Microsoft.EntityFrameworkCore;

namespace AskPearlsCS_DAL.app_Repository;

public sealed class Analytics_Repository(DBContextModel db) : IAnalytics_Repository
{
    static string Code(string? code, string? type) =>
        (string.IsNullOrWhiteSpace(code) || code.Trim() == "0" ? type ?? "" : code).Trim().ToLowerInvariant();

    static string Kind(string s) => s switch
    {
        "started" or "start" or "session_started" or "widget_started" => "started",
        "completed" or "complete" or "session_completed" or "widget_completed" or "decision.completed" or "decision_completed" => "completed",
        "recommended" or "recommendation_shown" or "recommendation_displayed" => "recommended",
        "published" or "widget_published" => "published",
        "question_answered" or "recommendation_clicked" => "interaction",
        _ => "system"
    };

    sealed record Session(string Key, string Token, DateTime Date);
    sealed record Event(string Key, string SessionToken, string Token, DateTime Date, string Code, long RowId)
    {
        public string Type => Kind(Code);
    }

    static AnalyticsTotalsDto Totals(IEnumerable<Session> sessions, IEnumerable<Event> events)
    {
        var startedSessions = sessions.Where(s => !string.IsNullOrWhiteSpace(s.Token) && s.Token != "0")
            .Select(s => (s.Key, s.Token)).ToHashSet();
        long views = sessions.LongCount();
        long started = startedSessions.Count;
        long completed = events.Where(e => e.Type == "completed" && startedSessions.Contains((e.Key, e.SessionToken)))
            .Select(e => (e.Key, e.SessionToken)).Distinct().LongCount();
        long interactions = events.LongCount(e => e.Type == "interaction");
        long recommendations = events.LongCount(e => e.Type == "recommended");
        return new(views, interactions, started, completed, recommendations,
            started == 0 ? 0 : Math.Round(100.0 * completed / started, 1))
        { CtaClicks = events.LongCount(e => e.Code == "recommendation_clicked") };
    }

    public async Task<AnalyticsDashboardDto> GetAsync(string owner, int days, string? publicKey, string? activityType, CancellationToken ct, int activityPage = 1, int activityPageSize = 5)
    {
        days = Math.Max(1, days);
        if (activityPage < 1 || activityPageSize is not (5 or 10 or 25 or 50 or 100)) throw new ArgumentOutOfRangeException(nameof(activityPage));
        var end = DateTime.UtcNow;
        var start = end.Date.AddDays(1 - days);
        var previousStart = start.AddDays(-days);
        var owned = await db.AskpearlsPortalUserWebsiteWidgetLists.AsNoTracking()
            .Where(w => w.OwnerUserTokenId == owner && w.IsVisible == true)
            .Select(w => new { w.WidgetTokenId, w.WidgetPublicKey, w.WidgetName, w.WidgetStatusCode, w.WidgetStatus }).ToListAsync(ct);
        if (!string.IsNullOrWhiteSpace(publicKey)) owned = owned.Where(w => w.WidgetPublicKey == publicKey).ToList();
        var keys = owned.Select(w => w.WidgetTokenId).Where(x => x != null).Select(x => x!).ToArray();
        var sessions = await db.AskpearlsPortalUserWebsiteWidgetSessionLists.AsNoTracking()
            .Where(s => s.OwnerUserTokenId == owner && keys.Contains(s.WidgetTokenId!) && s.CreatedAtUtc >= previousStart && s.CreatedAtUtc <= end)
            .Select(s => new { s.WidgetTokenId, s.CreatedAtUtc, s.WidgetSessionTokenId }).ToListAsync(ct);
        var events = await db.AskpearlsPortalUserWebsiteWidgetEventLists.AsNoTracking()
            .Where(e => e.OwnerUserTokenId == owner && keys.Contains(e.WidgetTokenId!) && e.CreatedAtUtc >= previousStart && e.CreatedAtUtc <= end)
            .Select(e => new { e.WidgetTokenId, e.CreatedAtUtc, e.WidgetEventCode, e.WidgetEventType, e.WidgetEventTokenId, e.WidgetSessionTokenId, e.UwebsiteWidgetEventId }).ToListAsync(ct);
        var ss = sessions.Where(s => s.CreatedAtUtc.HasValue).Select(s => new Session(s.WidgetTokenId ?? "", s.WidgetSessionTokenId ?? "", s.CreatedAtUtc!.Value)).ToArray();
        var es = events.Where(e => e.CreatedAtUtc.HasValue).Select(e => new Event(e.WidgetTokenId ?? "", e.WidgetSessionTokenId ?? "", e.WidgetEventTokenId ?? "", e.CreatedAtUtc!.Value, Code(e.WidgetEventCode, e.WidgetEventType), e.UwebsiteWidgetEventId)).ToArray();
        var currentS = ss.Where(x => x.Date >= start).ToArray();
        var currentE = es.Where(x => x.Date >= start).ToArray();
        var previousS = ss.Where(x => x.Date < start).ToArray();
        var previousE = es.Where(x => x.Date < start).ToArray();
        var widgets = owned.Select(w => {
            var t = Totals(currentS.Where(s => s.Key == w.WidgetTokenId), currentE.Where(e => e.Key == w.WidgetTokenId));
            return new AnalyticsWidgetDto(w.WidgetPublicKey ?? "", w.WidgetName ?? "Unnamed widget", w.WidgetStatusCode ?? w.WidgetStatus ?? "draft", t.Views, t.Interactions, t.Started, t.Completed, t.Recommendations, t.CompletionRate) { CtaClicks = t.CtaClicks };
        }).ToArray();
        var chart = Enumerable.Range(0, days).Select(i => {
            var day = start.AddDays(i);
            return new AnalyticsDayDto(day.ToString("yyyy-MM-dd"), currentS.LongCount(s => s.Date.Date == day), currentE.LongCount(e => e.Date.Date == day && e.Type == "interaction"));
        }).ToArray();
        var names = owned.Where(w => w.WidgetTokenId != null).ToDictionary(w => w.WidgetTokenId!, w => new { Key = w.WidgetPublicKey ?? "", Name = w.WidgetName ?? "Unnamed widget" });
        var matching = currentE.Where(e => activityType switch
        {
            null or "" or "all" => true,
            "clicked" => e.Code == "recommendation_clicked",
            "answered" => e.Code == "question_answered",
            _ => e.Type == activityType
        }).ToArray();
        var totalPages = Math.Max(1, (int)Math.Ceiling((double)matching.Length / activityPageSize));
        var page = Math.Min(activityPage, totalPages);
        var activity = matching.OrderByDescending(e => e.Date).ThenByDescending(e => e.RowId)
            .Skip((page - 1) * activityPageSize).Take(activityPageSize).Select(e => {
                var w = names.GetValueOrDefault(e.Key);
                var title = e.Code switch {
                    "question_answered" => "Question answered",
                    "recommendation_clicked" => "Recommendation clicked",
                    "widget_loaded" => "Widget loaded",
                    "widget_restarted" => "Widget restarted",
                    "evaluation_started" => "Evaluation started",
                    "recommendation_generated" => "Recommendation generated",
                    _ => e.Type switch { "started" => "Widget started", "completed" => "Recommendation session completed", "recommended" => "Recommendation displayed", "published" => "Widget published", _ => "Widget event" }
                };
                return new AnalyticsEventDto(e.Token, w?.Key ?? "", w?.Name ?? "Widget", e.Type, title, (w?.Name ?? "Widget") + " · " + title, e.Date);
            }).ToArray();
        return new(Totals(currentS, currentE), Totals(previousS, previousE), widgets, chart, activity)
        { ActivityPage = page, ActivityPageSize = activityPageSize, ActivityTotalCount = matching.Length };
    }
}

