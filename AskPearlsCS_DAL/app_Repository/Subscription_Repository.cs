using System.Data;
using System.Globalization;
using AskPearlsCS_DAL.DBContext;
using AskPearlsCS_DAL.DBModels;
using AskPearlsCS_DOMAIN.app_ContractsManager;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace AskPearlsCS_DAL.app_Repository;

public sealed partial class Subscription_Repository : ISubscription_Repository
{
    private readonly DBContextModel _db;
    public Subscription_Repository(DBContextModel db) => _db = db;

    private IQueryable<AskpearlsPortalUserSubscriptionList> Rows(string owner) =>
        _db.AskpearlsPortalUserSubscriptionLists.Where(x =>
            x.OwnerUserTokenId == owner && x.IsActive != false && x.IsVisible != false);

    private Task<bool> UserExists(string owner, CancellationToken ct) =>
        _db.AskpearlsPortalUserLists.AsNoTracking().AnyAsync(x =>
            x.OwnerUserTokenId == owner && x.IsActive != false && x.IsVisible != false, ct);

    private static string Clean(string? value) =>
        string.IsNullOrWhiteSpace(value) || value.Trim() == "0" ? "" : value.Trim();

    private static DateTime? Date(string? value) =>
        DateTime.TryParse(value, CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var parsed)
            ? parsed : null;

    private static bool IsActivePlan(AskpearlsPortalUserSubscriptionList x, DateTime now) =>
        Clean(x.SubscriptionStatus).Equals("active", StringComparison.OrdinalIgnoreCase) &&
        (Date(x.SubscriptionCurrentPeriodEndUtc) is not { } end || end > now);

    public async Task<bool> EnsureFreeAsync(string owner, CancellationToken ct = default)
    {
        await using var tx = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        if (!await UserExists(owner, ct)) return false;
        await EnsureFreeWithinTransactionAsync(owner, ct);
        await tx.CommitAsync(ct);
        return true;
    }

    internal async Task EnsureFreeWithinTransactionAsync(string owner, CancellationToken ct)
    {
        if (_db.Database.CurrentTransaction is not { } transaction ||
            transaction.GetDbTransaction().IsolationLevel != IsolationLevel.Serializable)
            throw new InvalidOperationException("Free provisioning requires a serializable transaction.");
        if (!await UserExists(owner, ct))
            throw new InvalidOperationException("Account is not eligible for subscription provisioning.");
        // Preserve historical subscriptions. Provision only if none exists at all.
        if (!await _db.AskpearlsPortalUserSubscriptionLists.AsNoTracking()
            .AnyAsync(x => x.OwnerUserTokenId == owner, ct))
        {
            var now = DateTime.UtcNow;
            var row = new AskpearlsPortalUserSubscriptionList
            {
                RowViewTokenId = Guid.NewGuid(),
                RowDataTokenId = Guid.NewGuid().ToString("N"),
                OwnerUserTokenId = owner,
                OwnerMobileNumberTokenId = "0",
                OrganizationTokenId = "0",
                CompanyTokenId = "0",
                AccountType = "portal",
                SubscriptionTokenId = Guid.NewGuid().ToString("N"),
                SubscriptionCode = "free",
                SubscriptionType = "account",
                SubscriptionText = "Free AskPearls account (no payment)",
                SubscriptionPlan = "Free",
                SubscriptionStatus = "active",
                SubscriptionBillingInterval = "0",
                SubscriptionCancelAtPeriodEnd = "0",
                SubscriptionCurrentPeriodStartUtc = now.ToString("O"),
                SubscriptionCurrentPeriodEndUtc = "0",
                SubscriptionCreatedAtUtc = now.ToString("O"),
                SubscriptionUpdatedAtUtc = now.ToString("O"),
                SubscriptionStartDateTime = now,
                SubscriptionStartDateTimeCalendarValue = now,
                IsActive = true,
                IsVisible = true,
                ActiveStatus = "active",
                UploadDate = now
            };
            foreach (var property in typeof(AskpearlsPortalUserSubscriptionList).GetProperties())
            {
                if (property.PropertyType != typeof(string) || !property.CanWrite) continue;
                if (string.IsNullOrWhiteSpace((string?)property.GetValue(row))) property.SetValue(row, "0");
            }
            _db.AskpearlsPortalUserSubscriptionLists.Add(row);
            // Billing notices are essential in Notification_Service. Keep the
            // initial subscription notification in the provisioning transaction.
            await new Notification_Repository(_db).CreateAsync(new(
                owner, "SUBSCRIPTION_CREATED", "billing", "Free Subscription Activated",
                "Your free AskPearls subscription is active."), ct);
        }
    }

    public async Task<SubscriptionCurrentDto?> GetCurrentAsync(string owner, CancellationToken ct = default)
    {
        if (!await UserExists(owner, ct)) return null;
        var rows = await Rows(owner).AsNoTracking()
            .OrderByDescending(x => x.UsubscribeId).ToListAsync(ct);
        var now = DateTime.UtcNow;
        var effective = rows.FirstOrDefault(x => IsActivePlan(x, now));
        var latest = rows.FirstOrDefault();
        var plan = effective is null ? "Free" : Clean(effective.SubscriptionPlan);
        if (string.IsNullOrEmpty(plan)) plan = "Free";
        var catalog = await GetPlansAsync(ct);
        var selected = catalog.Single(x => string.Equals(x.Code, plan, StringComparison.OrdinalIgnoreCase));
        var limit = selected.WidgetLimit;
        var used = await _db.AskpearlsPortalUserWebsiteWidgetLists.AsNoTracking()
            .CountAsync(x => x.OwnerUserTokenId == owner && x.IsActive == true && x.IsVisible == true, ct);
        return new SubscriptionCurrentDto(
            plan,
            effective is not null ? "active" : latest is null ? "not-provisioned" : "inactive",
            used, limit, limit.HasValue ? Math.Max(0, limit.Value - used) : null,
            latest is not null, Clean(effective?.SubscriptionTokenId) is { Length: > 0 } token ? token : null,
            Date(effective?.SubscriptionCurrentPeriodStartUtc), Date(effective?.SubscriptionCurrentPeriodEndUtc),
            Clean(effective?.SubscriptionCancelAtPeriodEnd) is "1" or "true", false)
        { Resources = await GetResourceUsageAsync(owner, selected, used, now, ct) };
    }

    public async Task<IReadOnlyList<SubscriptionHistoryDto>> GetHistoryAsync(string owner, CancellationToken ct = default)
    {
        if (!await UserExists(owner, ct)) return Array.Empty<SubscriptionHistoryDto>();
        var rows = await Rows(owner).AsNoTracking()
            .OrderByDescending(x => x.UsubscribeId).Take(100).ToListAsync(ct);
        return rows.Select(x => new SubscriptionHistoryDto(
            Clean(x.SubscriptionTokenId), Clean(x.SubscriptionPlan), Clean(x.SubscriptionStatus),
            Date(x.SubscriptionCreatedAtUtc), Date(x.SubscriptionCurrentPeriodStartUtc),
            Date(x.SubscriptionCurrentPeriodEndUtc))).ToArray();
    }
}
