using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using AskPearlsCS_DAL.app_Repository;
using AskPearlsCS_DOMAIN.app_ContractsManager;
using Microsoft.Extensions.Options;
namespace AskPearlsCS_BLL.app_Service;
public sealed class SubscriptionUpgrade_Service(SubscriptionUpgrade_Repository repository, HttpClient client, IOptions<PaddleOptions> options)
{
    private static bool Valid(string? id,string prefix) => id != null && Regex.IsMatch(id,"^"+prefix+"_[a-zA-Z0-9]{1,64}$");
    private static string? Str(JsonElement e,string k) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(k,out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
    private async Task<JsonElement> Send(HttpMethod method,string path,object? body,CancellationToken ct)
    {
        using var req = new HttpRequestMessage(method,"https://sandbox-api.paddle.com/"+path);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer",options.Value.ApiKey);
        if(body != null) req.Content = JsonContent.Create(body);
        using var res = await client.SendAsync(req,ct); res.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync(ct));
        return doc.RootElement.GetProperty("data").Clone();
    }
    public Task<object?> PreviewAsync(string owner,string target,CancellationToken ct) => RunAsync(owner,target,null,null,ct);
    public Task<object?> ConfirmAsync(string owner,string target,string amount,string currency,CancellationToken ct) => RunAsync(owner,target,amount,currency,ct);
    private async Task<object?> RunAsync(string owner,string target,string? approved,string? currency,CancellationToken ct)
    {
        if (!options.Value.Enabled || options.Value.Environment != "Sandbox" || string.IsNullOrWhiteSpace(options.Value.ApiKey) || target is not ("professional" or "premium")) return null;
        var m = await repository.FindAsync(owner,target,ct);
        if(m == null || !Valid(m.Subscription,"sub") || !Valid(m.Customer,"ctm") || !Valid(m.CurrentPrice,"pri") || !Valid(m.TargetPrice,"pri") || m.CurrentPrice == m.TargetPrice) return null;
        var path = "subscriptions/"+m.Subscription;
        var s = await Send(HttpMethod.Get,path,null,ct);
        if(Str(s,"id") != m.Subscription || Str(s,"customer_id") != m.Customer || Str(s,"status") != "active" || Str(s,"collection_mode") != "automatic" || !s.TryGetProperty("scheduled_change",out var scheduled) || scheduled.ValueKind != JsonValueKind.Null) return null;
        var items = s.GetProperty("items");
        if(items.GetArrayLength()!=1 || items[0].GetProperty("quantity").GetInt32()!=1 || Str(items[0].GetProperty("price"),"id")!=m.CurrentPrice) return null;
        var preview = await Send(HttpMethod.Patch,path+"/preview",new {items=new[]{new {price_id=m.TargetPrice,quantity=1}},proration_billing_mode="prorated_immediately",on_payment_failure="prevent_change"},ct);
        // Return only allowlisted monetary fields. No customer/provider identifiers.
        JsonElement Obj(JsonElement e,string k) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(k,out var v) ? v : default;
        object? Totals(JsonElement d)
        {
            var t = Obj(d,"totals");
            if(t.ValueKind != JsonValueKind.Object) return null;
            return new {totalMinor=Str(t,"total"),subtotalMinor=Str(t,"subtotal"),taxMinor=Str(t,"tax"),creditMinor=Str(t,"credit"),balanceMinor=Str(t,"balance"),grandTotalMinor=Str(t,"grand_total"),currency=Str(t,"currency_code") ?? Str(preview,"currency_code")};
        }
        var summary=Obj(preview,"update_summary");
        var result=Obj(summary,"result");
        var credit=Obj(summary,"credit");
        var charge=Obj(summary,"charge");
        var immediate=Obj(preview,"immediate_transaction");
        var next=Obj(preview,"next_transaction");
        if(approved != null)
        {
            var totals=Obj(Obj(immediate,"details"),"totals");
            var balance=Str(totals,"balance"); var cur=Str(totals,"currency_code") ?? Str(preview,"currency_code");
            if(!long.TryParse(balance,out var due) || due<=0 || !long.TryParse(approved,out var cap) || cap<=0 || due>cap || cur!=currency || Str(result,"action")!="charge") return null;
            var key=await repository.ReserveAsync(owner,target,m,ct);
            var custom=new Dictionary<string,object?>();
            var old=Obj(s,"custom_data"); if(old.ValueKind==JsonValueKind.Object) foreach(var field in old.EnumerateObject()) custom[field.Name]=field.Value.Clone();
            custom["askpearls_downgrade_id"]=null; custom["askpearls_downgrade_price"]=null;
            custom["askpearls_upgrade_id"]=key; custom["askpearls_upgrade_price"]=m.TargetPrice;
            // Never retry this mutation automatically. Ambiguous failures leave the durable reservation pending.
            await Send(HttpMethod.Patch,path,new {items=new[]{new {price_id=m.TargetPrice,quantity=1}},proration_billing_mode="prorated_immediately",on_payment_failure="prevent_change",custom_data=custom},ct);
            return new {status="pending_verification",targetPlan=target};
        }
        return new {targetPlan=target,immediate=Totals(Obj(immediate,"details")),next=Totals(Obj(next,"details")),recurring=Totals(Obj(preview,"recurring_transaction_details")),nextBilledAt=Str(preview,"next_billed_at") ?? Str(s,"next_billed_at"),summary=new {action=Str(result,"action"),amountMinor=Str(result,"amount"),currency=Str(result,"currency_code"),creditMinor=Str(credit,"amount"),chargeMinor=Str(charge,"amount")},previewOnly=true};
    }
}

