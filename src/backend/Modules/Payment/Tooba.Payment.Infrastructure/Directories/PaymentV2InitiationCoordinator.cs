using Microsoft.EntityFrameworkCore;
using Tooba.BuildingBlocks;
using Tooba.Payment.Application.Models;
using Tooba.Payment.Application.Ports;
using Tooba.Payment.Application.Storefront.Orchestration;
using Tooba.Payment.Contracts.FinancialLifecycle;
using Tooba.Payment.Infrastructure.Persistence;
using Tooba.Payment.Infrastructure.Providers;

namespace Tooba.Payment.Infrastructure.Directories;

/// <summary>New original-only candidate, deliberately not in DI. The independently approved owner
/// authority must cover the exact payment route, current stock/hold and finality gates. Neither
/// H2 nor a configuration/catalog match is that approval. Never calls legacy InitiateCoreAsync.</summary>
internal sealed class PaymentV2InitiationCoordinator(PaymentV2InitiationStore store, PaymentDbContext db,
    IOrderPaymentV2PayableReader orders, IPaymentV2DispatchAuthorityReader approval, IPaymentUseCaseGuard guard,
    IPaymentGatewayRegistry gateways, IPaymentGatewayCatalogPort catalog, PaymentGatewayActorContext actor, IClock clock)
    : IPaymentV2InitiationPort
{
    public async Task<PaymentV2InitiationReceipt?> ReadAsync(PaymentV2InitiationLookup lookup, CancellationToken token)
    {
        var material = await orders.ReadOriginalAsync(lookup, token);
        if (material is null || material.Lookup != lookup) return null;
        var row = await store.ReadAsync(material, token);
        return row is null ? null : Receipt(lookup, row);
    }

    public async Task<PaymentV2InitiationReceipt?> StartAsync(PaymentV2InitiationLookup lookup, CancellationToken token)
    {
        await guard.EnsureCanMutateAsync(token);
        var material = await orders.ReadOriginalAsync(lookup, token);
        if (material is null || material.Lookup != lookup) return null;
        var existing = await store.ReadAsync(material, token);
        // No dispatch from an existing uncertain claim, even if its actual attempt is not present.
        if (existing?.State == PaymentV2InitiationState.DispatchClaimed) return Receipt(lookup, existing);
        var authority = await approval.ReadApprovedAsync(lookup, token);
        if (!PaymentV2InitiationStore.AuthorityMatches(material, authority) || authority!.ValidUntil <= clock.UtcNow
            || material.PayableMinor <= 0)
            return existing is null ? null : Receipt(lookup, existing);

        var method = await db.Methods.AsNoTracking().SingleOrDefaultAsync(x => x.PaymentMethodId == lookup.PaymentMethodId, token);
        if (method is null || !PaymentMethodAvailability.IsSelectable(method, catalog)
            || (method.Code == "gateway" ? catalog.DefaultProvider : method.Code) != authority.ProviderCode)
            return null;
        var gateway = gateways.Resolve(authority.ProviderCode);
        // These current actual implementations derive the reference from the persisted PaymentId and
        // produce a redirect; no Wallet, fake, arbitrary provider or unapproved retry is substituted.
        if (gateway is not (WebhookPaymentGateway or ManualPaymentGateway) || gateway.ProviderCode != authority.ProviderCode)
            return null;

        var row = existing ?? await store.PrepareAsync(material, authority, token);
        if (row is null || row.PolicyReference != authority.PolicyReference || row.ProviderCode != authority.ProviderCode)
            return null;
        if (row.State == PaymentV2InitiationState.ProviderRecorded)
            return await WithRedirectAsync(material, row, authority, token);
        // Re-read independent live gates after preparation, including expiry and current owner hold proof.
        authority = await approval.ReadApprovedAsync(lookup, token);
        if (!PaymentV2InitiationStore.AuthorityMatches(material, authority) || authority!.ValidUntil <= clock.UtcNow
            || !await store.ClaimAsync(material, row, authority, token))
            return await ReadAsync(lookup, token);
        // Claim is durably committed before provider invocation. If process/transport fails after
        // claim, never retry InitiateAsync blindly. RecordAsync accepts only the actual result.
        actor.ActorUserId = material.ActorUserId;
        var result = await gateway.InitiateAsync(row.PaymentId,
            PaymentV2InitiationStore.Amount(material.PayableMinor, material.CurrencyScale), material.Currency, token);
        var expected = gateway is WebhookPaymentGateway ? $"wh-{row.PaymentId:N}" : $"manual-{row.PaymentId:N}";
        if (result.ProviderRequestReference != expected || string.IsNullOrWhiteSpace(result.RedirectUrl))
            return await ReadAsync(lookup, token);
        var expires = result.ExpiresAt is DateTimeOffset providerExpiry && providerExpiry < authority.ValidUntil
            ? providerExpiry : authority.ValidUntil;
        var recorded = await store.RecordAsync(material, row, result.ProviderRequestReference, result.RedirectUrl, expires, token);
        return recorded is null ? await ReadAsync(lookup, token) : await WithRedirectAsync(material, recorded, authority, token);
    }

    private async Task<PaymentV2InitiationReceipt> WithRedirectAsync(PaymentV2PayableMaterial material,
        PaymentV2InitiationRow row, PaymentV2DispatchAuthority authority, CancellationToken token)
    {
        var receipt = Receipt(material.Lookup, row);
        return row.RedirectExpiresAt > clock.UtcNow && authority.ValidUntil > clock.UtcNow
            && await store.IsPendingAsync(material, row, token)
            ? receipt with { RedirectUrl = row.RedirectUrl, RedirectExpiresAt = row.RedirectExpiresAt } : receipt;
    }

    private static PaymentV2InitiationReceipt Receipt(PaymentV2InitiationLookup lookup, PaymentV2InitiationRow row) =>
        new(lookup, row.PaymentId, row.AttemptId, row.State, row.ProviderCode, row.ProviderRequestReference);
}
