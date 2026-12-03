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
    public async Task<object?> PreviewAsync(string owner,string target,CancellationToken ct)
    {
        if (!options.Value.Enabled || options.Value.Environment != "Sandbox" || string.IsNullOrWhiteSpace(options.Value.ApiKey) || target is not ("professional" or "premium")) return null;
        var m = await repository.FindAsync(owner,target,ct);
        if(m == null || !Valid(m.Subscription,"sub") || !Valid(m.Customer,"ctm") || !Valid(m.CurrentPrice,"pri") || !Valid(m.TargetPrice,"pri") || m.CurrentPrice == m.TargetPrice) return null;
        var path = "subscriptions/"+m.Subscription;
        var s = await Send(HttpMethod.Get,path,null,ct);
        if(Str(s,"id") != m.Subscription || Str(s,"customer_id") != m.Customer || Str(s,"status") != "active" || Str(s,"collection_mode") != "automatic" || !s.TryGetProperty("scheduled_change",out var scheduled) || scheduled.ValueKind != JsonValueKind.Null) return null;
        var items = s.GetProperty("items");
        if(items.GetArrayLength()!=1 || items[0].GetProperty("quantity").GetInt32()!=1 || Str(items[0].GetProperty("price"),"id")!=m.CurrentPrice) return null;
        var preview = await Send(HttpMethod.Patch,path+"/preview",new {items=new[]{new {price_id=m.TargetPrice,quantity=1}},proration_billing_mode="prorated_immediately"},ct);
        // Only return billing amounts, not customer details or provider payloads.
        object? Totals(string name) => preview.TryGetProperty(name,out var t) && t.ValueKind == JsonValueKind.Object && t.TryGetProperty("details",out var d) && d.TryGetProperty("totals",out var totals) ? new {totalMinor=Str(totals,"total"),currency=Str(totals,"currency_code") ?? Str(preview,"currency_code")} : null;
        return new {targetPlan=target,immediate=Totals("immediate_transaction"),next=Totals("next_transaction"),previewOnly=true};
    }
}
