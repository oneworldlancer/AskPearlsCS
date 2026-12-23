using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;

using AskPearlsCS_DAL.DBContext;
using AskPearlsCS_DAL.DBModels;
using System.Net.Http;
using AskPearlsCS_DOMAIN.app_ContractsManager;

using Microsoft.EntityFrameworkCore;

namespace AskPearlsCS_DAL.app_Repository;

public sealed class WidgetDomain_Repository(DBContextModel db, IHttpClientFactory clients) : IWidgetDomain_Repository
{
    private static WidgetOperationResult R(WidgetOperationOutcome outcome, object body) => new(outcome, body);
    private static string Token() => Guid.NewGuid().ToString("N");
    private static string? Host(string? input)
    {
        if (string.IsNullOrWhiteSpace(input)) return null;
        var s = input.Trim().TrimEnd('.');
        if (s.Contains('/') || s.Contains('\\') || s.Contains(':') || s.Contains('@') || s.Contains('?') || s.Contains('#') || s.Contains('*')) return null;
        try { s = new IdnMapping().GetAscii(s).ToLowerInvariant(); } catch { return null; }
        if (s.Length > 253 || !s.Contains('.') || s.EndsWith(".local") || s.EndsWith(".internal")) return null;
        var labels = s.Split('.');
        if (labels.Any(x => x.Length < 1 || x.Length > 63 || x[0] == '-' || x[^1] == '-' || x.Any(c => !(char.IsAsciiLetterOrDigit(c) || c == '-')))) return null;
        if (labels[^1].All(char.IsDigit)) return null;
        return s;
    }
    private Task<bool> Owns(string owner, string key) => db.AskpearlsPortalUserWebsiteWidgetLists.AsNoTracking().AnyAsync(w => w.OwnerUserTokenId == owner && w.WidgetPublicKey == key && w.IsActive == true && w.IsVisible == true);
    private IQueryable<AskpearlsPortalUserAccountDomainList> Domains(string owner) => db.AskpearlsPortalUserAccountDomainLists.Where(x => x.OwnerUserTokenId == owner && x.IsActive == true && x.IsVisible == true);
    private IQueryable<AskpearlsPortalUserWebsiteWidgetDomainMapList> Maps(string owner, string key) => db.AskpearlsPortalUserWebsiteWidgetDomainMapLists.Where(x => x.OwnerUserTokenId == owner && x.WidgetPublicKey == key && x.IsActive == true && x.IsVisible == true);

    // Public access is granted only to a currently published, active widget and
    // an active, visible, verified hostname assigned by that widget's owner.
    public async Task<bool> IsRuntimeDomainAllowedAsync(string publicKey, string host, CancellationToken ct = default)
    {
        var normalized = Host(host);
        if (normalized is null || string.IsNullOrWhiteSpace(publicKey)) return false;
        return await (from w in db.AskpearlsPortalUserWebsiteWidgetLists.AsNoTracking()
                      join m in db.AskpearlsPortalUserWebsiteWidgetDomainMapLists.AsNoTracking()
                          on new { w.OwnerUserTokenId, w.WidgetPublicKey } equals new { m.OwnerUserTokenId, m.WidgetPublicKey }
                      join d in db.AskpearlsPortalUserAccountDomainLists.AsNoTracking()
                          on new { m.OwnerUserTokenId, m.DomainTokenId } equals new { d.OwnerUserTokenId, d.DomainTokenId }
                      where w.WidgetPublicKey == publicKey &&
                            w.OwnerUserTokenId != null && w.OwnerUserTokenId != "" && w.OwnerUserTokenId != "0" &&
                            w.WidgetStatusCode == "published" && w.IsActive == true && w.IsVisible == true &&
                            m.IsActive == true && m.IsVisible == true &&
                            d.IsActive == true && d.IsVisible == true &&
                            d.VerificationStatus == "verified" && d.DomainNormalized == normalized
                      select d.DomainTokenId).AnyAsync(ct);
    }

    // Only the authenticated owner may read their existing published content
    // through the Portal's server-to-server API proxy, without a browser Origin.
    public Task<bool> IsRuntimeWidgetOwnerAsync(string publicKey, string owner, CancellationToken ct = default)
        => db.AskpearlsPortalUserWebsiteWidgetLists.AsNoTracking().AnyAsync(w =>
            w.WidgetPublicKey == publicKey && w.OwnerUserTokenId == owner &&
            w.IsActive == true && w.IsVisible == true && w.WidgetStatusCode == "published", ct);

    private async Task<DomainQuotaDto> Quota(string owner)
    {
        var entitlementRepository =
            new Subscription_Repository(db);

        var quota = await entitlementRepository
            .CheckEntitlementAsync(owner, "domains");

        return new DomainQuotaDto(
            quota.PlanCode,
            quota.Used,
            quota.Limit,
            quota.Remaining
        );
    }


    public async Task<WidgetOperationResult> GetDomainsAsync(string owner, string key)
    {
        if (!await Owns(owner, key)) return R(WidgetOperationOutcome.NotFound, new { success = false, message = "Widget not found." });
        var mapped = await (from m in Maps(owner, key) join d in Domains(owner) on m.DomainTokenId equals d.DomainTokenId orderby d.DomainNormalized select new DomainEntryDto(d.DomainNormalized!, d.DomainTokenId!, d.VerificationStatus ?? "pending", d.VerifiedAtUtc)).ToListAsync();
        var available = await Domains(owner).AsNoTracking()
            .Where(d => !Maps(owner, key).Any(m => m.DomainTokenId == d.DomainTokenId))
            .OrderBy(d => d.DomainNormalized)
            .Select(d => new DomainEntryDto(d.DomainNormalized!, d.DomainTokenId!, d.VerificationStatus ?? "pending", d.VerifiedAtUtc))
            .ToListAsync();
        return R(WidgetOperationOutcome.Ok, new { success = true, domains = mapped, availableDomains = available, quota = await Quota(owner) });
    }

    public async Task<WidgetOperationResult> AddDomainAsync(
    string owner,
    string key,
    string? value)
    {
        // ---------------------------------------------------------
        // 1. Validate account and widget identifiers
        // ---------------------------------------------------------

        if (string.IsNullOrWhiteSpace(owner) ||
            owner.Trim() == "0" ||
            string.IsNullOrWhiteSpace(key))
        {
            return R(
                WidgetOperationOutcome.Invalid,
                new
                {
                    success = false,
                    message = "A valid account and widget are required."
                });
        }

        // ---------------------------------------------------------
        // 2. Validate and normalize hostname
        // ---------------------------------------------------------

        var host = Host(value);

        if (host is null)
        {
            return R(
                WidgetOperationOutcome.Invalid,
                new
                {
                    success = false,
                    message = "Enter a valid hostname, without scheme, port, wildcard or path."
                });
        }

        // ---------------------------------------------------------
        // 3. Begin serializable transaction
        // ---------------------------------------------------------

        await using var tx =
            await db.Database.BeginTransactionAsync(
                System.Data.IsolationLevel.Serializable);

        // ---------------------------------------------------------
        // 4. Validate widget ownership
        // ---------------------------------------------------------

        if (!await Owns(owner, key))
        {
            return R(
                WidgetOperationOutcome.NotFound,
                new
                {
                    success = false,
                    message = "Widget not found."
                });
        }

        // ---------------------------------------------------------
        // 5. Find existing account-level domain
        // ---------------------------------------------------------

        var domain = await Domains(owner)
            .FirstOrDefaultAsync(d =>
                d.DomainNormalized == host);

        var isNewDomain = domain is null;

        // ---------------------------------------------------------
        // 6. Prevent duplicate widget-domain mapping
        // ---------------------------------------------------------

        if (domain is not null)
        {
            var already = await Maps(owner, key)
                .AnyAsync(m =>
                    m.DomainTokenId == domain.DomainTokenId);

            if (already)
            {
                return R(
                    WidgetOperationOutcome.Conflict,
                    new
                    {
                        success = false,
                        code = "DOMAIN_ALREADY_ASSIGNED",
                        message = "Domain already assigned to this widget."
                    });
            }
        }

        // ---------------------------------------------------------
        // 7. Load subscription domain entitlement
        // ---------------------------------------------------------

        var quota = await Quota(owner);

        // Only a new account-level domain consumes another quota.
        // Existing domains can be assigned to additional widgets.

        if (isNewDomain &&
            quota.Limit.HasValue &&
            quota.Used >= quota.Limit.Value)
        {
            return R(
                WidgetOperationOutcome.Conflict,
                new
                {
                    success = false,

                    code = "PLAN_DOMAIN_LIMIT_REACHED",

                    message = "Your subscription domain limit has been reached. Please upgrade your subscription to register additional domains.",

                    resource = "domains",

                    plan = quota.PlanCode,

                    used = quota.Used,

                    limit = quota.Limit,

                    remaining = quota.Remaining,

                    upgradeRequired = true
                });
        }

        // ---------------------------------------------------------
        // 8. Create account-level domain when required
        // ---------------------------------------------------------

        var now = DateTime.UtcNow;

        if (domain is null)
        {
            domain = new AskpearlsPortalUserAccountDomainList
            {
                RowViewTokenId = Guid.NewGuid(),
                RowDataTokenId = Token(),

                OwnerUserTokenId = owner,

                DomainTokenId = Token(),

                DomainNormalized = host,
                DomainText = host,

                DomainCode = "website",
                DomainType = "hostname",

                VerificationCode = "pending",
                VerificationType = "dns_txt",
                VerificationText = "Pending verification",
                VerificationStatus = "pending",

                AccountType = "personal",

                IsActive = true,
                IsVisible = true,

                ActiveStatus = "active",

                CreatedAtUtc = now
            };

            db.AskpearlsPortalUserAccountDomainLists
                .Add(domain);
        }

        // ---------------------------------------------------------
        // 9. Create widget-domain mapping
        // ---------------------------------------------------------

        var domainMap =
            new AskpearlsPortalUserWebsiteWidgetDomainMapList
            {
                RowViewTokenId = Guid.NewGuid(),
                RowDataTokenId = Token(),

                OwnerUserTokenId = owner,

                DomainTokenId = domain.DomainTokenId,

                WidgetDomainMapTokenId = Token(),

                WidgetPublicKey = key,

                AccountType = "personal",

                IsActive = true,
                IsVisible = true,

                ActiveStatus = "active",

                CreatedAtUtc = now
            };

        db.AskpearlsPortalUserWebsiteWidgetDomainMapLists
            .Add(domainMap);

        // ---------------------------------------------------------
        // 10. Save and commit transaction
        // ---------------------------------------------------------

        await db.SaveChangesAsync();

        await tx.CommitAsync();

        // ---------------------------------------------------------
        // 11. Calculate updated domain usage
        // ---------------------------------------------------------

        var updatedUsed = quota.Used + (isNewDomain ? 1L : 0L);

        long? updatedRemaining = quota.Limit.HasValue
            ? Math.Max(0L, quota.Limit.Value - updatedUsed)
            : null;

        // ---------------------------------------------------------
        // 12. Return successful response
        // ---------------------------------------------------------

        return R(
            WidgetOperationOutcome.Created,
            new
            {
                success = true,

                domain = host,

                domainTokenId = domain.DomainTokenId,

                verificationStatus = domain.VerificationStatus,

                isNewDomain,

                quota = new
                {
                    resource = "domains",

                    plan = quota.PlanCode,

                    used = updatedUsed,

                    limit = quota.Limit,

                    remaining = updatedRemaining,

                    isUnlimited = !quota.Limit.HasValue
                }
            });
    }

    // Both callers hold a serializable transaction while reading the impact.
    private async Task<DomainRemovalImpactDto> BuildRemovalImpact(string owner, string key,
        AskpearlsPortalUserAccountDomainList domain, AskpearlsPortalUserWebsiteWidgetDomainMapList map)
    {
        var assignments = await db.AskpearlsPortalUserWebsiteWidgetDomainMapLists.AsNoTracking()
            .Where(x => x.OwnerUserTokenId == owner && x.DomainTokenId == domain.DomainTokenId &&
                x.WidgetDomainMapTokenId != map.WidgetDomainMapTokenId && x.IsActive == true && x.IsVisible == true)
            .Select(x => new { x.WidgetPublicKey, x.WidgetDomainMapTokenId }).ToListAsync();
        var keys = assignments.Select(x => x.WidgetPublicKey).Distinct().ToArray();
        var widgets = await db.AskpearlsPortalUserWebsiteWidgetLists.AsNoTracking()
            .Where(x => x.OwnerUserTokenId == owner && (keys.Contains(x.WidgetPublicKey) || x.WidgetPublicKey == key))
            .Select(x => new { x.WidgetPublicKey, x.WidgetName }).ToListAsync();
        var others = keys.OrderBy(x => x, StringComparer.Ordinal).Select(k => new DomainRemovalWidgetDto(
            k ?? "", widgets.FirstOrDefault(w => w.WidgetPublicKey == k)?.WidgetName ?? "Unnamed widget")).ToArray();
        var name = widgets.FirstOrDefault(w => w.WidgetPublicKey == key)?.WidgetName ?? "Selected widget";
        var quota = await Quota(owner);
        var releases = assignments.Count == 0;
        var fingerprint = JsonSerializer.Serialize(new { owner, key, domain.DomainTokenId, domain.DomainNormalized,
            map.WidgetDomainMapTokenId, name, others, quota,
            assignments = assignments.OrderBy(x => x.WidgetDomainMapTokenId, StringComparer.Ordinal).ToArray() });
        var token = Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(fingerprint)));
        return new DomainRemovalImpactDto(domain.DomainNormalized!, name, others, releases, quota,
            releases ? Math.Max(0, quota.Used - 1) : quota.Used, token);
    }

    public Task<WidgetOperationResult> GetRemovalImpactAsync(string owner, string key, string? value) =>
        RemoveDomainCore(owner, key, value, null, true);

    public Task<WidgetOperationResult> DeleteDomainAsync(string owner, string key, string? value, string? confirmationToken = null) =>
        RemoveDomainCore(owner, key, value, confirmationToken, false);

    private async Task<WidgetOperationResult> RemoveDomainCore(string owner, string key, string? value,
        string? confirmationToken, bool preview)
    {
        var host = Host(value);
        if (host is null) return R(WidgetOperationOutcome.Invalid, new { success = false, message = "Invalid domain." });
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        if (!await Owns(owner, key)) return R(WidgetOperationOutcome.NotFound, new { success = false, message = "Widget not found." });
        var domain = await Domains(owner).FirstOrDefaultAsync(x => x.DomainNormalized == host);
        if (domain is null) return R(WidgetOperationOutcome.NotFound, new { success = false, message = "Domain not found." });
        var map = await Maps(owner, key).FirstOrDefaultAsync(x => x.DomainTokenId == domain.DomainTokenId);
        if (map is null) return R(WidgetOperationOutcome.NotFound, new { success = false, message = "Domain is not assigned to widget." });
        var impact = await BuildRemovalImpact(owner, key, domain, map);
        if (preview) { await tx.CommitAsync(); return R(WidgetOperationOutcome.Ok, new { success = true, impact }); }
        if (!string.Equals(confirmationToken, impact.ConfirmationToken, StringComparison.Ordinal))
            return R(WidgetOperationOutcome.Conflict, new { success = false, code = "DOMAIN_REMOVAL_CONFIRMATION_REQUIRED",
                message = "Confirm the current domain removal impact before continuing.", impact });
        map.IsActive = false; map.IsVisible = false;
        if (impact.ReleasesDomain) { domain.IsActive = false; domain.IsVisible = false; }
        await db.SaveChangesAsync();
        var quota = await Quota(owner);
        await tx.CommitAsync();
        return R(WidgetOperationOutcome.Ok, new { success = true, domain = host, releasedDomain = impact.ReleasesDomain, quota });
    }
    private async Task<AskpearlsPortalUserAccountDomainList?> Mapped(string owner, string key, string? value)
    {
        var host = Host(value); if (host is null || !await Owns(owner, key)) return null;
        return await (from d in Domains(owner) join m in Maps(owner, key) on d.DomainTokenId equals m.DomainTokenId where d.DomainNormalized == host select d).FirstOrDefaultAsync();
    }
    public async Task<WidgetOperationResult> BeginVerificationAsync(string owner, string key, string? value)
    {
        var domain = await Mapped(owner, key, value); if (domain is null) return R(WidgetOperationOutcome.NotFound, new { success = false, message = "Mapped domain not found." });
        var now = DateTime.UtcNow;
        var latest = await db.AskpearlsPortalUserAccountDomainVerificationLists.Where(x => x.OwnerUserTokenId == owner && x.DomainTokenId == domain.DomainTokenId && x.IsActive == true).OrderByDescending(x => x.UwebsiteWidgetDomainVerificationId).FirstOrDefaultAsync();
        if (latest is null || latest.ExpiresAtUtc <= now || latest.VerificationStatus == "verified")
        {
            var code = Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();
            latest = new AskpearlsPortalUserAccountDomainVerificationList { RowViewTokenId = Guid.NewGuid(), RowDataTokenId = Token(), OwnerUserTokenId = owner, DomainTokenId = domain.DomainTokenId, VerificationTokenId = Token(), MethodCode = "dns_txt", MethodType = "dns", MethodText = "DNS TXT", VerificationCode = code, VerificationType = "dns_txt", VerificationText = "askpearls-verify=" + code, VerificationStatus = "pending", RequestedAtUtc = now, ExpiresAtUtc = now.AddDays(7), AttemptCount = 0, IsActive = true, IsVisible = true, ActiveStatus = "active", AccountType = "personal" };
            db.AskpearlsPortalUserAccountDomainVerificationLists.Add(latest);
            domain.VerificationStatus = "pending"; domain.VerifiedAtUtc = null;
            await db.SaveChangesAsync();
        }
        return R(WidgetOperationOutcome.Ok, new { success = true, domain = domain.DomainNormalized, verificationStatus = domain.VerificationStatus, dns = new { type = "TXT", host = "_askpearls." + domain.DomainNormalized, value = latest.VerificationText }, expiresAtUtc = latest.ExpiresAtUtc });
    }
    public async Task<WidgetOperationResult> VerifyDomainAsync(string owner, string key, string? value)
    {
        var domain = await Mapped(owner, key, value); if (domain is null) return R(WidgetOperationOutcome.NotFound, new { success = false, message = "Mapped domain not found." });
        var now = DateTime.UtcNow;
        var challenge = await db.AskpearlsPortalUserAccountDomainVerificationLists.Where(x => x.OwnerUserTokenId == owner && x.DomainTokenId == domain.DomainTokenId && x.IsActive == true && x.VerificationStatus == "pending").OrderByDescending(x => x.UwebsiteWidgetDomainVerificationId).FirstOrDefaultAsync();
        if (challenge is null || challenge.ExpiresAtUtc <= now) return R(WidgetOperationOutcome.Conflict, new { success = false, message = "No active DNS verification challenge. Request a new one." });
        if (challenge.LastCheckedAtUtc is { } last && last > now.AddSeconds(-20)) return R(WidgetOperationOutcome.Conflict, new { success = false, message = "Wait 20 seconds before checking again." });
        challenge.LastCheckedAtUtc = now; challenge.AttemptCount = (challenge.AttemptCount ?? 0) + 1;
        bool found = false;
        try
        {
            var client = clients.CreateClient("AskPearlsDnsVerification");
            using var response = await client.GetAsync("https://cloudflare-dns.com/dns-query?name=" + Uri.EscapeDataString("_askpearls." + domain.DomainNormalized) + "&type=TXT", HttpCompletionOption.ResponseHeadersRead);
            response.EnsureSuccessStatusCode();
            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            if (doc.RootElement.TryGetProperty("Answer", out var answers) && answers.ValueKind == JsonValueKind.Array)
                foreach (var a in answers.EnumerateArray()) if (a.TryGetProperty("type", out var type) && type.GetInt32() == 16 && a.TryGetProperty("data", out var data))
                {
                    var txt = data.GetString()?.Replace("\\\"", "").Replace("\"", "").Replace(" ", "");
                    if (string.Equals(txt, challenge.VerificationText, StringComparison.Ordinal)) found = true;
                }
        }
        catch (HttpRequestException) { await db.SaveChangesAsync(); return R(WidgetOperationOutcome.Conflict, new { success = false, message = "DNS resolver unavailable. Try again later." }); }
        catch (JsonException) { await db.SaveChangesAsync(); return R(WidgetOperationOutcome.Conflict, new { success = false, message = "DNS response invalid. Try again later." }); }
        if (found) { domain.VerificationStatus = "verified"; domain.VerificationCode = "verified"; domain.VerifiedAtUtc = now; challenge.VerificationStatus = "verified"; challenge.VerifiedAtUtc = now; }
        else { challenge.LastFailureCode = "TXT_NOT_FOUND"; challenge.LastFailureMessage = "DNS TXT record not found or not propagated."; }
        await db.SaveChangesAsync();
        return R(found ? WidgetOperationOutcome.Ok : WidgetOperationOutcome.Conflict, new { success = found, domain = domain.DomainNormalized, verificationStatus = domain.VerificationStatus, message = found ? "Domain verified." : "DNS TXT record not found. Check DNS propagation." });
    }
}
