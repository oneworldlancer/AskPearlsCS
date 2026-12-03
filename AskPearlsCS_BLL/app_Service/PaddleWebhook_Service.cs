using System.Net.Http.Headers;
using System.Text.Json;
using AskPearlsCS_DAL.app_Repository;
using AskPearlsCS_DOMAIN.app_ContractsManager;
using Microsoft.Extensions.Options;
namespace AskPearlsCS_BLL.app_Service;
public sealed class PaddleWebhook_Service(IPaddleWebhook_Repository repository, HttpClient client, IOptions<PaddleOptions> options)
{
    private static string? Str(JsonElement e,string key)=>e.ValueKind==JsonValueKind.Object&&e.TryGetProperty(key,out var v)&&v.ValueKind==JsonValueKind.String?v.GetString():null;
    private static JsonElement Obj(JsonElement e,string key)=>e.ValueKind==JsonValueKind.Object&&e.TryGetProperty(key,out var v)?v:default;
    private static DateTimeOffset? Date(JsonElement e,string key)=>DateTimeOffset.TryParse(Str(e,key),out var d)?d:null;
    private static bool Valid(string? id,string prefix)=>id!=null&&id.StartsWith(prefix,StringComparison.Ordinal)&&id.Length<=80&&id.All(c=>char.IsAsciiLetterOrDigit(c)||c=='_');
    private async Task<JsonDocument> Get(string path,CancellationToken ct)
    {
        using var req=new HttpRequestMessage(HttpMethod.Get,"https://sandbox-api.paddle.com/"+path);
        req.Headers.Authorization=new AuthenticationHeaderValue("Bearer",options.Value.ApiKey);
        using var res=await client.SendAsync(req,ct);res.EnsureSuccessStatusCode();return JsonDocument.Parse(await res.Content.ReadAsStringAsync(ct));
    }
    public async Task<bool> ProcessOneAsync(CancellationToken ct)
    {
        if(options.Value.Environment!="Sandbox"||string.IsNullOrWhiteSpace(options.Value.ApiKey))return false;
        var work=await repository.ClaimAsync(ct);if(work==null)return false;
        try
        {
            using var evt=JsonDocument.Parse(work.Payload);
            if(Str(evt.RootElement,"event_id")?.StartsWith("ntfsimevt_",StringComparison.Ordinal)==true){await repository.CompleteAsync(work,null,null,ct);return true;}
            var type=Str(evt.RootElement,"event_type")??"";var data=Obj(evt.RootElement,"data");
            var id=type.StartsWith("subscription.",StringComparison.Ordinal)?Str(data,"id"):null;
            PaddlePaidTransaction? payment=null;
            if(type=="transaction.completed")
            {
                var tid=Str(data,"id");if(!Valid(tid,"txn_"))throw new InvalidOperationException();
                using var transaction=await Get("transactions/"+tid,ct);var t=transaction.RootElement.GetProperty("data");
                if(Str(t,"status")!="completed"||Str(t,"id")!=tid)throw new InvalidOperationException();
                var custom=Obj(t,"custom_data");var origin=Str(t,"origin");
                var upgrade=origin=="subscription_update";var checkout=Str(custom,upgrade?"askpearls_upgrade_id":"askpearls_checkout_id");
                if(checkout==null||(!upgrade&&(origin=="subscription_recurring"||origin=="subscription_charge"))){await repository.CompleteAsync(work,null,null,ct);return true;}
                if(!Guid.TryParse(checkout,out var key))throw new InvalidOperationException();
                var lines=t.GetProperty("items");JsonElement item;
                if(upgrade)
                {
                    var totals=Obj(Obj(t,"details"),"totals");
                    if(!long.TryParse(Str(totals,"grand_total"),out var paidTotal)||paidTotal<=0)throw new InvalidOperationException("Positive completed upgrade payment required.");
                    var target=Str(custom,"askpearls_upgrade_price");if(!Valid(target,"pri_"))throw new InvalidOperationException();
                    var matches=lines.EnumerateArray().Where(x=>Str(Obj(x,"price"),"id")==target).ToArray();if(matches.Length!=1)throw new InvalidOperationException();item=matches[0];
                }
                else {if(lines.GetArrayLength()!=1)throw new InvalidOperationException();item=lines[0];}
                if(item.GetProperty("quantity").GetInt32()!=1)throw new InvalidOperationException();
                var price=Obj(item,"price");var unit=Obj(price,"unit_price");id=Str(t,"subscription_id")??throw new InvalidOperationException();
                payment=new(tid!,key.ToString("D"),Str(t,"customer_id")??throw new InvalidOperationException(),id,Str(price,"id")??throw new InvalidOperationException(),Str(t,"currency_code")??throw new InvalidOperationException(),long.Parse(Str(unit,"amount")??throw new InvalidOperationException(),System.Globalization.CultureInfo.InvariantCulture));
            }
            if(id==null){await repository.CompleteAsync(work,null,null,ct);return true;}
            if(!Valid(id,"sub_"))throw new InvalidOperationException();
            using var doc=await Get("subscriptions/"+id,ct);var s=doc.RootElement.GetProperty("data");
            var items=s.GetProperty("items");if(items.GetArrayLength()!=1||items[0].GetProperty("quantity").GetInt32()!=1)throw new InvalidOperationException();
            var period=Obj(s,"current_billing_period");var scheduled=Obj(s,"scheduled_change");
            var snapshot=new PaddleSubscriptionSnapshot(id,Str(s,"customer_id")??throw new InvalidOperationException(),Str(s,"status")??throw new InvalidOperationException(),Str(Obj(items[0],"price"),"id")??throw new InvalidOperationException(),Str(Obj(s,"custom_data"),"askpearls_checkout_id"),Date(period,"starts_at"),Date(period,"ends_at"),Date(s,"next_billed_at"),Str(scheduled,"action"),Date(scheduled,"effective_at"),Date(s,"updated_at")??throw new InvalidOperationException(),s.GetRawText());
            await repository.CompleteAsync(work,snapshot,payment,ct);
        }
        catch(OperationCanceledException) when(ct.IsCancellationRequested){throw;}
        catch{await repository.FailAsync(work,ct);}
        return true;
    }
}
