using System.Globalization;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using AskPearlsCS_DAL.app_Repository;
using AskPearlsCS_DOMAIN.app_ContractsManager;
using Microsoft.Extensions.Options;

namespace AskPearlsCS_BLL.app_Service;
public sealed class SubscriptionDowngrade_Service(SubscriptionDowngrade_Repository repository,HttpClient client,IOptions<PaddleOptions> options)
{
    private static bool Valid(string? id,string prefix) => id != null && Regex.IsMatch(id,"^"+prefix+"_[a-zA-Z0-9]{1,64}$");
    private static JsonElement Obj(JsonElement e,string key) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(key,out var v) ? v : default;
    private static string? Str(JsonElement e,string key) => Obj(e,key).ValueKind == JsonValueKind.String ? Obj(e,key).GetString() : null;
    private static DateTimeOffset? Date(JsonElement e,string key) => DateTimeOffset.TryParse(Str(e,key),out var d) ? d : null;
    private async Task<JsonElement> Send(HttpMethod method,string path,object? body,CancellationToken ct)
    {
        using var req = new HttpRequestMessage(method,"https://sandbox-api.paddle.com/"+path);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer",options.Value.ApiKey);
        if(body != null) req.Content = JsonContent.Create(body);
        using var res = await client.SendAsync(req,ct); res.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync(ct));
        return doc.RootElement.GetProperty("data").Clone();
    }
    public Task<object?> PreviewAsync(string owner,string target,CancellationToken ct) => RunAsync(owner,target,null,ct);
    public Task<object?> ConfirmAsync(string owner,string target,DowngradeConfirmation approved,CancellationToken ct) =>
        RunAsync(owner,target,approved,ct);

    private async Task<object?> RunAsync(string owner,string target,DowngradeConfirmation? approved,CancellationToken ct)
    {
        if (!options.Value.Enabled || options.Value.Environment != "Sandbox" || string.IsNullOrWhiteSpace(options.Value.ApiKey) ||
            target is not ("starter" or "professional")) return null;
        var m = await repository.FindAsync(owner,target,ct);
        if (m == null || !Valid(m.Subscription,"sub") || !Valid(m.Customer,"ctm") ||
            !Valid(m.CurrentPrice,"pri") || !Valid(m.TargetPrice,"pri") || m.CurrentPrice == m.TargetPrice) return null;
        if (!SubscriptionDowngradePolicy.Fits(m.Resources))
            return approved == null ? new {previewOnly=true,currentPlan=m.CurrentPlan,targetPlan=target,canConfirm=false,resources=m.Resources,
                message="Current usage exceeds the target plan. Reduce usage or wait for monthly quotas to reset."} : null;

        var path = "subscriptions/" + m.Subscription;
        var s = await Send(HttpMethod.Get,path,null,ct);
        var billingCycle = Obj(s,"billing_cycle");
        if (Str(s,"id") != m.Subscription || Str(s,"customer_id") != m.Customer || Str(s,"status") != "active" ||
            Str(s,"collection_mode") != "automatic" || Str(s,"currency_code") != m.Currency ||
            Obj(s,"scheduled_change").ValueKind != JsonValueKind.Null ||
            Str(billingCycle,"interval") != "month" || Obj(billingCycle,"frequency").GetInt32() != 1 ||
            Date(Obj(s,"current_billing_period"),"ends_at") != m.PeriodEnd ||
            Date(s,"next_billed_at") != m.PeriodEnd || m.PeriodEnd <= DateTimeOffset.UtcNow.AddHours(1)) return null;
        var items = s.GetProperty("items");
        if(items.GetArrayLength()!=1 || items[0].GetProperty("quantity").GetInt32()!=1 ||
            Str(Obj(items[0],"price"),"id")!=m.CurrentPrice) return null;
        var targetItems = new[]{new {price_id=m.TargetPrice,quantity=1}};
        var preview = await Send(HttpMethod.Patch,path+"/preview",
            new {items=targetItems,proration_billing_mode=SubscriptionDowngradePolicy.BillingMode,on_payment_failure="prevent_change"},ct);
        // Do not accept an immediate transaction at all for the no-proration workflow.
        if (Obj(preview,"immediate_transaction").ValueKind != JsonValueKind.Null) return null;
        var next = Obj(Obj(Obj(preview,"next_transaction"),"details"),"totals");
        var amount = Str(next,"grand_total"); var currency = Str(next,"currency_code") ?? Str(preview,"currency_code");
        var nextDate = Date(preview,"next_billed_at") ?? Date(s,"next_billed_at");
        if (!long.TryParse(amount,NumberStyles.None,CultureInfo.InvariantCulture,out var minor) || minor < 0 ||
            currency != m.Currency || nextDate != m.PeriodEnd) return null;
        var canonicalAmount = minor.ToString(CultureInfo.InvariantCulture);
        if (approved == null)
            return new {previewOnly=true,currentPlan=m.CurrentPlan,targetPlan=target,canConfirm=true,resources=m.Resources,
                nextAmountMinor=canonicalAmount,currency,nextBilledAt=nextDate,immediateAmountMinor="0",
                billingMode=SubscriptionDowngradePolicy.BillingMode,accessEffective="after_verified_change"};
        if (!SubscriptionDowngradePolicy.ConfirmationMatches(approved,m.CurrentPlan,canonicalAmount,currency!,nextDate!.Value)) return null;
        // Recheck entitlement usage and reserve in a serializable transaction before contacting Paddle.
        var key = await repository.ReserveAsync(m,ct);
        var custom = new Dictionary<string,object?>();
        var old=Obj(s,"custom_data"); if(old.ValueKind==JsonValueKind.Object) foreach(var field in old.EnumerateObject()) custom[field.Name]=field.Value.Clone();
        custom["askpearls_upgrade_id"]=null; custom["askpearls_upgrade_price"]=null;
        custom["askpearls_downgrade_id"]=key; custom["askpearls_downgrade_price"]=m.TargetPrice;
        // Exactly one mutation, never automatically retried. Final plan change only through verified webhooks.
        await Send(HttpMethod.Patch,path,new {items=targetItems,proration_billing_mode=SubscriptionDowngradePolicy.BillingMode,
            on_payment_failure="prevent_change",custom_data=custom},ct);
        return new {status="pending_verification",targetPlan=target};
    }
}
