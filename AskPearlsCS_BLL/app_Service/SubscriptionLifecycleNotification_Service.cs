using System.Net.Http.Headers;
using System.Text.Json;
using AskPearlsCS_DAL.app_Repository;
using AskPearlsCS_DOMAIN.app_ContractsManager;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Logging;

namespace AskPearlsCS_BLL.app_Service;
public sealed class SubscriptionLifecycleNotification_Service(
    SubscriptionLifecycleNotification_Repository repository, HttpClient client,
    IOptions<PaddleOptions> options, ILogger<SubscriptionLifecycleNotification_Service> logger)
{
    private static string? Str(JsonElement e, string key) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(key, out var value) &&
        value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    private static JsonElement Obj(JsonElement e, string key) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(key, out var value) ? value : default;
    private static DateTimeOffset? Date(JsonElement e, string key) =>
        DateTimeOffset.TryParse(Str(e, key), out var date) ? date : null;
    private static bool Valid(string id, string prefix) => id.StartsWith(prefix, StringComparison.Ordinal) &&
        id.Length > prefix.Length && id.Length <= 80 && id.All(c => char.IsAsciiLetterOrDigit(c) || c == '_');

    public async Task<long> RunBatchAsync(long afterId, CancellationToken ct)
    {
        if (options.Value.Environment != "Sandbox" || string.IsNullOrWhiteSpace(options.Value.ApiKey)) return 0;
        const int batchSize = 25;
        var candidates = await repository.GetDueAsync(afterId, batchSize, DateTimeOffset.UtcNow, ct);
        foreach (var candidate in candidates)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                if (!Valid(candidate.ProviderSubscription, "sub_") || !Valid(candidate.Customer, "ctm_") ||
                    await repository.AlreadyNotifiedAsync(candidate, ct)) continue;

                // GET only. A stale local cancellation schedule is not sufficient evidence.
                using var req = new HttpRequestMessage(HttpMethod.Get,
                    "https://sandbox-api.paddle.com/subscriptions/" + candidate.ProviderSubscription);
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", options.Value.ApiKey);
                using var res = await client.SendAsync(req, ct);
                res.EnsureSuccessStatusCode();
                using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync(ct));
                var s = doc.RootElement.GetProperty("data");
                var scheduled = Obj(s, "scheduled_change");
                var period = Obj(s, "current_billing_period");
                var end = Date(scheduled, "effective_at");
                if (Str(s, "id") != candidate.ProviderSubscription || Str(s, "customer_id") != candidate.Customer ||
                    end != candidate.End ||
                    !SubscriptionLifecycleNotificationPolicy.ReminderDue(Str(s, "status"), Str(scheduled, "action"),
                        end, Date(period, "ends_at"), DateTimeOffset.UtcNow)) continue;

                await repository.CreateReminderAsync(candidate, ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception ex)
            {
                // No raw payloads, IDs or provider credentials in logs.
                logger.LogWarning("Subscription reminder candidate skipped: {ErrorType}", ex.GetType().Name);
            }
        }
        // Keyset paging makes later candidates reachable even if earlier ones fail.
        // A new scan revisits transient failures and newly eligible lower IDs.
        return candidates.Count == batchSize ? candidates[^1].Id : 0;
    }
}
