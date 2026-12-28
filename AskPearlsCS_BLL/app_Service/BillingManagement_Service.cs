using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using AskPearlsCS_DAL.app_Repository;
using AskPearlsCS_DOMAIN.app_ContractsManager;
using Microsoft.Extensions.Options;
namespace AskPearlsCS_BLL.app_Service;
public sealed class BillingManagement_Service(BillingCustomer_Repository repository, HttpClient client, IOptions<PaddleOptions> options)
{
    private async Task<JsonElement> SendAsync(HttpMethod method, string path, object? body, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(method, "https://sandbox-api.paddle.com/" + path);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", options.Value.ApiKey);
        if (body != null) req.Content = JsonContent.Create(body);
        using var res = await client.SendAsync(req, ct);
        res.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync(ct));
        return doc.RootElement.GetProperty("data").Clone();
    }
    private async Task<string?> CustomerAsync(string owner, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(owner) || owner == "0" || !options.Value.Enabled || options.Value.Environment != "Sandbox" || string.IsNullOrWhiteSpace(options.Value.ApiKey)) return null;
        return await repository.FindAsync(owner, ct);
    }
    private static string? Str(JsonElement e, string key) => e.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
    // Return a server-verified state without exposing provider customer identifiers.
    public async Task<object?> AvailabilityAsync(string owner, CancellationToken ct)
    {
        if (await CustomerAsync(owner, ct) is not null)
            return new { state = "customer_linked" };
        if (await repository.IsUnbilledFreeAsync(owner, ct))
            return new { state = "free_without_billing" };
        return null;
    }

    public async Task<object?> TransactionsAsync(string owner, CancellationToken ct)
    {
        var customer = await CustomerAsync(owner, ct);
        if (customer == null)
            return await repository.IsUnbilledFreeAsync(owner, ct) ? Array.Empty<object>() : null;
        var data = await SendAsync(HttpMethod.Get, "transactions?customer_id=" + Uri.EscapeDataString(customer) + "&per_page=30&order_by=created_at%5BDESC%5D", null, ct);
        return data.EnumerateArray().Where(x => Str(x,"customer_id") == customer).Select(x => {
            var totals = x.GetProperty("details").GetProperty("totals");
            return new { id=Str(x,"id"), status=Str(x,"status"), date=Str(x,"billed_at") ?? Str(x,"created_at"), invoiceNumber=Str(x,"invoice_number"), totalMinor=Str(totals,"total"), currency=Str(x,"currency_code") };
        }).ToArray();
    }


    public async Task<string?> InvoiceAsync(
        string owner,
        string id,
        CancellationToken ct)
    {
        var customer = await CustomerAsync(owner, ct);

        if (customer == null ||
            !System.Text.RegularExpressions.Regex.IsMatch(
                id, "^txn_[a-zA-Z0-9]{1,64}$"))
        {
            return null;
        }

        // Verify transaction ownership.
        var txn = await SendAsync(
            HttpMethod.Get,
            "transactions/" + id,
            null,
            ct
        );

        if (Str(txn, "customer_id") != customer ||
            Str(txn, "status") != "completed")
        {
            return null;
        }

        // Retrieve the invoice directly from Paddle.
        var data = await SendAsync(
            HttpMethod.Get,
            "transactions/" + id + "/invoice",
            null,
            ct
        );

        return SafeInvoiceUrl(Str(data, "url"));
    }

    public async Task<string?> PortalAsync(string owner, CancellationToken ct)
    {
        var customer = await CustomerAsync(owner, ct); if (customer == null) return null;
        var data = await SendAsync(HttpMethod.Post, "customers/"+Uri.EscapeDataString(customer)+"/portal-sessions", new {}, ct);
        return SafeUrl(Str(data.GetProperty("urls").GetProperty("general"),"overview"));
    }
    // A canceled subscription cannot be revived. Reactivation only removes a future cancellation.
    public async Task<object?> ChangeRenewalAsync(string owner, bool reactivate, CancellationToken ct)
    {
        var customer = await CustomerAsync(owner, ct);
        if (customer == null || !System.Text.RegularExpressions.Regex.IsMatch(customer, "^ctm_[a-zA-Z0-9]{1,64}$")) return null;
        var id = await repository.FindLifecycleSubscriptionAsync(owner, customer, reactivate, ct);
        if (id == null || !System.Text.RegularExpressions.Regex.IsMatch(id, "^sub_[a-zA-Z0-9]{1,64}$")) return null;
        var path = "subscriptions/" + id;
        var s = await SendAsync(HttpMethod.Get, path, null, ct);
        if (Str(s, "id") != id || Str(s, "customer_id") != customer || Str(s, "status") != "active" ||
            Str(s, "collection_mode") != "automatic" ||
            !s.TryGetProperty("scheduled_change", out var scheduled) ||
            !s.TryGetProperty("current_billing_period", out var period) || period.ValueKind != JsonValueKind.Object ||
            !DateTimeOffset.TryParse(Str(period, "ends_at"), out var end) || end <= DateTimeOffset.UtcNow) return null;
        if (reactivate)
        {
            if (scheduled.ValueKind != JsonValueKind.Object || Str(scheduled, "action") != "cancel" ||
                !DateTimeOffset.TryParse(Str(scheduled, "effective_at"), out var effective) || effective <= DateTimeOffset.UtcNow)
                return null;
        }
        else if (scheduled.ValueKind != JsonValueKind.Null) return null;
        // Never mutate entitlement rows in a provider response. The signed webhook owns that transition.
        var changed = reactivate
            ? await SendAsync(HttpMethod.Patch, path, new Dictionary<string, object?> { ["scheduled_change"] = null }, ct)
            : await SendAsync(HttpMethod.Post, path + "/cancel", new { effective_from = "next_billing_period" }, ct);
        if (Str(changed, "id") != id || Str(changed, "customer_id") != customer || Str(changed, "status") != "active" ||
            !changed.TryGetProperty("scheduled_change", out var confirmed) ||
            (reactivate ? confirmed.ValueKind != JsonValueKind.Null :
                confirmed.ValueKind != JsonValueKind.Object || Str(confirmed, "action") != "cancel"))
            throw new InvalidOperationException("Provider renewal state requires reconciliation.");
        return new { status = "pending_verification", cancelAtPeriodEnd = !reactivate };
    }

    private static string? SafeUrl(string? url) => Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme == "https" && string.IsNullOrEmpty(u.UserInfo) && (u.Host == "paddle.com" || u.Host.EndsWith(".paddle.com", StringComparison.OrdinalIgnoreCase)) ? url : null;




    private static string? SafeInvoiceUrl(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;

        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri))
            return null;

        if (!string.Equals(
                uri.Scheme,
                Uri.UriSchemeHttps,
                StringComparison.OrdinalIgnoreCase))
            return null;

        if (!string.IsNullOrEmpty(uri.UserInfo))
            return null;

        if (!uri.IsDefaultPort)
            return null;

        var host = uri.Host;

        bool isPaddle =
            host.Equals(
                "paddle.com",
                StringComparison.OrdinalIgnoreCase)
            ||
            host.EndsWith(
                ".paddle.com",
                StringComparison.OrdinalIgnoreCase);

        bool isInvoiceStorage =
            host.Equals(
                "s3.us-east-1.amazonaws.com",
                StringComparison.OrdinalIgnoreCase);

        return isPaddle || isInvoiceStorage
            ? value
            : null;
    }












}

