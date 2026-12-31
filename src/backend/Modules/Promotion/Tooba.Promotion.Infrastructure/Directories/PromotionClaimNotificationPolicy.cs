using Tooba.Promotion.Contracts.Checkout.V2;

namespace Tooba.Promotion.Infrastructure.Directories;

internal enum PromotionNotificationDecision { Invalid, Duplicate, ReadPrimary, RetryPrimary, AlreadyObserved, RecordPrimary }

// Receiver-side deterministic policy. Order's real consumer persists EventId and the monotone
// observed version in its own durable inbox/transaction (S14-11/S15). A notification is never
// an economic authority and never authorizes reserve, restore, refund or consumption.
internal static class PromotionClaimNotificationPolicy
{
    internal static PromotionNotificationDecision BeforeRead(Guid eventId, long eventVersion, Guid? lastEventId, long lastVersion)
    {
        if (eventId == Guid.Empty || eventVersion is not (1 or 2) || lastVersion is < 0 or > 2
            || (lastVersion == 0) != !lastEventId.HasValue || lastEventId == Guid.Empty)
            return PromotionNotificationDecision.Invalid;
        // A duplicate is skipped only if the receiver already durably recorded that exact
        // EventId/version; older/out-of-order/distinct messages reread primary.
        return lastEventId == eventId && lastVersion == eventVersion
            ? PromotionNotificationDecision.Duplicate : PromotionNotificationDecision.ReadPrimary;
    }

    internal static PromotionNotificationDecision AfterRead(Guid claimId, Guid checkoutId, long eventVersion,
        long lastVersion, PromotionClaimSnapshot? authoritative)
    {
        if (claimId == Guid.Empty || checkoutId == Guid.Empty || eventVersion is not (1 or 2) || lastVersion is < 0 or > 2)
            return PromotionNotificationDecision.Invalid;
        if (authoritative is null || authoritative.ClaimId != claimId || authoritative.CheckoutId != checkoutId
            || authoritative.Version < eventVersion || authoritative.Version < lastVersion)
            return PromotionNotificationDecision.RetryPrimary;
        if (authoritative.Version == 1 && authoritative.Status != PromotionClaimStatus.Reserved
            || authoritative.Version == 2 && authoritative.Status is not (PromotionClaimStatus.Consumed or PromotionClaimStatus.Released or PromotionClaimStatus.Expired)
            || authoritative.Version is not (1 or 2)) return PromotionNotificationDecision.RetryPrimary;
        return authoritative.Version == lastVersion ? PromotionNotificationDecision.AlreadyObserved : PromotionNotificationDecision.RecordPrimary;
    }
}
