using Tooba.BuildingBlocks;
using Tooba.Pricing.Contracts.Errors;
using Tooba.Pricing.Domain.ValueObjects;

namespace Tooba.Pricing.Domain.Aggregates;

/// <summary>Pricing's independently authored base amount for one immutable bundle revision.
/// Offer pricing remains a separate target type with its existing identity and reference protection.</summary>
public sealed class AuthoredBundlePrice
{
    /// <summary>Stable price identity (the authoring operation id).</summary>
    public Guid PriceId { get; private set; }
    /// <summary>Immutable Catalog bundle identity.</summary>
    public Guid BundleId { get; private set; }
    /// <summary>Immutable Catalog revision.</summary>
    public long BundleRevision { get; private set; }
    /// <summary>Authoritatively resolved seller Party.</summary>
    public Guid SellerPartyId { get; private set; }
    /// <summary>Canonical composition digest from Catalog.</summary>
    public string CompositionFingerprint { get; private set; } = string.Empty;
    /// <summary>Trusted commercial market.</summary>
    public string Market { get; private set; } = string.Empty;
    /// <summary>Existing Pricing channel.</summary>
    public PriceChannel Channel { get; private set; }
    /// <summary>Authored ISO currency.</summary>
    public string Currency { get; private set; } = string.Empty;
    /// <summary>Authoritative scale at authorship.</summary>
    public int CurrencyScale { get; private set; }
    /// <summary>Exact major-unit amount, not a sum of component prices.</summary>
    public decimal Amount { get; private set; }
    /// <summary>Inclusive UTC validity start.</summary>
    public DateTimeOffset ValidFrom { get; private set; }
    /// <summary>Exclusive UTC validity end.</summary>
    public DateTimeOffset? ValidTo { get; private set; }
    /// <summary>Authoring instant.</summary>
    public DateTimeOffset CreatedAt { get; private set; }
    /// <summary>Authorized author.</summary>
    public Guid ActorUserId { get; private set; }
    /// <summary>Retirement instant, if retired; original validity and amount stay immutable.</summary>
    public DateTimeOffset? RetiredAt { get; private set; }
    /// <summary>Authorized retiring actor.</summary>
    public Guid? RetiredBy { get; private set; }

    /// <summary>Creates a validated exact authored price. No normalization that changes money is permitted.</summary>
    public static AuthoredBundlePrice Create(Guid priceId, Guid actor, Guid bundleId, long revision, Guid seller,
        string fingerprint, string market, PriceChannel channel, string currency, int scale, decimal amount,
        DateTimeOffset validFrom, DateTimeOffset? validTo, DateTimeOffset now)
    {
        if (priceId == Guid.Empty || actor == Guid.Empty || bundleId == Guid.Empty || revision < 1 || seller == Guid.Empty
            || !IsFingerprint(fingerprint) || !Enum.IsDefined(channel))
            throw new SemanticException(new SemanticError(PricingErrorCodes.OfferMissing));
        if (validTo is { } end && end <= validFrom)
            throw new SemanticException(new SemanticError(PricingErrorCodes.ValidityInverted));
        var canonicalMarket = MarketCode.Parse(market).Value;
        var canonicalCurrency = AuthoredCurrency.Parse(currency).Value;
        if (!IsExactAmount(amount, canonicalCurrency, scale))
            throw new SemanticException(new SemanticError(PricingErrorCodes.AmountInvalid));
        return new AuthoredBundlePrice
        {
            PriceId = priceId, ActorUserId = actor, BundleId = bundleId, BundleRevision = revision,
            SellerPartyId = seller, CompositionFingerprint = fingerprint, Market = canonicalMarket,
            Channel = channel, Currency = canonicalCurrency, CurrencyScale = scale, Amount = amount,
            ValidFrom = validFrom.ToUniversalTime(), ValidTo = validTo?.ToUniversalTime(), CreatedAt = now.ToUniversalTime()
        };
    }

    /// <summary>Exact registry scale and existing authored Money policy must both hold; never round.</summary>
    public static bool IsExactAmount(decimal amount, string currency, int scale) =>
        scale is >= 0 and <= 4 && amount >= 0m && amount < 1000000000000000m
        && decimal.Round(amount, scale) == amount && Money.Create(amount, currency).Amount == amount;

    /// <summary>Canonical lowercase SHA-256 digest.</summary>
    public static bool IsFingerprint(string? value) =>
        value is { Length: 64 } && value.All(ch => ch is (>= '0' and <= '9') or (>= 'a' and <= 'f'));

    /// <summary>True only for the exact authored active interval.</summary>
    public bool IsEffectiveAt(DateTimeOffset at) => RetiredAt is null && at >= ValidFrom && (ValidTo is null || at < ValidTo);

    /// <summary>Retire without rewriting historical authorship.</summary>
    public void Retire(Guid actor, DateTimeOffset now)
    {
        if (actor == Guid.Empty) throw new SemanticException(new SemanticError(PricingErrorCodes.OfferMissing));
        if (RetiredAt is not null) return;
        // Persist at PostgreSQL microsecond precision so command receipt and fresh read agree.
        var utc = now.ToUniversalTime();
        RetiredAt = new DateTimeOffset(utc.Ticks - utc.Ticks % 10, TimeSpan.Zero);
        RetiredBy = actor;
    }
}
