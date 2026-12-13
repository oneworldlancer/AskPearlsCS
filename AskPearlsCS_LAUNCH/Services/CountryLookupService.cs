using System.Net;
using System.Text.Json;
namespace AskPearlsCS_LAUNCH.Services;

public sealed class CountryLookupService(HttpClient http, IConfiguration config)
{
    public async Task<(string? Name, string? Code)> LookupAsync(IPAddress? ip, CancellationToken ct)
    {
        if (!config.GetValue<bool>("EarlyAccess:EnableCountryLookup") || ip is null || IPAddress.IsLoopback(ip)) return (null, null);
        var bytes = ip.GetAddressBytes();
        if (bytes.Length == 4 && (bytes[0] is 0 or 10 or 127 || bytes[0] >= 224 ||
            (bytes[0] == 192 && bytes[1] == 168) || (bytes[0] == 172 && bytes[1] >= 16 && bytes[1] <= 31) ||
            (bytes[0] == 169 && bytes[1] == 254) || (bytes[0] == 100 && bytes[1] >= 64 && bytes[1] <= 127))) return (null, null);
        if (bytes.Length == 16 && (ip.IsIPv6LinkLocal || ip.IsIPv6SiteLocal || ip.IsIPv6Multicast || (bytes[0] & 0xfe) == 0xfc || ip.Equals(IPAddress.IPv6Any))) return (null, null);
        try
        {
            using var response = await http.GetAsync("https://ipwho.is/" + Uri.EscapeDataString(ip.ToString()) + "?fields=success,country,country_code", ct);
            if (!response.IsSuccessStatusCode) return (null, null);
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            var root = json.RootElement;
            if (!root.TryGetProperty("success", out var success) || success.ValueKind != JsonValueKind.True) return (null, null);
            return (root.GetProperty("country").GetString(), root.GetProperty("country_code").GetString());
        }
        catch (Exception) when (!ct.IsCancellationRequested) { return (null, null); }
    }
}
