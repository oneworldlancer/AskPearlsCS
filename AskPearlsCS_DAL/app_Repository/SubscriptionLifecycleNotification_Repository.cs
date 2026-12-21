using System.Data;
using AskPearlsCS_DAL.DBContext;
using AskPearlsCS_DAL.DBModels;
using AskPearlsCS_DOMAIN.app_ContractsManager;
using Microsoft.EntityFrameworkCore;

namespace AskPearlsCS_DAL.app_Repository;
public sealed class SubscriptionLifecycleNotification_Repository(DBContextModel db)
{
    private IQueryable<AskpearlsPortalUserSubscriptionBillingProviderList> Providers =>
        db.Set<AskpearlsPortalUserSubscriptionBillingProviderList>().Where(x =>
            x.AccountType == "portal" && x.PaymentProviderCode == "paddle" &&
            x.PaymentEnvironment == "Sandbox");

    public async Task<IReadOnlyList<SubscriptionExpiryCandidate>> GetDueAsync(long afterId, int take,
        DateTimeOffset now, CancellationToken ct)
    {
        var until = now.Add(SubscriptionLifecycleNotificationPolicy.ReminderWindow);
        return await Providers.AsNoTracking().Where(x =>
            x.UsubscriptionBillingProviderId > afterId && x.IsActive == true && x.IsVisible == true &&
            x.BillingProviderSubscriptionStatusCode == "active" && x.CancelAtPeriodEnd == true &&
            x.ScheduledChangeAction == "cancel" && x.ScheduledChangeUtc > now &&
            x.ScheduledChangeUtc <= until && x.ScheduledChangeUtc == x.CurrentPeriodEndUtc &&
            x.OwnerUserTokenId != null && x.OwnerUserTokenId != "" && x.OwnerUserTokenId != "0" &&
            x.SubscriptionTokenId != null && x.SubscriptionTokenId != "" && x.SubscriptionTokenId != "0" &&
            x.ProviderSubscriptionTokenId != null && x.ProviderCustomerTokenId != null &&
            x.LastEventUtc != null && x.LastEventTokenId != null && x.LastEventTokenId != "0")
            .OrderBy(x => x.UsubscriptionBillingProviderId).Take(Math.Clamp(take, 1, 50))
            .Select(x => new SubscriptionExpiryCandidate(x.UsubscriptionBillingProviderId,
                x.OwnerUserTokenId!, x.SubscriptionTokenId!, x.ProviderSubscriptionTokenId!,
                x.ProviderCustomerTokenId!, x.ScheduledChangeUtc!.Value)).ToListAsync(ct);
    }

    private Task<bool> ExistsAsync(SubscriptionExpiryCandidate candidate, string key, CancellationToken ct) =>
        db.Set<AskpearlsPortalUserNotificationList>().AsNoTracking().AnyAsync(x =>
            x.OwnerUserTokenId == candidate.Owner && x.NotificationCode == SubscriptionLifecycleNotificationPolicy.ExpiringSoon &&
            x.NotificationValue == key, ct);

    public Task<bool> AlreadyNotifiedAsync(SubscriptionExpiryCandidate candidate, CancellationToken ct) =>
        ExistsAsync(candidate, SubscriptionLifecycleNotificationPolicy.ReminderKey(candidate.ProviderSubscription, candidate.End), ct);

    // Called only after a fresh verified provider read. Recheck the local mapping and
    // schedule in the same serializable transaction as deduplication + insertion.
    public async Task<bool> CreateReminderAsync(SubscriptionExpiryCandidate candidate, CancellationToken ct)
    {
        db.ChangeTracker.Clear();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var now = DateTimeOffset.UtcNow;
        var row = await Providers.AsNoTracking().SingleOrDefaultAsync(x =>
            x.UsubscriptionBillingProviderId == candidate.Id && x.OwnerUserTokenId == candidate.Owner &&
            x.SubscriptionTokenId == candidate.LocalSubscription &&
            x.ProviderSubscriptionTokenId == candidate.ProviderSubscription &&
            x.ProviderCustomerTokenId == candidate.Customer && x.IsActive == true && x.IsVisible == true &&
            x.CancelAtPeriodEnd == true && x.LastEventUtc != null && x.LastEventTokenId != null &&
            x.LastEventTokenId != "0", ct);
        if (row == null || row.ScheduledChangeUtc != candidate.End ||
            !SubscriptionLifecycleNotificationPolicy.ReminderDue(row.BillingProviderSubscriptionStatusCode,
                row.ScheduledChangeAction, row.ScheduledChangeUtc, row.CurrentPeriodEndUtc, now)) return false;
        if (await Providers.AnyAsync(x => x.UsubscriptionBillingProviderId != candidate.Id &&
            (x.ProviderSubscriptionTokenId == candidate.ProviderSubscription ||
             (x.ProviderCustomerTokenId == candidate.Customer && x.OwnerUserTokenId != candidate.Owner)), ct)) return false;
        if (!await db.AskpearlsPortalUserLists.AsNoTracking().AnyAsync(x =>
            x.OwnerUserTokenId == candidate.Owner && x.IsActive != false && x.IsVisible != false, ct)) return false;
        if (!await db.AskpearlsPortalUserSubscriptionLists.AsNoTracking().AnyAsync(x =>
            x.AccountType == "portal" && x.OwnerUserTokenId == candidate.Owner &&
            x.SubscriptionTokenId == candidate.LocalSubscription && x.SubscriptionStatus == "active" &&
            x.SubscriptionCode != "free" && x.SubscriptionCode != "0" &&
            x.SubscriptionCode != null && x.IsActive != false && x.IsVisible != false, ct)) return false;

        var key = SubscriptionLifecycleNotificationPolicy.ReminderKey(candidate.ProviderSubscription, candidate.End);
        if (await ExistsAsync(candidate, key, ct)) return false;
        await new Notification_Repository(db).CreateAsync(new(candidate.Owner,
            SubscriptionLifecycleNotificationPolicy.ExpiringSoon, "billing", "Subscription Expiring Soon",
            "Your AskPearls subscription is scheduled to end on " +
            SubscriptionLifecycleNotificationPolicy.FormatUtc(candidate.End) +
            ". Review your subscription settings if you wish to continue.", Value: key), ct);
        await tx.CommitAsync(ct);
        return true;
    }
}
