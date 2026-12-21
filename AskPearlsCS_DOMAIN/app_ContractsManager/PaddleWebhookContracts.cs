namespace AskPearlsCS_DOMAIN.app_ContractsManager;
public sealed record PaddleWebhookWork(long Id, int Attempt, string Payload);
public sealed record PaddleSubscriptionSnapshot(string Id, string Customer, string Status, string Price, string? Checkout, DateTimeOffset? Start, DateTimeOffset? End, DateTimeOffset? Next, string? ScheduledAction, DateTimeOffset? ScheduledAt, DateTimeOffset Updated, string Payload, DateTimeOffset? CanceledAt = null, string? DowngradeId = null, string? DowngradePrice = null, string? BillingInterval = null, int? BillingFrequency = null, string? Currency = null, string? CollectionMode = null);

public sealed record PaddlePaidTransaction(string Id, string Checkout, string Customer, string Subscription, string Price, string Currency, long UnitAmount);


// Notification-only facts, confirmed by a server-side Sandbox API read.
public enum PaddleBillingNoticeKind { Renewal, SubscriptionCharge, PaymentFailed, RefundApproved }
public sealed record PaddleBillingNotice(PaddleBillingNoticeKind Kind, string Transaction,
    string Customer, string? Subscription, string SourceId, bool PositivePayment = false);
