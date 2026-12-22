using System.Data;
using System.Security.Cryptography;
using System.Text;
using AskPearlsCS_DAL.DBContext;
using AskPearlsCS_DAL.DBModels;
using AskPearlsCS_DOMAIN.app_ContractsManager;
using Microsoft.EntityFrameworkCore;
namespace AskPearlsCS_DAL.app_Repository;
public sealed class PaddleWebhook_Repository(DBContextModel db) : IPaddleWebhook_Repository
{
    private IQueryable<AskpearlsPortalUserSubscriptionBillingWebhookEventList> Events => db.Set<AskpearlsPortalUserSubscriptionBillingWebhookEventList>().Where(x => x.PaymentProviderCode == "paddle" && x.WebhookEventEnvironment == "Sandbox" && x.AccountType == "portal" && x.IsActive == true);
    public async Task<PaddleWebhookWork?> ClaimAsync(CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var now = DateTime.UtcNow;
        var row = await Events.Where(x => x.ProcessingStatusCode == "pending" || (x.ProcessingStatusCode == "retry" && x.NextRetryUtc <= now) || (x.ProcessingStatusCode == "processing" && x.ProcessingLeaseUntilUtc <= now)).OrderBy(x => x.UsubscriptionBillingWebhookEventId).FirstOrDefaultAsync(ct);
        if (row == null) return null;
        var attempt = (row.ProcessingAttempts ?? 0) + 1;
        row.ProcessingAttempts = attempt;
        row.ProcessingStatusCode = attempt > 5 ? "failed" : "processing";
        row.ProcessingStartedUtc = now; row.LastAttemptUtc = now; row.ProcessingLeaseUntilUtc = now.AddMinutes(2);
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return attempt > 5 ? null : new(row.UsubscriptionBillingWebhookEventId, attempt, row.WebhookEventPayload ?? "");
    }
    private Task<AskpearlsPortalUserSubscriptionBillingWebhookEventList?> Lease(PaddleWebhookWork work, CancellationToken ct) => Events.SingleOrDefaultAsync(x => x.UsubscriptionBillingWebhookEventId == work.Id && x.ProcessingAttempts == work.Attempt && x.ProcessingStatusCode == "processing" && x.ProcessingLeaseUntilUtc > DateTime.UtcNow, ct);
    public async Task CompleteAsync(PaddleWebhookWork work, PaddleSubscriptionSnapshot? s, PaddlePaidTransaction? payment, CancellationToken ct)
    {
        db.ChangeTracker.Clear();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var e = await Lease(work, ct); if (e == null) return;
        var notices = new List<NotificationCreateRequest>();
        if (s != null)
        {
            var upgrade = payment != null ? await db.Set<AskpearlsPortalUserSubscriptionBillingCheckoutList>().SingleOrDefaultAsync(x=>x.AccountType=="portal" && x.PaymentProviderCode=="paddle" && x.PaymentEnvironment=="Sandbox" && x.BillingCheckoutTokenId==payment.Checkout && (x.BillingCheckoutStatusCode=="upgrade_pending" || x.BillingCheckoutStatusCode=="upgrade_completed"),ct) : null;
            if (payment != null && upgrade == null)
            {
                var c0 = await db.Set<AskpearlsPortalUserSubscriptionBillingCheckoutList>().SingleAsync(x => x.AccountType == "portal" && x.PaymentProviderCode == "paddle" && x.PaymentEnvironment == "Sandbox" && x.BillingCheckoutTokenId == payment.Checkout, ct);
                if (c0.ProviderTransactionTokenId != payment.Id || c0.ProviderPriceId != payment.Price || c0.CurrencyCode != payment.Currency || c0.ExpectedAmountMinor != payment.UnitAmount || s.Id != payment.Subscription || s.Customer != payment.Customer || s.Price != payment.Price || s.Checkout != payment.Checkout) throw new InvalidOperationException("Payment mapping mismatch.");
                if (c0.BillingCheckoutStatusCode != "pending" && c0.BillingCheckoutStatusCode != "completed") throw new InvalidOperationException("Checkout not attached.");
                if (c0.BillingCheckoutStatusCode == "pending")
                    notices.Add(new(c0.OwnerUserTokenId!, "PAYMENT_COMPLETED", "billing",
                        "Payment Transaction Completed", "Paddle confirmed your AskPearls checkout transaction was completed."));
                c0.ProviderCustomerTokenId = payment.Customer; c0.ProviderSubscriptionTokenId = payment.Subscription; c0.BillingCheckoutStatusCode = "completed"; c0.CompletedUtc = DateTime.UtcNow; c0.UpdatedDate = DateTime.UtcNow;
                await db.SaveChangesAsync(ct);
                e.ProviderTransactionTokenId = payment.Id;
            }
            var providers = db.Set<AskpearlsPortalUserSubscriptionBillingProviderList>();
            var p = await providers.SingleOrDefaultAsync(x => x.AccountType == "portal" && x.PaymentProviderCode == "paddle" && x.PaymentEnvironment == "Sandbox" && x.ProviderSubscriptionTokenId == s.Id, ct);
            if (p == null || p.LastEventTokenId == null || p.LastEventTokenId == "0" || p.LastEventUtc == null || p.LastEventUtc <= s.Updated)
            {
                var checkouts = db.Set<AskpearlsPortalUserSubscriptionBillingCheckoutList>();
                var c = p == null ? await checkouts.SingleOrDefaultAsync(x => x.PaymentProviderCode == "paddle" && x.PaymentEnvironment == "Sandbox" && x.AccountType == "portal" && x.BillingCheckoutTokenId == s.Checkout && x.ProviderPriceId == s.Price && x.ProviderSubscriptionTokenId == s.Id && x.BillingCheckoutStatusCode == "completed", ct) : null;
                if (p == null && (c == null || string.IsNullOrWhiteSpace(c.OwnerUserTokenId) || c.OwnerUserTokenId == "0" || c.ProviderCustomerTokenId != s.Customer)) throw new InvalidOperationException("Verified checkout mapping required.");
                if (p != null && p.ProviderCustomerTokenId != s.Customer) throw new InvalidOperationException("Customer mismatch.");
                // Evaluate the prior verified schedule BEFORE overwriting it with the new snapshot.
                var periodExpired = SubscriptionLifecycleNotificationPolicy.EndConfirmed(
                    p?.BillingProviderSubscriptionStatusCode, p?.ScheduledChangeAction,
                    p?.ScheduledChangeUtc, p?.CurrentPeriodEndUtc, s.Status, s.CanceledAt, DateTimeOffset.UtcNow);
                var upgraded = false;
                var downgraded = false;
                var created = p == null;
                if (p != null && p.SubscriptionPlanBillingProviderPriceTokenId != s.Price)
                {
                    // Downgrades are a separate no-proration workflow; never weaken the paid-upgrade checks.
                    if (payment == null && Guid.TryParse(s.DowngradeId, out var downgradeKey) && s.DowngradePrice == s.Price)
                    {
                        var reservation = await checkouts.SingleOrDefaultAsync(x =>
                            x.AccountType == "portal" && x.PaymentProviderCode == "paddle" && x.PaymentEnvironment == "Sandbox" &&
                            x.BillingCheckoutTokenId == downgradeKey.ToString("D") &&
                            x.BillingCheckoutStatusCode == SubscriptionDowngradePolicy.Pending,ct);
                        if (reservation == null || reservation.OwnerUserTokenId != p.OwnerUserTokenId ||
                            reservation.SubscriptionTokenId != p.SubscriptionTokenId ||
                            reservation.ProviderSubscriptionTokenId != s.Id || reservation.ProviderCustomerTokenId != s.Customer ||
                            reservation.ProviderPriceId != s.Price || reservation.CurrencyCode != p.CurrencyCode ||
                            reservation.CurrencyCode != s.Currency || reservation.BillingPeriodCode != "month" ||
                            p.BillingPeriodCode != "month" || s.BillingInterval != "month" || s.BillingFrequency != 1 ||
                            s.CollectionMode != "automatic" || s.Status != "active" || s.ScheduledAction != null ||
                            s.End == null || s.End != p.CurrentPeriodEndUtc || s.Start != p.CurrentPeriodStartUtc ||
                            s.Next != p.CurrentPeriodEndUtc || s.End <= DateTimeOffset.UtcNow ||
                            reservation.CreatedUtc == null || s.Updated.UtcDateTime < reservation.CreatedUtc.Value.AddMinutes(-1))
                            throw new InvalidOperationException("Verified downgrade reservation required.");
                        var plans = db.Set<AskpearlsPortalApplicationSubscriptionPlanList>();
                        var fromPlan = await plans.SingleAsync(x => x.AccountType == "portal" && x.SubscriptionPlanTokenId == p.SubscriptionPlanTokenId,ct);
                        var toPlan = await plans.SingleAsync(x => x.AccountType == "portal" && x.SubscriptionPlanTokenId == reservation.SubscriptionPlanTokenId && x.IsActive == true && x.IsVisible == true,ct);
                        var targetPrice = await db.Set<AskpearlsPortalApplicationSubscriptionPlanPriceList>().SingleAsync(x =>
                            x.AccountType == "portal" && x.SubscriptionPlanBillingPaymentCode == "paddle" && x.SubscriptionPlanBillingPaymentEnvironment == "Sandbox" &&
                            x.SubscriptionPlanBillingProviderPriceTokenId == s.Price && x.SubscriptionPlanTokenId == reservation.SubscriptionPlanTokenId &&
                            x.SubscriptionPlanProviderTokenId == reservation.SubscriptionPlanProviderTokenId && x.SubscriptionPlanPriceTokenId == reservation.SubscriptionPlanPriceTokenId &&
                            x.SubscriptionPlanBillingProviderProductTokenId == reservation.ProviderProductId && x.SubscriptionPlanBillingIntervalCode == "month" &&
                            x.SubscriptionPlanBillingIntervalFrequency == 1 && x.CurrencyCode == reservation.CurrencyCode && x.SubscriptionPlanPriceAmountMinor == reservation.ExpectedAmountMinor &&
                            x.IsActive == true && x.IsVisible == true,ct);
                        if (fromPlan.SubscriptionPlanMonthlyPriceUsd is not decimal fromAmount ||
                            toPlan.SubscriptionPlanMonthlyPriceUsd is not decimal toAmount ||
                            !SubscriptionDowngradePolicy.IsDowngrade(fromPlan.SubscriptionPlanCode,toPlan.SubscriptionPlanCode,fromAmount,toAmount) ||
                            targetPrice.SubscriptionPlanPriceAmountMinor is not long targetMinor || targetMinor/100m != toAmount)
                            throw new InvalidOperationException("Downgrade target mapping changed.");
                        var previous = await db.Set<AskpearlsPortalUserSubscriptionList>().SingleAsync(x =>
                            x.AccountType == "portal" && x.OwnerUserTokenId == p.OwnerUserTokenId && x.SubscriptionTokenId == p.SubscriptionTokenId &&
                            x.SubscriptionStatus == "active",ct);
                        // Reflect verified provider state even if usage rose during the external request.
                        // Preserve all widgets/data and all historical subscription rows.
                        previous.SubscriptionStatus = "superseded"; previous.ActiveStatus = "superseded";
                        previous.SubscriptionCurrentPeriodEndUtc = s.Updated.UtcDateTime.ToString("O");
                        previous.SubscriptionUpdatedAtUtc = DateTime.UtcNow.ToString("O");
                        p.SubscriptionTokenId = Guid.NewGuid().ToString("N");
                        p.SubscriptionPlanTokenId = reservation.SubscriptionPlanTokenId;
                        p.SubscriptionPlanProviderTokenId = reservation.SubscriptionPlanProviderTokenId;
                        p.SubscriptionPlanBillingProviderPriceTokenId = s.Price;
                        p.SubscriptionPlanBillingProviderProductTokenId = reservation.ProviderProductId;
                        reservation.SubscriptionTokenId = p.SubscriptionTokenId;
                        reservation.BillingCheckoutStatusCode = SubscriptionDowngradePolicy.Completed;
                        reservation.CompletedUtc = DateTime.UtcNow; reservation.UpdatedDate = DateTime.UtcNow;
                        downgraded = true;
                    }
                    else
                    {
                    if(upgrade == null || payment == null || upgrade.BillingCheckoutStatusCode!="upgrade_pending" || upgrade.OwnerUserTokenId!=p.OwnerUserTokenId || upgrade.ProviderSubscriptionTokenId!=s.Id || upgrade.ProviderCustomerTokenId!=s.Customer || upgrade.ProviderPriceId!=s.Price || payment.Price!=s.Price || payment.Subscription!=s.Id || payment.Customer!=s.Customer || payment.Currency!=upgrade.CurrencyCode || payment.UnitAmount!=upgrade.ExpectedAmountMinor || s.Status!="active") throw new InvalidOperationException("Verified upgrade payment required.");
                    upgraded = true;
                    notices.Add(new(p.OwnerUserTokenId!, "PAYMENT_COMPLETED", "billing",
                        "Upgrade Payment Completed", "Your AskPearls subscription upgrade payment was completed successfully."));
                    var previous=await db.Set<AskpearlsPortalUserSubscriptionList>().SingleAsync(x=>x.AccountType=="portal" && x.OwnerUserTokenId==p.OwnerUserTokenId && x.SubscriptionTokenId==p.SubscriptionTokenId,ct);
                    previous.SubscriptionStatus="superseded"; previous.ActiveStatus="superseded"; previous.SubscriptionCurrentPeriodEndUtc=s.Updated.UtcDateTime.ToString("O"); previous.SubscriptionUpdatedAtUtc=DateTime.UtcNow.ToString("O");
                    p.SubscriptionTokenId=Guid.NewGuid().ToString("N"); p.SubscriptionPlanTokenId=upgrade.SubscriptionPlanTokenId; p.SubscriptionPlanProviderTokenId=upgrade.SubscriptionPlanProviderTokenId; p.SubscriptionPlanBillingProviderPriceTokenId=s.Price; p.SubscriptionPlanBillingProviderProductTokenId=upgrade.ProviderProductId;
                    upgrade.SubscriptionTokenId=p.SubscriptionTokenId; upgrade.ProviderTransactionTokenId=payment.Id; upgrade.BillingCheckoutStatusCode="upgrade_completed"; upgrade.CompletedUtc=DateTime.UtcNow; upgrade.UpdatedDate=DateTime.UtcNow; e.ProviderTransactionTokenId=payment.Id;
                    }
                }
                if (p == null)
                {
                    p = new() { RowViewTokenId = Guid.NewGuid(), AccountType = "portal", OwnerUserTokenId = c!.OwnerUserTokenId, SubscriptionTokenId = Guid.NewGuid().ToString("N"), SubscriptionPlanTokenId = c.SubscriptionPlanTokenId, SubscriptionPlanProviderTokenId = c.SubscriptionPlanProviderTokenId, PaymentProviderCode = "paddle", PaymentEnvironment = "Sandbox", ProviderSubscriptionTokenId = s.Id, ProviderCustomerTokenId = s.Customer, SubscriptionPlanBillingProviderPriceTokenId = s.Price, SubscriptionPlanBillingProviderProductTokenId = c.ProviderProductId, CurrencyCode = c.CurrencyCode, BillingPeriodCode = c.BillingPeriodCode, CreatedUtc = DateTime.UtcNow, IsActive = true, IsVisible = true };
                    providers.Add(p); c.SubscriptionTokenId = p.SubscriptionTokenId;
                }
                // A terminal provider snapshot may omit the current billing period.
                // Retain verified historical period fields, but record the actual cancellation timestamp.
                if (s.Status == "canceled" && (s.CanceledAt == null || s.CanceledAt > DateTimeOffset.UtcNow))
                    throw new InvalidOperationException("Verified cancellation timestamp required.");
                if (s.Status == "canceled") p.CanceledUtc = s.CanceledAt;
                p.BillingProviderSubscriptionStatusCode = s.Status;
                p.CurrentPeriodStartUtc = s.Status == "canceled" ? s.Start ?? p.CurrentPeriodStartUtc : s.Start;
                p.CurrentPeriodEndUtc = s.Status == "canceled" ? s.End ?? p.CurrentPeriodEndUtc : s.End; p.NextBilledUtc = s.Next; p.ScheduledChangeAction = s.ScheduledAction; p.ScheduledChangeUtc = s.ScheduledAt; p.CancelAtPeriodEnd = s.ScheduledAction == "cancel"; p.LastEventTokenId = e.ProviderEventTokenId; p.LastEventUtc = s.Updated; p.ProviderPayload = s.Payload; p.UpdatedUtc = DateTime.UtcNow;
                var plan = await db.Set<AskpearlsPortalApplicationSubscriptionPlanList>().SingleAsync(x => x.AccountType == "portal" && x.SubscriptionPlanTokenId == p.SubscriptionPlanTokenId && x.IsActive == true && x.IsVisible == true, ct);
                var local = await db.Set<AskpearlsPortalUserSubscriptionList>().SingleOrDefaultAsync(x => x.AccountType == "portal" && x.OwnerUserTokenId == p.OwnerUserTokenId && x.SubscriptionTokenId == p.SubscriptionTokenId, ct);
                var previousStatus = local?.SubscriptionStatus;
                var previousPlan = local?.SubscriptionCode;
                var previousCancellation = local?.SubscriptionCancelAtPeriodEnd;
                if (local == null)
                {
                    local = new() { RowViewTokenId = Guid.NewGuid(), RowDataTokenId = Guid.NewGuid().ToString("N"), AccountType = "portal", OwnerUserTokenId = p.OwnerUserTokenId, SubscriptionTokenId = p.SubscriptionTokenId, SubscriptionType = "account", SubscriptionCreatedAtUtc = DateTime.UtcNow.ToString("O"), IsActive = true, IsVisible = true, UploadDate = DateTime.UtcNow };
                    db.Set<AskpearlsPortalUserSubscriptionList>().Add(local);
                }
                local.SubscriptionCode = plan.SubscriptionPlanCode; local.SubscriptionPlan = plan.SubscriptionPlanName;
                local.SubscriptionStatus =
     s.Status == "active" && s.End > DateTimeOffset.UtcNow
         ? "active"
         : s.Status == "active"
             ? "inactive"
             : s.Status;

                // Keep both subscription status fields synchronized.
                local.ActiveStatus = local.SubscriptionStatus;
                // Phase 03B.1: close replaced Free subscriptions.
                // Keep historical rows visible; do not cancel another paid subscription.
                if (local.SubscriptionStatus == "active" &&
                    !string.IsNullOrWhiteSpace(plan.SubscriptionPlanCode) &&
                    plan.SubscriptionPlanCode != "0" &&
                    !string.Equals(plan.SubscriptionPlanCode, "free", StringComparison.OrdinalIgnoreCase) &&
                    s.Start.HasValue && s.Start.Value <= DateTimeOffset.UtcNow)
                {
                    var previousFree = await db.Set<AskpearlsPortalUserSubscriptionList>()
                        .Where(x => x.AccountType == "portal" &&
                            x.OwnerUserTokenId == p.OwnerUserTokenId &&
                            x.SubscriptionTokenId != p.SubscriptionTokenId &&
                            x.SubscriptionCode == "free" &&
                            x.SubscriptionStatus == "active" &&
                            x.IsActive != false && x.IsVisible != false)
                        .ToListAsync(ct);
                    foreach (var free in previousFree)
                    {
                        free.SubscriptionStatus = "superseded";
                        free.ActiveStatus = "superseded";
                        free.SubscriptionCurrentPeriodEndUtc = s.Start.Value.UtcDateTime.ToString("O");
                        free.SubscriptionUpdatedAtUtc = DateTime.UtcNow.ToString("O");
                    }
                }

                local.SubscriptionCurrentPeriodStartUtc = p.CurrentPeriodStartUtc?.UtcDateTime.ToString("O") ?? "0";
                local.SubscriptionCurrentPeriodEndUtc = (s.Status == "canceled" ? s.CanceledAt : s.End)?.UtcDateTime.ToString("O") ?? "0";
                local.SubscriptionBillingInterval = p.BillingPeriodCode; local.SubscriptionCancelAtPeriodEnd = s.ScheduledAction == "cancel" ? "1" : "0"; local.SubscriptionUpdatedAtUtc = DateTime.UtcNow.ToString("O");
                // Compare authoritative state, not webhook event names. Repeated
                // provider snapshots must not create duplicate account alerts.
                if (created || upgraded || downgraded || previousStatus != local.SubscriptionStatus ||
                    previousPlan != local.SubscriptionCode ||
                    (previousCancellation is "1" or "true") != (local.SubscriptionCancelAtPeriodEnd == "1"))
                {
                    var cancelled = local.SubscriptionStatus == "canceled" || local.SubscriptionStatus == "cancelled";
                    var activated = local.SubscriptionStatus == "active" && previousStatus != "active";
                    var cancellationScheduled = local.SubscriptionStatus == "active" && local.SubscriptionCancelAtPeriodEnd == "1" && previousCancellation is not ("1" or "true");
                    var cancellationRemoved = local.SubscriptionStatus == "active" && local.SubscriptionCancelAtPeriodEnd == "0" && previousCancellation is ("1" or "true");
                    var code = downgraded ? "SUBSCRIPTION_DOWNGRADED" : upgraded ? "SUBSCRIPTION_UPGRADED" : periodExpired ? SubscriptionLifecycleNotificationPolicy.Expired : cancelled ? "SUBSCRIPTION_CANCELLED" :
                        created ? "SUBSCRIPTION_CREATED" : activated ? "SUBSCRIPTION_ACTIVATED" : "SUBSCRIPTION_UPDATED";
                    var title = cancellationScheduled ? "Subscription Cancellation Scheduled" : cancellationRemoved ? "Subscription Reactivated" : downgraded ? "Subscription Downgraded" : upgraded ? "Subscription Upgraded" : periodExpired ? "Subscription Expired" : cancelled ? "Subscription Cancelled" :
                        activated ? "Subscription Activated" : created ? "Subscription Created" : "Subscription Updated";
                    var message = cancellationRemoved ? $"Your AskPearls subscription ({plan.SubscriptionPlanName}) will renew normally. The scheduled cancellation was removed." : downgraded ? $"Your AskPearls subscription has changed to {plan.SubscriptionPlanName}. Its resource limits now apply. No immediate proration was requested." : periodExpired ? $"The scheduled billing period for your AskPearls subscription ({plan.SubscriptionPlanName}) has ended." : $"Your AskPearls subscription ({plan.SubscriptionPlanName}) is {local.SubscriptionStatus}."
                        + (local.SubscriptionCancelAtPeriodEnd == "1" ? " Cancellation is scheduled for the end of the billing period." : "");
                    notices.Add(new(p.OwnerUserTokenId!, code, "billing", title, message));
                }
                // Only authoritative terminal cancellation, not a scheduled change or local clock, provisions Free.
                if (s.Status == "canceled" && !string.Equals(plan.SubscriptionPlanCode, "free", StringComparison.OrdinalIgnoreCase) &&
                    await ActivateFreeAfterCancellationAsync(p, local, s.CanceledAt!.Value, ct))
                    notices.Add(new(p.OwnerUserTokenId!, "SUBSCRIPTION_ACTIVATED", "billing",
                        "Free Subscription Activated", "Your paid subscription has ended. Your AskPearls Free plan is active. Existing data is retained; Free plan allowances apply."));
                if (local.SubscriptionStatus == "past_due" && previousStatus != "past_due")
                    notices.Add(new(p.OwnerUserTokenId!, "PAYMENT_METHOD_REQUIRED", "billing",
                        "Payment Attention Required", "Your AskPearls subscription is past due. Please review your payment settings."));
                e.OwnerUserTokenId = p.OwnerUserTokenId; e.ProviderSubscriptionTokenId = s.Id; e.ProviderCustomerTokenId = s.Customer;
            }
        }
        e.ProcessingStatusCode = s == null ? "ignored" : "processed"; e.ProcessedUtc = DateTime.UtcNow;
        // Billing notifications are essential and are persisted in the same
        // transaction as the verified checkout/subscription and webhook lease.
        // If the transaction rolls back, its notifications roll back too.
        var notifications = new Notification_Repository(db);
        foreach (var notice in notices)
        {
            if (string.IsNullOrWhiteSpace(notice.RecipientOwnerUserTokenId) || notice.RecipientOwnerUserTokenId == "0")
                throw new InvalidOperationException("Verified billing notification owner is required.");
            await notifications.CreateAsync(notice, ct);
        }
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
    }
    // Called inside CompleteAsync's serializable transaction. The canceled local row
    // may not yet be saved; explicitly exclude it from the other-entitlements check.
    private async Task<bool> ActivateFreeAfterCancellationAsync(
        AskpearlsPortalUserSubscriptionBillingProviderList provider,
        AskpearlsPortalUserSubscriptionList canceled, DateTimeOffset canceledAt, CancellationToken ct)
    {
        var owner = provider.OwnerUserTokenId;
        if (string.IsNullOrWhiteSpace(owner) || owner == "0" ||
            !await db.AskpearlsPortalUserLists.AnyAsync(x => x.OwnerUserTokenId == owner &&
                x.IsActive != false && x.IsVisible != false, ct)) return false;
        // Do not provision Free over another paid subscription, including paused/past-due
        // or a conflicting provider mapping from a different environment.
        if (await db.Set<AskpearlsPortalUserSubscriptionBillingProviderList>().AnyAsync(x =>
            x.AccountType == "portal" && x.OwnerUserTokenId == owner &&
            x.UsubscriptionBillingProviderId != provider.UsubscriptionBillingProviderId &&
            x.BillingProviderSubscriptionStatusCode != "canceled", ct)) return false;
        var subscriptions = db.Set<AskpearlsPortalUserSubscriptionList>();
        if (await subscriptions.AnyAsync(x => x.AccountType == "portal" && x.OwnerUserTokenId == owner &&
            x.SubscriptionTokenId != canceled.SubscriptionTokenId && x.IsActive != false && x.IsVisible != false &&
            x.SubscriptionStatus == "active", ct)) return false;
        // Use the same catalog validation as normal plan provisioning.
        var freePlan = (await new Subscription_Repository(db).GetPlansAsync(ct))
            .Single(x => string.Equals(x.Code, "free", StringComparison.OrdinalIgnoreCase));
        if (freePlan.MonthlyPriceUsd != 0m) throw new InvalidOperationException("Invalid Free plan.");
        var now = DateTime.UtcNow;
        var start = canceledAt.UtcDateTime;
        var row = new AskpearlsPortalUserSubscriptionList
        {
            RowViewTokenId = Guid.NewGuid(), RowDataTokenId = Guid.NewGuid().ToString("N"),
            AccountType = "portal", OwnerUserTokenId = owner,
            OwnerMobileNumberTokenId = "0", OrganizationTokenId = "0", CompanyTokenId = "0",
            SubscriptionTokenId = Guid.NewGuid().ToString("N"), SubscriptionCode = "free",
            SubscriptionType = "account", SubscriptionText = "Free AskPearls account (paid subscription ended)",
            SubscriptionPlan = freePlan.Name, SubscriptionStatus = "active", ActiveStatus = "active",
            SubscriptionBillingInterval = "0", SubscriptionCancelAtPeriodEnd = "0",
            SubscriptionCurrentPeriodStartUtc = start.ToString("O"), SubscriptionCurrentPeriodEndUtc = "0",
            SubscriptionCreatedAtUtc = now.ToString("O"), SubscriptionUpdatedAtUtc = now.ToString("O"),
            SubscriptionStartDateTime = start, SubscriptionStartDateTimeCalendarValue = start,
            IsActive = true, IsVisible = true, UploadDate = now
        };
        foreach (var property in typeof(AskpearlsPortalUserSubscriptionList).GetProperties())
            if (property.PropertyType == typeof(string) && property.CanWrite &&
                string.IsNullOrWhiteSpace((string?)property.GetValue(row))) property.SetValue(row, "0");
        subscriptions.Add(row);
        return true;
    }

    public async Task FailAsync(PaddleWebhookWork work, CancellationToken ct)
    {
        db.ChangeTracker.Clear(); await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var e = await Lease(work, ct); if (e == null) return;
        e.ProcessingStatusCode = work.Attempt >= 5 ? "failed" : "retry";
        e.NextRetryUtc = DateTime.UtcNow.AddSeconds(new[]{30,120,300,900,900}[Math.Clamp(work.Attempt-1,0,4)]);
        e.LastErrorCode = "processing_error"; e.LastErrorMessage = "See restricted application logs or reconcile provider mapping.";
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
    }

    // Separate from checkout/entitlement reconciliation. Only verified facts reach this method.
    public async Task CompleteBillingNoticeAsync(PaddleWebhookWork work, PaddleBillingNotice? notice, CancellationToken ct)
    {
        db.ChangeTracker.Clear();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable,ct);
        var e = await Lease(work,ct); if (e == null) return;
        if (notice != null)
        {
            var providers = db.Set<AskpearlsPortalUserSubscriptionBillingProviderList>();
            var checkouts = db.Set<AskpearlsPortalUserSubscriptionBillingCheckoutList>();
            var p = notice.Subscription == null ? null : await providers.SingleOrDefaultAsync(x =>
                x.AccountType == "portal" && x.PaymentProviderCode == "paddle" &&
                x.PaymentEnvironment == "Sandbox" && x.ProviderSubscriptionTokenId == notice.Subscription,ct);
            var c = await checkouts.SingleOrDefaultAsync(x =>
                x.AccountType == "portal" && x.PaymentProviderCode == "paddle" &&
                x.PaymentEnvironment == "Sandbox" && x.ProviderTransactionTokenId == notice.Transaction,ct);
            if (p != null && p.ProviderCustomerTokenId != notice.Customer)
                throw new InvalidOperationException("Billing customer mismatch.");
            if (c != null && (!string.IsNullOrWhiteSpace(c.ProviderCustomerTokenId) &&
                c.ProviderCustomerTokenId != "0" && c.ProviderCustomerTokenId != notice.Customer ||
                !string.IsNullOrWhiteSpace(c.ProviderSubscriptionTokenId) &&
                c.ProviderSubscriptionTokenId != "0" && c.ProviderSubscriptionTokenId != notice.Subscription ||
                p != null && c.OwnerUserTokenId != p.OwnerUserTokenId))
                throw new InvalidOperationException("Billing checkout mapping mismatch.");
            // Renewal/charge require a verified subscription. Checkout-only mapping is
            // sufficient for a failed attached checkout or refund of a completed checkout.
            var owner = p?.OwnerUserTokenId;
            if (p == null && c != null &&
                ((notice.Kind == PaddleBillingNoticeKind.PaymentFailed && c.BillingCheckoutStatusCode == "pending") ||
                 (notice.Kind == PaddleBillingNoticeKind.RefundApproved && c.BillingCheckoutStatusCode is "completed" or "upgrade_completed")))
                owner = c.OwnerUserTokenId;
            if (string.IsNullOrWhiteSpace(owner) || owner == "0")
                throw new InvalidOperationException("Verified billing owner mapping required.");
            if (notice.Kind == PaddleBillingNoticeKind.Renewal)
                await CreateBillingNoticeOnce(owner,"SUBSCRIPTION_RENEWED","Subscription Renewed",
                    "Paddle confirmed completion of your AskPearls subscription renewal.",notice.SourceId,ct);
            if ((notice.Kind is PaddleBillingNoticeKind.Renewal or PaddleBillingNoticeKind.SubscriptionCharge) && notice.PositivePayment)
                await CreateBillingNoticeOnce(owner,"PAYMENT_COMPLETED","Payment Successful",
                    "Paddle confirmed completion of your AskPearls subscription payment.",notice.SourceId,ct);
            if (notice.Kind == PaddleBillingNoticeKind.PaymentFailed)
                await CreateBillingNoticeOnce(owner,"PAYMENT_FAILED","Payment Failed",
                    "A payment attempt for your AskPearls account was unsuccessful. Please review your payment settings.",notice.Transaction,ct);
            if (notice.Kind == PaddleBillingNoticeKind.RefundApproved)
                await CreateBillingNoticeOnce(owner,"PAYMENT_REFUNDED","Refund Approved",
                    "Paddle approved a refund for an AskPearls payment. Please review your payment details.",notice.SourceId,ct);
            e.OwnerUserTokenId = owner; e.ProviderTransactionTokenId = notice.Transaction;
            e.ProviderSubscriptionTokenId = notice.Subscription; e.ProviderCustomerTokenId = notice.Customer;
        }
        e.ProcessingStatusCode = notice == null ? "ignored" : "processed";
        e.ProcessedUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
    }

    private async Task CreateBillingNoticeOnce(string owner,string code,string title,string message,string sourceId,CancellationToken ct)
    {
        // Reuse NotificationValue with a non-widget opaque 35-character key.
        // Serializable caller transaction makes the existence check + insert atomic.
        var key = "bn_" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("paddle:Sandbox:"+code+":"+sourceId)))[..32].ToLowerInvariant();
        if (await db.Set<AskpearlsPortalUserNotificationList>().AnyAsync(x =>
            x.OwnerUserTokenId == owner && x.NotificationCode == code && x.NotificationValue == key,ct)) return;
        await new Notification_Repository(db).CreateAsync(new(owner,code,"billing",title,message,Value:key),ct);
    }

}
