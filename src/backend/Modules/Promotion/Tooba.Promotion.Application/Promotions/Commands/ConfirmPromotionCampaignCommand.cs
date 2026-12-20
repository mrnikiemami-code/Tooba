using System.Security.Cryptography;
using System.Text;
using MediatR;
using Tooba.BuildingBlocks.Results;
using Tooba.Promotion.Application.Composition;
using Tooba.Promotion.Application.Promotions.Ports;

namespace Tooba.Promotion.Application.Promotions.Commands;

/// <summary>Confirms one authorized campaign revision and collects its participation requests.</summary>
public sealed record ConfirmPromotionCampaignCommand(PromotionCampaignScope Scope, long ExpectedRevision,
    DateTimeOffset ResponseDeadline, PromotionItemScopeSpec ScopeSpec, string Currency, string Locale)
    : IRequest<Result<ConfirmPromotionCampaignReceipt>>;

/// <summary>Owns confirmation orchestration and derives the scope fingerprint, never from the browser.</summary>
public sealed class ConfirmPromotionCampaignCommandHandler(ICampaignParticipationStore store)
    : IRequestHandler<ConfirmPromotionCampaignCommand, Result<ConfirmPromotionCampaignReceipt>>
{
    /// <inheritdoc />
    public Task<Result<ConfirmPromotionCampaignReceipt>> Handle(ConfirmPromotionCampaignCommand r, CancellationToken token) =>
        PromotionOperation.ExecuteAsync(() =>
        {
            var currency = r.Currency.Trim().ToUpperInvariant();
            var deadline = r.ResponseDeadline.ToUniversalTime();
            // PostgreSQL stores timestamps at microsecond precision; identical retries use the same canonical instant.
            deadline = new DateTimeOffset(deadline.Ticks - deadline.Ticks % 10, TimeSpan.Zero);
            var fingerprint = MaterialFingerprint(r.Scope.CampaignId, r.ExpectedRevision, deadline, currency, r.ScopeSpec);
            return store.ConfirmAsync(new ConfirmPromotionCampaignRequest(r.Scope, r.ExpectedRevision, deadline,
                r.ScopeSpec, currency, r.Locale, fingerprint), token);
        });

    private static string MaterialFingerprint(Guid campaignId, long expectedRevision, DateTimeOffset deadline,
        string currency, PromotionItemScopeSpec spec)
    {
        var builder = new StringBuilder();
        builder.Append(campaignId.ToString("D")).Append('|').Append(expectedRevision).Append('|')
            .Append(deadline.ToString("O")).Append('|').Append(currency).Append('|').Append(Canonical(spec));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(builder.ToString()))).ToLowerInvariant();
    }

    // Order-insensitive read-set/ref-id canonicalization so a replay with the same authored terms is recognized.
    private static string Canonical(PromotionItemScopeSpec spec)
    {
        var direct = spec.Direct is { } d
            ? string.Join(';', "o", string.Join(',', Sorted(d.OfferIds)), "p", string.Join(',', Sorted(d.ProductIds)),
                "v", string.Join(',', Sorted(d.VariantIds)), "os", SetRef(d.OfferSet), "ps", SetRef(d.ProductSet),
                "vs", SetRef(d.VariantSet))
            : "-";
        return "m=" + (spec.Mode ?? "") + "|d=" + direct + "|y=" + CanonicalNode(spec.Dynamic);
    }

    private static string SetRef(PromotionItemScopeSelectionRef? r) =>
        r is null ? "-" : r.SelectionSetId.ToString("D") + ":" + r.SetRevision + ":" + r.MemberCount;

    private static string CanonicalNode(PromotionItemScopeSelector? node)
    {
        if (node is null) return "-";
        var children = node.Children is { Count: > 0 }
            ? string.Join(',', node.Children.Select(CanonicalNode))
            : "-";
        return "(" + (node.Kind ?? "") + ":" + (node.Operator ?? "") + ":" + (node.Field ?? "") + ":"
            + (node.LeafOperator ?? "") + ":" + string.Join(',', Sorted(node.RefIds)) + ":" + (node.From ?? "")
            + ":" + (node.To ?? "") + ":" + (node.Currency ?? "") + ":" + children + ")";
    }

    private static IEnumerable<string> Sorted(IEnumerable<Guid>? ids) =>
        (ids ?? []).Select(x => x.ToString("D")).OrderBy(x => x, StringComparer.Ordinal);

    private static IEnumerable<string> Sorted(IEnumerable<string>? values) =>
        (values ?? []).Select(v => (v ?? "").Trim().ToLowerInvariant()).Where(v => v.Length > 0).OrderBy(v => v, StringComparer.Ordinal);
}
