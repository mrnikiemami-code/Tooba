using System.Data;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Security;
using Tooba.Payment.Contracts.FinancialLifecycle;
using Tooba.Payment.Domain.Aggregates;
using Tooba.Payment.Domain.ValueObjects;
using Tooba.Persistence;

namespace Tooba.Payment.Infrastructure.Persistence;

/// <summary>Primary Payment transaction boundary. Persist the real aggregate and a unique reserved attempt
/// identity with the exact immutable payable vector, before acquiring the one-shot dispatch claim.
/// Does not infer a verified debit or no-debit from a timeout or missing row.</summary>
internal sealed class PaymentV2InitiationStore(PaymentDbContext db, ICurrentCommerceContext commerce,
    IDatabaseConnectionResolver database, ICurrentAuthenticatedUser user, IIdGenerator ids,
    int maximumPayloadBytes, int rowBudget)
{
    private bool Owns(Guid actor, bool independent = true) =>
        actor != Guid.Empty && user.IsAuthenticated && user.UserId == actor && commerce.Current is not null
        && System.Transactions.Transaction.Current is null && db.Database.IsNpgsql()
        && (!independent || db.Database.CurrentTransaction is null && !db.ChangeTracker.Entries().Any())
        && string.Equals(db.Database.GetConnectionString(), ToobaNpgsql.ResolveForContext(commerce, database),
            StringComparison.Ordinal);

    private static string Digest(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    private async Task<DateTimeOffset> NowAsync(CancellationToken token) =>
        await db.Database.SqlQuery<DateTimeOffset>($"""
            SELECT clock_timestamp() AS "Value" WHERE NOT pg_is_in_recovery()
            """).SingleOrDefaultAsync(token);

    internal async Task<PaymentV2InitiationRow?> ReadAsync(PaymentV2PayableMaterial material, CancellationToken token)
    {
        var encoded = Encode(material);
        if (encoded is null || !Owns(material.ActorUserId)) return null;
        var k = material.Lookup;
        var row = await db.V2Initiations.FromSqlInterpolated($"""
            SELECT * FROM payment.v2_initiations
            WHERE checkout_id={k.CheckoutId} AND operation_id={k.OperationId}
              AND actor_user_id={material.ActorUserId} AND store_id={material.StoreId}
              AND payment_method_id={k.PaymentMethodId}
              AND octet_length(payload)<={maximumPayloadBytes} AND NOT pg_is_in_recovery()
            """).AsNoTracking().SingleOrDefaultAsync(token);
        if (!Owns(material.ActorUserId) || row is null || row.Payload != encoded
            || row.PayloadFingerprint != Digest(encoded)
            || row.PaymentId == Guid.Empty || row.AttemptId == Guid.Empty) return null;
        return row;
    }

    internal async Task<PaymentV2InitiationRow?> PrepareAsync(PaymentV2PayableMaterial material,
        PaymentV2DispatchAuthority authority, CancellationToken token)
    {
        var encoded = Encode(material);
        if (encoded is null || !Owns(material.ActorUserId) || !AuthorityMatches(material, authority)
            || material.PayableMinor <= 0 || !TryProject(material, out var allocations)) return null;
        var previous = await ReadAsync(material, token);
        if (previous is not null) return previous;
        var context = commerce.Current;
        try
        {
            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
            await db.Database.ExecuteSqlRawAsync("SET LOCAL lock_timeout = '2s'", token);
            await db.Database.ExecuteSqlRawAsync("SET LOCAL statement_timeout = '5s'", token);
            var key = material.Lookup;
            var gate = $"payment-v2-checkout:{key.CheckoutId:N}";
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                SELECT pg_advisory_xact_lock(hashtextextended({gate}, 0))
                """, token);
            var now = await NowAsync(token);
            if (now == default || authority.ValidUntil <= now || !Owns(material.ActorUserId, false)
                || !ReferenceEquals(context, commerce.Current)
                || await db.V2Initiations.AnyAsync(x => x.CheckoutId == key.CheckoutId || x.OperationId == key.OperationId, token)
                || await db.Payments.AnyAsync(x => x.CheckoutId == key.CheckoutId, token)) return null;
            var methodCode = authority.ProviderCode == "webhook" ? "gateway" : authority.ProviderCode;
            if (!await db.Methods.AnyAsync(x => x.PaymentMethodId == key.PaymentMethodId
                && x.Code == methodCode && x.IsActive, token)) return null;
            var paymentId = ids.NewId();
            var attemptId = ids.NewId();
            var aggregate = CustomerPayment.Open(paymentId, key.CheckoutId, Amount(material.PayableMinor, material.CurrencyScale),
                material.Currency, authority.ProviderCode, $"promotion-v2:{key.OperationId:N}", allocations, now);
            db.Payments.Add(aggregate);
            db.Allocations.AddRange(aggregate.Allocations);
            db.V2Initiations.Add(new PaymentV2InitiationRow
            {
                OperationId = key.OperationId, CheckoutId = key.CheckoutId, PaymentId = paymentId, AttemptId = attemptId,
                PaymentMethodId = key.PaymentMethodId, ActorUserId = material.ActorUserId, StoreId = material.StoreId,
                ProviderCode = authority.ProviderCode, PolicyReference = authority.PolicyReference,
                Payload = encoded, PayloadFingerprint = Digest(encoded), State = PaymentV2InitiationState.Prepared, PreparedAt = now
            });
            await db.SaveChangesAsync(token);
            // The existing method-reference trigger is the arbiter; verify what it actually stored before commit.
            if (!await db.Payments.AnyAsync(x => x.PaymentId == paymentId
                && EF.Property<Guid>(x, "PaymentMethodId") == key.PaymentMethodId, token)
                || !Owns(material.ActorUserId, false) || !ReferenceEquals(context, commerce.Current)) return null;
            await tx.CommitAsync(token);
        }
        finally { db.ChangeTracker.Clear(); }
        return await ReadAsync(material, token);
    }

    /// <summary>Exactly one successful claim; an uncertain commit/response cannot dispatch. A later reader of
    /// DispatchClaimed MUST NOT claim again even when there is no attempt row yet.</summary>
    internal async Task<bool> ClaimAsync(PaymentV2PayableMaterial material, PaymentV2InitiationRow row,
        PaymentV2DispatchAuthority authority, CancellationToken token)
    {
        if (!Owns(material.ActorUserId) || !AuthorityMatches(material, authority) || row.ActorUserId != material.ActorUserId
            || row.PolicyReference != authority.PolicyReference || row.ProviderCode != authority.ProviderCode
            || row.State != PaymentV2InitiationState.Prepared || row.Payload != Encode(material)) return false;
        var count = await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE payment.v2_initiations v
            SET state=2, dispatch_claimed_at=clock_timestamp()
            WHERE v.operation_id={row.OperationId} AND v.checkout_id={row.CheckoutId}
                AND v.payment_id={row.PaymentId} AND v.attempt_id={row.AttemptId}
                AND v.actor_user_id={material.ActorUserId} AND v.store_id={material.StoreId}
                AND v.state=1 AND v.payload_fingerprint={row.PayloadFingerprint}
                AND NOT pg_is_in_recovery() AND clock_timestamp() < {authority.ValidUntil}
                AND EXISTS (SELECT 1 FROM payment.payments p WHERE p.payment_id=v.payment_id
                    AND p.checkout_id=v.checkout_id AND p.payment_method_id=v.payment_method_id
                    AND p.provider_code=v.provider_code AND p.status='Created')
                AND NOT EXISTS (SELECT 1 FROM payment.attempts a WHERE a.payment_id=v.payment_id)
            """, token);
        return count == 1 && Owns(material.ActorUserId);
    }

    /// <summary>Actual provider reference and real attempt inserted together, once. A crash before this
    /// commit leaves the original claim indeterminate; never manufacture a provider reference.</summary>
    internal async Task<PaymentV2InitiationRow?> RecordAsync(PaymentV2PayableMaterial material,
        PaymentV2InitiationRow original, string providerReference, string redirectUrl, DateTimeOffset expiresAt, CancellationToken token)
    {
        if (!Owns(material.ActorUserId) || string.IsNullOrWhiteSpace(providerReference) || providerReference.Length > 128
            || string.IsNullOrWhiteSpace(redirectUrl) || redirectUrl.Length > 4096 || expiresAt == default
            || original.Payload != Encode(material)) return null;
        try
        {
            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
            await db.Database.ExecuteSqlRawAsync("SET LOCAL lock_timeout = '2s'", token);
            var row = await db.V2Initiations.FromSqlInterpolated($"""
                SELECT * FROM payment.v2_initiations WHERE operation_id={original.OperationId}
                    AND payment_id={original.PaymentId} AND attempt_id={original.AttemptId}
                    AND state=2 AND payload_fingerprint={original.PayloadFingerprint}
                    AND NOT pg_is_in_recovery() FOR UPDATE
                """).SingleOrDefaultAsync(token);
            if (row is null || row.ProviderCode != original.ProviderCode || row.Payload != original.Payload) return null;
            var payment = await db.Payments.SingleOrDefaultAsync(x => x.PaymentId == row.PaymentId
                && x.CheckoutId == row.CheckoutId && x.Status == PaymentStatus.Created
                && EF.Property<Guid>(x, "PaymentMethodId") == row.PaymentMethodId, token);
            var now = await NowAsync(token);
            if (payment is null || now == default || payment.ProviderCode != row.ProviderCode
                || payment.Amount != Amount(material.PayableMinor, material.CurrencyScale)
                || payment.Currency != material.Currency
                || await db.Attempts.AnyAsync(x => x.PaymentId == row.PaymentId || x.AttemptId == row.AttemptId, token))
                return null;
            var attempt = payment.RecordInitiation(row.AttemptId, providerReference, now);
            db.Attempts.Add(attempt);
            row.State = PaymentV2InitiationState.ProviderRecorded;
            row.ProviderRequestReference = providerReference;
            row.ProviderRecordedAt = now;
            row.RedirectUrl = redirectUrl;
            row.RedirectExpiresAt = expiresAt;
            await db.SaveChangesAsync(token);
            if (!Owns(material.ActorUserId, false)) return null;
            await tx.CommitAsync(token);
        }
        finally { db.ChangeTracker.Clear(); }
        return await ReadAsync(material, token);
    }

    internal async Task<bool> IsPendingAsync(PaymentV2PayableMaterial material, PaymentV2InitiationRow row, CancellationToken token)
    {
        if (!Owns(material.ActorUserId)) return false;
        return await db.Payments.AsNoTracking().AnyAsync(x => x.PaymentId == row.PaymentId
            && x.CheckoutId == row.CheckoutId && x.Status == PaymentStatus.Pending
            && x.Amount == Amount(material.PayableMinor, material.CurrencyScale)
            && EF.Property<Guid>(x, "PaymentMethodId") == row.PaymentMethodId, token)
            && await db.Attempts.AsNoTracking().AnyAsync(x => x.PaymentId == row.PaymentId && x.AttemptId == row.AttemptId
                && x.Status == PaymentAttemptStatus.Initiated && x.ProviderRequestReference == row.ProviderRequestReference, token);
    }

    internal static bool AuthorityMatches(PaymentV2PayableMaterial material, PaymentV2DispatchAuthority? a) =>
        a is not null && a.Lookup == material.Lookup && a.ActorUserId == material.ActorUserId
        && a.StoreId == material.StoreId && a.ProviderCode is "webhook" or "manual"
        && !string.IsNullOrWhiteSpace(a.PolicyReference) && a.PolicyReference.Length <= 256;

    private string? Encode(PaymentV2PayableMaterial m)
    {
        if (m is null || m.Lookup is null || maximumPayloadBytes <= 0 || rowBudget <= 0 || m.ActorUserId == Guid.Empty
            || m.StoreId == Guid.Empty || m.Lookup.CheckoutId == Guid.Empty || m.Lookup.OperationId == Guid.Empty
            || m.Lookup.PaymentMethodId == Guid.Empty || string.IsNullOrWhiteSpace(m.Lookup.AcceptedSnapshotFingerprint)
            || m.CurrencyScale is < 0 or > 4 || string.IsNullOrWhiteSpace(m.Currency) || m.Currency.Length > 8
            || m.PayableMinor < 0 || m.Sellers is null || m.Sellers.Count is < 1 || m.Sellers.Count > rowBudget) return null;
        try
        {
            var sellers = new HashSet<Guid>();
            var slices = new HashSet<Guid>();
            long total = 0;
            foreach (var seller in m.Sellers)
            {
                if (seller.SellerOrderId == Guid.Empty || !sellers.Add(seller.SellerOrderId)
                    || seller.PayableMinor < 0 || seller.PaidMinor is not null || seller.Slices is null
                    || seller.Slices.Count is < 1 || seller.Slices.Count > rowBudget - slices.Count) return null;
                long subtotal = 0;
                foreach (var slice in seller.Slices)
                {
                    if (slice.AllocationId == Guid.Empty || !slices.Add(slice.AllocationId) || slice.PayableMinor < 0
                        || slice.PaidMinor is not null || slice.RefundBalance is not null
                        || (slice.OrderLineId.HasValue ? 1 : 0) + (slice.OrderShippingGroupId.HasValue ? 1 : 0)
                            + (slice.OtherChargeId.HasValue ? 1 : 0) != 1
                        || slice.OrderLineId == Guid.Empty || slice.OrderShippingGroupId == Guid.Empty
                        || slice.OtherChargeId == Guid.Empty || slice.TaxSliceId == Guid.Empty) return null;
                    subtotal = checked(subtotal + slice.PayableMinor);
                }
                if (subtotal != seller.PayableMinor) return null;
                total = checked(total + subtotal);
            }
            if (total != m.PayableMinor) return null;
            // All original ordered IDs, destinations and amounts are retained; do not hash a partial projection.
            var payload = JsonSerializer.Serialize(m);
            return Encoding.UTF8.GetByteCount(payload) <= maximumPayloadBytes ? payload : null;
        }
        catch (OverflowException) { return null; }
    }

    private bool TryProject(PaymentV2PayableMaterial m,
        out IReadOnlyList<(PaymentAllocationTargetKind, Guid, decimal, Guid)> allocations)
    {
        var result = new List<(PaymentAllocationTargetKind, Guid, decimal, Guid)>();
        allocations = result;
        // The current legacy aggregate has only seller merchandise and store shipping destinations.
        // Other charge ownership and a wholly zero seller require explicit policy; never invent a bucket.
        var seenGroups = new HashSet<Guid>();
        foreach (var seller in m.Sellers)
        {
            if (seller.Slices.Any(x => x.OtherChargeId.HasValue)) return false;
            var merchandise = seller.Slices.Where(x => x.OrderLineId.HasValue).Sum(x => x.PayableMinor);
            if (merchandise <= 0) return false;
            result.Add((PaymentAllocationTargetKind.SellerOrder, seller.SellerOrderId, Amount(merchandise, m.CurrencyScale), ids.NewId()));
            foreach (var group in seller.Slices.Where(x => x.OrderShippingGroupId.HasValue).GroupBy(x => x.OrderShippingGroupId!.Value))
            {
                if (!seenGroups.Add(group.Key)) return false;
                var shipping = group.Sum(x => x.PayableMinor);
                if (shipping > 0) result.Add((PaymentAllocationTargetKind.StoreShippingGroup, group.Key, Amount(shipping, m.CurrencyScale), ids.NewId()));
            }
        }
        return result.Sum(x => x.Item3) == Amount(m.PayableMinor, m.CurrencyScale);
    }

    internal static decimal Amount(long minor, int scale)
    {
        decimal factor = 1;
        for (var i = 0; i < scale; i++) factor *= 10;
        return minor / factor;
    }
}
