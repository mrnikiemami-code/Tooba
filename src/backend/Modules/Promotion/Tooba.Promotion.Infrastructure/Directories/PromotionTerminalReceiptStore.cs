using System.Data;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Security;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Checkout.V2;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Infrastructure.Persistence;
using Tooba.StoreContext.Contracts.Current;

namespace Tooba.Promotion.Infrastructure.Directories;

// Transport-independent immutable command. Expire is internal and has a deterministic operation ID.
internal sealed record PromotionTerminalCommand(PromotionClaimOperation Operation, Guid OperationId, Guid ClaimId,
    Guid CheckoutId, Guid OrderIntentId, long ExpectedVersion, Guid? OrderId, Guid? OrderEventId,
    PromotionClaimReleaseReason ReleaseReason)
{
    internal static PromotionTerminalCommand From(CommitPromotionClaimRequest request) =>
        new(PromotionClaimOperation.Commit, request.OperationId, request.ClaimId, request.CheckoutId,
            request.OrderIntentId, request.ExpectedClaimVersion, request.OrderId, request.FinalOrderEventId, PromotionClaimReleaseReason.Unspecified);
    internal static PromotionTerminalCommand From(ReleasePromotionClaimRequest request) =>
        new(PromotionClaimOperation.Release, request.OperationId, request.ClaimId, request.CheckoutId,
            request.OrderIntentId, request.ExpectedClaimVersion, request.OrderId, request.OrderEventId, request.Reason);

    internal string Kind => Operation switch
    {
        PromotionClaimOperation.Commit => "commit",
        PromotionClaimOperation.Release => "release",
        PromotionClaimOperation.Expire => "expire",
        _ => ""
    };

    internal PromotionClaimStatus Destination => Operation switch
    {
        PromotionClaimOperation.Commit => PromotionClaimStatus.Consumed,
        PromotionClaimOperation.Release => PromotionClaimStatus.Released,
        PromotionClaimOperation.Expire => PromotionClaimStatus.Expired,
        _ => PromotionClaimStatus.Unknown
    };
}

internal enum TerminalReceiptDisposition { Missing, Acquired, Replay, Conflict, Unavailable }

/// <summary>Internal terminal receipt fence. Requires independently established proof before any I/O.
/// No terminal owner is registered by this code. Never authorize from an operation hash alone.</summary>
internal sealed class PromotionTerminalReceiptStore(PromotionDbContext db, ICurrentCommerceContext commerce,
    ICurrentStoreCommerceContext storeCommerce, ICurrentAuthenticatedUser user, IClock clock)
{
    internal sealed record Key(CampaignPolicyScope Scope, CommerceContext Context, StoreCommerceContext Store,
        PromotionTerminalCommand Command, CampaignPlanSubject Subject, Guid CartId, string Namespace, string Principal,
        string Intent, Guid EventId, Guid ExpiredEventId, DateTimeOffset ValidFrom, DateTimeOffset ValidUntil,
        string LifecycleReference, string? ExpiryBarrierReference, bool ReplayOnly, bool ObservedAuthenticated, Guid? ObservedUser, DateTimeOffset? ExpectedExpiresAt)
    {
        internal CampaignClaimTerminalAuthority DomainAuthority =>
            new(true, true, Command.Operation switch
            {
                PromotionClaimOperation.Commit => CampaignClaimDomainOperation.Commit,
                PromotionClaimOperation.Release => CampaignClaimDomainOperation.Release,
                PromotionClaimOperation.Expire => CampaignClaimDomainOperation.Expire,
                _ => 0
            }, Scope, Command.ClaimId, Command.CheckoutId, Command.OrderIntentId, Command.ExpectedVersion,
                Command.OrderId, Command.OrderEventId, Command.ReleaseReason,
                ExpiryBarrierReference is not null, LifecycleReference);
    }

    internal sealed record Lease(Key Identity, IDbContextTransaction Transaction);
    internal sealed record ReceiptResult(TerminalReceiptDisposition Disposition,
        PromotionOperationReceiptRow? Stored = null, Lease? Acquisition = null);

    private static bool Utc(DateTimeOffset t) => t.Offset == TimeSpan.Zero && t.UtcTicks % 10 == 0;
    private static bool Reference(string? s) => !string.IsNullOrWhiteSpace(s) && s.Length <= 512;
    internal Key? Bind(CampaignPolicyScope scope, PromotionClaimAuthorization proof, CampaignPlanSubject subject,
        PromotionTerminalCommand command, CampaignRewardWorkBudget budget, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var context = commerce.Current; var store = storeCommerce.Current;
        var observedUser = user.UserId; var authenticated = user.IsAuthenticated; var now = clock.UtcNow;
        if (System.Transactions.Transaction.Current is not null || proof is null || subject is null || command is null || budget is null
            || command.Kind.Length == 0 || command.OperationId == Guid.Empty || command.ClaimId == Guid.Empty
            || command.CheckoutId == Guid.Empty || command.OrderIntentId == Guid.Empty || command.ExpectedVersion <= 0
            || !CampaignEconomicScopeAuthority.Matches(scope, context, store)
            || !ReferenceEquals(proof.Commerce, context) || proof.StoreId != scope.StoreId || proof.Operation != command.Operation
            || proof.OperationId != command.OperationId || proof.ClaimId != command.ClaimId || proof.CheckoutId != command.CheckoutId
            || proof.OrderIntentId != command.OrderIntentId || proof.OrderId != command.OrderId || proof.OrderEventId != command.OrderEventId
            || proof.CartId is not Guid cart || cart == Guid.Empty || !Utc(proof.ValidFrom) || !Utc(proof.ValidUntil)
            || proof.ValidFrom > now || proof.ValidUntil <= now || subject.GuestBinding.HasValue
            || subject.ActorUserId is not Guid actor || actor == Guid.Empty || subject.CustomerId is not Guid customer || customer == Guid.Empty
            || proof.ActorUserId != actor || (authenticated ? observedUser != actor : observedUser is not null)
            || proof.ReserveBinding is not null || proof.TerminalBinding is not { } binding
            || binding.CustomerId != customer || binding.ExpectedClaimVersion != command.ExpectedVersion
            || binding.ReleaseReason != command.ReleaseReason || !CampaignCanonicalWriter.IsFingerprint(binding.IntentHash)
            || binding.ExpectedClaimExpiresAt is { } expectedExpiry && !Utc(expectedExpiry)
            || !Reference(proof.ServicePrincipalReference) || !Reference(proof.AuthorityReference) || !Reference(binding.LifecycleReference)
            || binding.ExpiryBarrierReference is not null && !Reference(binding.ExpiryBarrierReference)) return null;

        string intent;
        switch (command.Operation)
        {
            case PromotionClaimOperation.Commit when command.OrderId is Guid order && order != Guid.Empty
                && command.OrderEventId is Guid evt && evt != Guid.Empty && command.ReleaseReason == PromotionClaimReleaseReason.Unspecified:
                intent = CampaignClaimIntentHash.Commit(scope, proof.ServicePrincipalReference, subject,
                    new(command.OperationId, command.ClaimId, command.CheckoutId, command.ExpectedVersion, command.OrderIntentId, order, evt), budget, token);
                break;
            case PromotionClaimOperation.Release when command.OrderEventId is Guid cancellation && cancellation != Guid.Empty
                && command.OrderId != Guid.Empty && command.ReleaseReason is (PromotionClaimReleaseReason.CheckoutCancelled
                    or PromotionClaimReleaseReason.OrderRejected or PromotionClaimReleaseReason.Compensation):
                if (command.ReleaseReason == PromotionClaimReleaseReason.Compensation && command.OrderId is null) return null;
                intent = CampaignClaimIntentHash.Release(scope, proof.ServicePrincipalReference, subject,
                    new(command.OperationId, command.ClaimId, command.CheckoutId, command.ExpectedVersion, command.OrderIntentId,
                        command.OrderId, cancellation, command.ReleaseReason), budget, token);
                break;
            case PromotionClaimOperation.Expire when command.OrderId is null && command.OrderEventId is null
                && command.ReleaseReason == PromotionClaimReleaseReason.Unspecified && binding.ExpiryBarrierReference is not null:
                if (command.OperationId != CampaignClaimIntentHash.ExpireOperationId(scope, command.ClaimId, command.ExpectedVersion, budget, token)) return null;
                intent = CampaignClaimIntentHash.Expire(scope, proof.ServicePrincipalReference, subject,
                    command.CheckoutId, command.OrderIntentId, command.ClaimId, command.ExpectedVersion, budget, token);
                break;
            default: return null;
        }
        if (!string.Equals(intent, binding.IntentHash, StringComparison.Ordinal)) return null;
        // The original v1 principal domain is shared with reserve for exact cross-kind collision
        // detection when the same verified principal is used; it never depends on operation ID.
        using var principalWriter = new CampaignCanonicalWriter("tooba.promotion.reserve-receipt-principal.v1", budget, token);
        principalWriter.Scope(scope); principalWriter.Text(proof.ServicePrincipalReference);
        CampaignPlanFingerprint.WriteSubject(principalWriter, subject);
        var principal = principalWriter.Complete();
        var ns = CampaignEconomicPublicationPolicy.ScopeHash(scope, budget, token);
        Guid Event(PromotionClaimStatus state)
        {
            using var w = new CampaignCanonicalWriter("tooba.promotion.claim.terminal-event.v1", budget, token);
            w.Text(ns); w.Id(command.ClaimId); w.Number(2); w.Number((int)state);
            return Guid.ParseExact(w.Complete()[..32], "N");
        }
        var eventId = Event(command.Destination);
        var expiredEvent = command.Destination == PromotionClaimStatus.Expired ? eventId : Event(PromotionClaimStatus.Expired);
        if (eventId == Guid.Empty || expiredEvent == Guid.Empty) return null;
        var key = new Key(scope, context!, store!, command, subject, cart, ns, principal, intent, eventId, expiredEvent,
            proof.ValidFrom, proof.ValidUntil, binding.LifecycleReference, binding.ExpiryBarrierReference, binding.ReplayOnly, authenticated, observedUser, binding.ExpectedClaimExpiresAt);
        return Current(key) ? key : null;
    }

    internal bool Current(Key k)
    {
        var now = clock.UtcNow;
        return System.Transactions.Transaction.Current is null && k is not null && db.Database.IsNpgsql()
            && ReferenceEquals(k.Context, commerce.Current) && ReferenceEquals(k.Store, storeCommerce.Current)
            && CampaignEconomicScopeAuthority.Matches(k.Scope, k.Context, k.Store)
            && user.IsAuthenticated == k.ObservedAuthenticated && user.UserId == k.ObservedUser
            && k.ValidFrom <= now && now < k.ValidUntil;
    }

    internal async Task<ReceiptResult> LookupPrimaryAsync(Key key, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!Current(key) || db.Database.CurrentTransaction is not null) return new(TerminalReceiptDisposition.Unavailable);
        var row = await db.Set<PromotionOperationReceiptRow>().FromSqlInterpolated($"""
            SELECT * FROM promotion.promotion_operation_receipts
            WHERE trusted_namespace={key.Namespace} AND principal_scope={key.Principal}
                AND operation_id={key.Command.OperationId} AND NOT pg_is_in_recovery()
            """).AsNoTracking().SingleOrDefaultAsync(token);
        return Current(key) ? Classify(key, row) : new(TerminalReceiptDisposition.Unavailable);
    }

    internal async Task<ReceiptResult> AcquireAsync(Key key, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var tx = db.Database.CurrentTransaction;
        if (key.ReplayOnly || !Current(key) || tx is null || tx.GetDbTransaction().IsolationLevel != IsolationLevel.ReadCommitted
            || db.ChangeTracker.HasChanges()) return new(TerminalReceiptDisposition.Unavailable);
        const string pending = "{}";
        var inserted = await db.Database.ExecuteSqlInterpolatedAsync($"""
            WITH stamp AS MATERIALIZED (SELECT clock_timestamp() AS checked_at)
            INSERT INTO promotion.promotion_operation_receipts
                (trusted_namespace,principal_scope,operation_id,kind,intent_hash,result_code,receipt_schema,result_payload,committed_at)
            SELECT {key.Namespace},{key.Principal},{key.Command.OperationId},{key.Command.Kind},{key.Intent},
                'pending',1,{pending},stamp.checked_at FROM stamp
            WHERE stamp.checked_at >= {key.ValidFrom} AND stamp.checked_at < {key.ValidUntil} AND NOT pg_is_in_recovery()
            ON CONFLICT (trusted_namespace,principal_scope,operation_id) DO NOTHING
            """, token);
        if (!Current(key) || !ReferenceEquals(tx, db.Database.CurrentTransaction)) return new(TerminalReceiptDisposition.Unavailable);
        if (inserted == 1) return new(TerminalReceiptDisposition.Acquired, Acquisition: new(key, tx));
        if (inserted != 0) return new(TerminalReceiptDisposition.Unavailable);
        var prior = await db.Set<PromotionOperationReceiptRow>().AsNoTracking().SingleOrDefaultAsync(x =>
            x.TrustedNamespace == key.Namespace && x.PrincipalScope == key.Principal && x.OperationId == key.Command.OperationId, token);
        return prior is not null && Current(key) && ReferenceEquals(tx, db.Database.CurrentTransaction)
            ? Classify(key, prior) : new(TerminalReceiptDisposition.Unavailable);
    }

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        MaxDepth = 12, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    internal static ReceiptResult Classify(Key key, PromotionOperationReceiptRow? row)
    {
        if (row is null) return new(TerminalReceiptDisposition.Missing);
        if (row.TrustedNamespace != key.Namespace || row.PrincipalScope != key.Principal || row.OperationId != key.Command.OperationId)
            return new(TerminalReceiptDisposition.Unavailable);
        if (row.Kind != key.Command.Kind || row.IntentHash != key.Intent || row.ClaimId.HasValue && row.ClaimId != key.Command.ClaimId)
            return new(TerminalReceiptDisposition.Conflict);
        if (row.ResultCode == "pending" || row.ReceiptSchema != 1 || string.IsNullOrWhiteSpace(row.ResultPayload))
            return new(TerminalReceiptDisposition.Unavailable);
        return new(TerminalReceiptDisposition.Replay, row);
    }

    private static string Code(PromotionClaimReceipt receipt) => receipt.RejectionCode ?? (receipt.Claim!.Status switch
    {
        PromotionClaimStatus.Consumed => "consumed",
        PromotionClaimStatus.Released => "released",
        PromotionClaimStatus.Expired => "expired",
        _ => throw new InvalidOperationException("Invalid terminal receipt status.")
    });

    internal static bool ValidResult(Key key, PromotionClaimReceipt? receipt)
    {
        if (receipt is null || receipt.OperationId != key.Command.OperationId || receipt.ClaimId != key.Command.ClaimId) return false;
        if (receipt.Claim is null)
            return receipt.EventId is null && receipt.RejectionCode == PromotionErrorCodes.CheckoutV2Conflict;
        var claim = receipt.Claim;
        if (key.Command.ExpectedVersion != 1 || claim.ClaimId != key.Command.ClaimId || claim.CheckoutId != key.Command.CheckoutId
            || claim.Version != 2 || !Utc(claim.ExpiresAt) || claim.ExpiresAt == default
            || key.ExpectedExpiresAt is { } expectedExpiry && claim.ExpiresAt != expectedExpiry) return false;
        if (key.Command.Operation == PromotionClaimOperation.Commit && claim.Status == PromotionClaimStatus.Expired)
            return receipt.EventId == key.ExpiredEventId && receipt.RejectionCode == PromotionErrorCodes.CheckoutV2Stale;
        return claim.Status == key.Command.Destination && receipt.EventId == key.EventId && receipt.RejectionCode is null;
    }

    internal static PromotionClaimReceipt? Decode(Key key, PromotionOperationReceiptRow row)
    {
        if (Classify(key, row).Disposition != TerminalReceiptDisposition.Replay || row.ResultPayload.Length > 4096) return null;
        try
        {
            var receipt = JsonSerializer.Deserialize<PromotionClaimReceipt>(row.ResultPayload, Json);
            if (!ValidResult(key, receipt) || row.ResultCode != Code(receipt!) || row.ClaimId != receipt!.Claim?.ClaimId
                || row.ResultVersion != receipt.Claim?.Version || !Utc(row.CommittedAt)) return null;
            if (receipt.Claim is { Status: PromotionClaimStatus.Consumed } consumed && row.CommittedAt >= consumed.ExpiresAt
                || receipt.Claim is { Status: PromotionClaimStatus.Expired } expired && row.CommittedAt < expired.ExpiresAt) return null;
            return receipt;
        }
        catch (JsonException) { return null; }
    }

    internal async Task<bool> FinalizeAsync(Lease lease, PromotionClaimReceipt receipt, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var key = lease.Identity;
        if (!Current(key) || key.ReplayOnly || !ReferenceEquals(lease.Transaction, db.Database.CurrentTransaction)
            || !ValidResult(key, receipt) || db.ChangeTracker.HasChanges()) return false;
        // A late commit may expire only with a current independently approved barrier; the
        // immutable replay above remains readable even when that old authorization window is over.
        if (receipt.Claim is { Status: PromotionClaimStatus.Expired } && key.ExpiryBarrierReference is null) return false;
        var payload = JsonSerializer.Serialize(receipt, Json);
        if (payload.Length > 4096) return false;
        var code = Code(receipt);
        var claimId = receipt.Claim?.ClaimId; var version = receipt.Claim?.Version;
        var upper = receipt.Claim is { Status: PromotionClaimStatus.Consumed } consumed ? consumed.ExpiresAt : key.ValidUntil;
        var lower = receipt.Claim is { Status: PromotionClaimStatus.Expired } expired ? expired.ExpiresAt : key.ValidFrom;
        var changed = await db.Database.ExecuteSqlInterpolatedAsync($"""
            WITH stamp AS MATERIALIZED (SELECT clock_timestamp() AS checked_at)
            UPDATE promotion.promotion_operation_receipts
            SET result_code={code},claim_id={claimId},result_version={version},result_payload={payload},committed_at=stamp.checked_at
            FROM stamp
            WHERE trusted_namespace={key.Namespace} AND principal_scope={key.Principal}
                AND operation_id={key.Command.OperationId} AND kind={key.Command.Kind} AND intent_hash={key.Intent}
                AND result_code='pending' AND receipt_schema=1
                AND stamp.checked_at >= {key.ValidFrom} AND stamp.checked_at < {key.ValidUntil}
                AND stamp.checked_at >= {lower} AND stamp.checked_at < {upper}
            """, token);
        return changed == 1 && Current(key) && ReferenceEquals(lease.Transaction, db.Database.CurrentTransaction);
    }
}
