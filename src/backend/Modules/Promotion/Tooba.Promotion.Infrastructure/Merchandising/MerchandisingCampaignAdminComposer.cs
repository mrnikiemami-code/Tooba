using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Observability.Tracing;
using Tooba.Catalog.Contracts;
using Tooba.Catalog.Contracts.Ports;
using Tooba.Inventory.Contracts.Availability;
using Tooba.Offer.Contracts.Dtos;
using Tooba.Offer.Contracts.Ports;
using Tooba.Party.Contracts.Ports;
using Tooba.Pricing.Contracts;
using Tooba.Pricing.Contracts.Ports;
using Tooba.Promotion.Contracts.Merchandising;
using Tooba.Promotion.Application.Merchandising.Ports;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Domain.Merchandising;

using Tooba.Promotion.Application.Merchandising.Models;

namespace Tooba.Promotion.Infrastructure.Merchandising;

#pragma warning disable CS1591

/// <summary>
/// ترکیب Admin کمپین مرچندایزینگ: دایرکتوری Promotion + Pricing + نمایش Offer/Catalog.
/// </summary>
public sealed class MerchandisingCampaignAdminComposer : IMerchandisingCampaignAdminComposer
{
    private readonly IMerchandisingCampaignDirectory _campaigns;
    private readonly IPriceDirectory _prices;
    private readonly IPriceLookupGateway _priceLookup;
    private readonly IInventoryAvailabilityGateway _availability;
    private readonly IOfferQueryGateway _offers;
    private readonly ICatalogVariantLookup _catalog;
    private readonly IPartyLookup _parties;
    private readonly ICurrentCommerceContext _commerce;
    private readonly IModuleCallTracer _tracer;
    private readonly IClock _clock;

/// <summary>Promotion infrastructure public member.</summary>
    public MerchandisingCampaignAdminComposer(
        IMerchandisingCampaignDirectory campaigns,
        IPriceDirectory prices,
        IPriceLookupGateway priceLookup,
        IInventoryAvailabilityGateway availability,
        IOfferQueryGateway offers,
        ICatalogVariantLookup catalog,
        IPartyLookup parties,
        ICurrentCommerceContext commerce,
        IModuleCallTracer tracer,
        IClock clock)
    {
        _campaigns = campaigns;
        _prices = prices;
        _priceLookup = priceLookup;
        _availability = availability;
        _offers = offers;
        _catalog = catalog;
        _parties = parties;
        _commerce = commerce;
        ArgumentNullException.ThrowIfNull(tracer);
        _tracer = tracer;
        ArgumentNullException.ThrowIfNull(clock);
        _clock = clock;
    }

/// <summary>Promotion infrastructure public member.</summary>
    public Guid ResolveStoreId()
    {
        var tenantId = _commerce.Current?.Tenant?.TenantId.Value;
        if (string.Equals(tenantId, "store-alpha", StringComparison.OrdinalIgnoreCase))
        {
            return MerchandisingDevelopmentIds.StoreAlphaId;
        }

        if (Guid.TryParse(tenantId, out var parsed) && parsed != Guid.Empty)
        {
            return parsed;
        }

        return MerchandisingDevelopmentIds.StoreAlphaId;
    }

/// <summary>Promotion infrastructure public member.</summary>
    public async Task<AdminMerchCampaignListResponse> ListAsync(
        string? search,
        string? lifecycle,
        Guid? promotionTypeId,
        string? runtimeWindow,
        int skip,
        int take,
        string? locale,
        CancellationToken cancellationToken)
    {
        var storeId = ResolveStoreId();
        var now = _clock.UtcNow;
        MerchandisingCampaignLifecycleStatus? life = null;
        if (!string.IsNullOrWhiteSpace(lifecycle)
            && Enum.TryParse<MerchandisingCampaignLifecycleStatus>(lifecycle, true, out var parsedLife))
        {
            life = parsedLife;
        }

        var (rows, total) = await _campaigns.ListCampaignsAsync(
            storeId,
            search,
            life,
            promotionTypeId,
            runtimeWindow,
            now,
            locale ?? "fa-IR",
            skip,
            take,
            cancellationToken);
        var items = rows.Select(r => new AdminMerchCampaignListItem(
            r.Id,
            r.Title ?? "بدون عنوان",
            r.PromotionTypeDisplayName,
            r.LifecycleStatus.ToString(),
            r.RuntimeLabel,
            r.StartAt,
            r.EndAt,
            r.Priority,
            r.MemberCount,
            r.UpdatedAt)).ToList();
        return new AdminMerchCampaignListResponse(items, total);
    }

/// <summary>Promotion infrastructure public member.</summary>
    public async Task<AdminMerchCampaignTypesResponse> ListTypesAsync(string? locale, CancellationToken cancellationToken)
    {
        var options = await _campaigns.ListPromotionTypeOptionsAsync(locale ?? "fa-IR", cancellationToken);
        return new AdminMerchCampaignTypesResponse(
            options.Select(o => new AdminMerchCampaignTypeOption(o.Id, o.DisplayName)).ToList());
    }

/// <summary>Promotion infrastructure public member.</summary>
    public async Task<AdminMerchCampaignDetail?> GetAsync(Guid campaignId, string? locale, CancellationToken cancellationToken)
    {
        var storeId = ResolveStoreId();
        var campaign = await _campaigns.GetCampaignAsync(campaignId, storeId, cancellationToken);
        if (campaign is null)
        {
            return null;
        }

        var types = await _campaigns.ListPromotionTypeOptionsAsync(locale ?? "fa-IR", cancellationToken);
        var typeName = types.FirstOrDefault(t => t.Id == campaign.PromotionTypeId)?.DisplayName ?? "—";
        var translations = await _campaigns.ListCampaignTranslationsAsync(campaignId, cancellationToken);
        var members = await _campaigns.ResolveOrderedMembersAsync(campaignId, cancellationToken);
        var enriched = await EnrichMembersAsync(campaignId, members, cancellationToken);
        var now = _clock.UtcNow;
        var runtime = DeriveRuntime(campaign.LifecycleStatus, campaign.StartAt, campaign.EndAt, now);
        return new AdminMerchCampaignDetail(
            campaign.Id,
            campaign.PromotionTypeId,
            typeName,
            campaign.LifecycleStatus.ToString(),
            runtime,
            campaign.StartAt,
            campaign.EndAt,
            campaign.Priority,
            campaign.UpdatedAt,
            translations.Select(t => new AdminMerchCampaignTranslationDto(t.Locale, t.Title, t.Subtitle, t.BadgeText)).ToList(),
            enriched);
    }

/// <summary>Promotion infrastructure public member.</summary>
    public async Task<AdminMerchCampaignDetail> CreateAsync(
        AdminMerchCampaignWriteRequest body,
        CancellationToken cancellationToken)
    {
        ValidateWindow(body.StartAt, body.EndAt);
        ValidateTranslations(body.Translations);
        var storeId = ResolveStoreId();
        var created = await _campaigns.CreateCampaignAsync(
            body.PromotionTypeId,
            storeId,
            body.StartAt,
            body.EndAt,
            body.Priority,
            cancellationToken);
        foreach (var tr in body.Translations)
        {
            await _campaigns.UpsertCampaignTranslationAsync(
                created.Id,
                NormalizeLocale(tr.Locale),
                tr.Title.Trim(),
                tr.Subtitle,
                tr.BadgeText,
                cancellationToken);
        }

        return (await GetAsync(created.Id, "fa-IR", cancellationToken))!;
    }

/// <summary>Promotion infrastructure public member.</summary>
    public async Task<AdminMerchCampaignDetail?> UpdateAsync(
        Guid campaignId,
        AdminMerchCampaignUpdateRequest body,
        CancellationToken cancellationToken)
    {
        ValidateWindow(body.StartAt, body.EndAt);
        ValidateTranslations(body.Translations);
        var storeId = ResolveStoreId();
        var existing = await _campaigns.GetCampaignAsync(campaignId, storeId, cancellationToken);
        if (existing is null)
        {
            return null;
        }

        await _campaigns.UpdateCampaignWindowAsync(campaignId, body.StartAt, body.EndAt, body.Priority, cancellationToken);
        foreach (var tr in body.Translations)
        {
            await _campaigns.UpsertCampaignTranslationAsync(
                campaignId,
                NormalizeLocale(tr.Locale),
                tr.Title.Trim(),
                tr.Subtitle,
                tr.BadgeText,
                cancellationToken);
        }

        return await GetAsync(campaignId, "fa-IR", cancellationToken);
    }

/// <summary>Promotion infrastructure public member.</summary>
    public async Task<bool> PublishAsync(Guid campaignId, CancellationToken cancellationToken)
    {
        var storeId = ResolveStoreId();
        var existing = await _campaigns.GetCampaignAsync(campaignId, storeId, cancellationToken);
        if (existing is null)
        {
            return false;
        }

        var translations = await _campaigns.ListCampaignTranslationsAsync(campaignId, cancellationToken);
        if (!translations.Any(t => !string.IsNullOrWhiteSpace(t.Title)))
        {
            throw new ContractOperationException(PromotionErrorCodes.CampaignPublish);
        }

        if (existing.EndAt is { } end && end <= existing.StartAt)
        {
            throw new ContractOperationException(PromotionErrorCodes.CampaignPublish);
        }

        await _campaigns.PublishCampaignAsync(campaignId, cancellationToken);
        return true;
    }

/// <summary>Promotion infrastructure public member.</summary>
    public async Task<bool> ArchiveAsync(Guid campaignId, CancellationToken cancellationToken)
    {
        var storeId = ResolveStoreId();
        var existing = await _campaigns.GetCampaignAsync(campaignId, storeId, cancellationToken);
        if (existing is null)
        {
            return false;
        }

        await _campaigns.ArchiveCampaignAsync(campaignId, cancellationToken);
        return true;
    }

/// <summary>Promotion infrastructure public member.</summary>
    public async Task<AdminMerchCampaignDetail?> AddMemberAsync(
        Guid campaignId,
        Guid sellerOfferId,
        CancellationToken cancellationToken)
    {
        var storeId = ResolveStoreId();
        var existing = await _campaigns.GetCampaignAsync(campaignId, storeId, cancellationToken);
        if (existing is null)
        {
            return null;
        }

        var offer = await _offers.FindOfferAsync(sellerOfferId, cancellationToken)
            ?? throw new ContractOperationException(PromotionErrorCodes.CampaignMember);
        if (offer.Status != OfferStatus.Active)
        {
            throw new ContractOperationException(PromotionErrorCodes.CampaignMember);
        }

        var members = await _campaigns.ResolveOrderedMembersAsync(campaignId, cancellationToken);
        if (members.Any(m => m.SellerOfferId == sellerOfferId))
        {
            throw new ContractOperationException(PromotionErrorCodes.CampaignMember);
        }

        var nextOrder = members.Count == 0 ? 0 : members.Max(m => m.SortOrder) + 1;
        await _campaigns.AddOfferAsync(campaignId, sellerOfferId, nextOrder, storeId, cancellationToken);
        return await GetAsync(campaignId, "fa-IR", cancellationToken);
    }

/// <summary>Promotion infrastructure public member.</summary>
    public async Task<AdminMerchCampaignDetail?> RemoveMemberAsync(
        Guid campaignId,
        Guid sellerOfferId,
        CancellationToken cancellationToken)
    {
        var storeId = ResolveStoreId();
        if (await _campaigns.GetCampaignAsync(campaignId, storeId, cancellationToken) is null)
        {
            return null;
        }

        await _campaigns.RemoveOfferAsync(campaignId, sellerOfferId, cancellationToken);
        return await GetAsync(campaignId, "fa-IR", cancellationToken);
    }

/// <summary>Promotion infrastructure public member.</summary>
    public async Task<AdminMerchCampaignDetail?> ReorderMembersAsync(
        Guid campaignId,
        IReadOnlyList<Guid> orderedSellerOfferIds,
        CancellationToken cancellationToken)
    {
        var storeId = ResolveStoreId();
        if (await _campaigns.GetCampaignAsync(campaignId, storeId, cancellationToken) is null)
        {
            return null;
        }

        await _campaigns.ReorderOffersAsync(campaignId, orderedSellerOfferIds, cancellationToken);
        return await GetAsync(campaignId, "fa-IR", cancellationToken);
    }

/// <summary>Promotion infrastructure public member.</summary>
    public async Task<AdminMerchCampaignDetail?> SetMemberPriceAsync(
        Guid campaignId,
        Guid sellerOfferId,
        AdminMerchMemberPriceRequest body,
        CancellationToken cancellationToken)
    {
        if (body.Amount <= 0)
        {
            throw new ContractOperationException(PromotionErrorCodes.CampaignPrice);
        }

        var storeId = ResolveStoreId();
        var campaign = await _campaigns.GetCampaignAsync(campaignId, storeId, cancellationToken);
        if (campaign is null)
        {
            return null;
        }

        var members = await _campaigns.ResolveOrderedMembersAsync(campaignId, cancellationToken);
        if (!members.Any(m => m.SellerOfferId == sellerOfferId))
        {
            throw new ContractOperationException(PromotionErrorCodes.CampaignMember);
        }

        var market = string.IsNullOrWhiteSpace(body.Market) ? "IR" : body.Market.Trim();
        var currency = string.IsNullOrWhiteSpace(body.Currency) ? "IRR" : body.Currency.Trim().ToUpperInvariant();
        var channel = ParseChannel(body.Channel);
        var now = _clock.UtcNow;
        var existing = await TraceAsync(
            "Pricing",
            "ResolveCampaignPricesBatchAsync",
            () => _priceLookup.ResolveCampaignPricesBatchAsync(
                [sellerOfferId],
                campaignId,
                market,
                channel,
                currency,
                now,
                cancellationToken));
        if (existing.TryGetValue(sellerOfferId, out var quote) && quote.PriceId != Guid.Empty)
        {
            await _prices.ChangeAmountAsync(quote.PriceId, body.Amount, currency, cancellationToken);
        }
        else
        {
            var created = await _prices.CreateCampaignPriceAsync(
                sellerOfferId,
                campaignId,
                market,
                channel,
                body.Amount,
                currency,
                campaign.StartAt < now ? campaign.StartAt : now.AddMinutes(-1),
                campaign.EndAt,
                cancellationToken);
            await _prices.ActivateAsync(created.PriceId, cancellationToken);
        }

        return await GetAsync(campaignId, "fa-IR", cancellationToken);
    }

/// <summary>Promotion infrastructure public member.</summary>
    public async Task<AdminMerchOfferCandidateResponse> ListOfferCandidatesAsync(
        string? search,
        int skip,
        int take,
        CancellationToken cancellationToken)
    {
        skip = Math.Max(0, skip);
        take = Math.Clamp(take, 1, 50);
        var offers = await TraceAsync(
            "Offer",
            "ListRecentActiveOffersAsync",
            () => _offers.ListRecentActiveOffersAsync(200, cancellationToken));
        var variantIds = offers.Select(o => o.CatalogVariantId).Distinct().ToArray();
        var variantTitles = await TraceAsync(
            "Catalog",
            "GetVariantTitlesAsync",
            () => _catalog.GetVariantTitlesAsync(variantIds, cancellationToken));
        var sellerIds = offers.Select(o => o.SellerPartyId).Distinct().ToArray();
        var sellerName = await TraceAsync(
            "Party",
            "GetDisplayNamesAsync",
            () => _parties.GetDisplayNamesAsync(sellerIds, cancellationToken));
        var offerIds = offers.Select(o => o.OfferId).ToArray();
        var priceMap = await TraceAsync(
            "Pricing",
            "ResolvePricesBatchAsync",
            () => _priceLookup.ResolvePricesBatchAsync(
                offerIds,
                "IR",
                SalesChannel.Marketplace,
                "IRR",
                _clock.UtcNow,
                cancellationToken));

        var rows = new List<AdminMerchOfferCandidate>();
        foreach (var offer in offers)
        {
            if (!variantTitles.TryGetValue(offer.CatalogVariantId, out var title) || string.IsNullOrWhiteSpace(title))
            {
                title = "کالا";
            }
            var seller = sellerName.GetValueOrDefault(offer.SellerPartyId) ?? "فروشنده";
            if (!string.IsNullOrWhiteSpace(search))
            {
                var needle = search.Trim();
                if (!title.Contains(needle, StringComparison.OrdinalIgnoreCase)
                    && !seller.Contains(needle, StringComparison.OrdinalIgnoreCase)
                    && !(offer.SellerSku?.Contains(needle, StringComparison.OrdinalIgnoreCase) ?? false))
                {
                    continue;
                }
            }

            priceMap.TryGetValue(offer.OfferId, out var price);
            var stock = await _availability.GetAvailabilityAsync(offer.OfferId, cancellationToken);
            var available = stock?.Available ?? 0;
            rows.Add(new AdminMerchOfferCandidate(
                offer.OfferId,
                title,
                seller,
                price?.Amount ?? 0,
                price?.Currency ?? "IRR",
                available,
                available > 0));
        }

        var total = rows.Count;
        var page = rows.Skip(skip).Take(take).ToList();
        return new AdminMerchOfferCandidateResponse(page, total);
    }

    private async Task<IReadOnlyList<AdminMerchCampaignMemberDto>> EnrichMembersAsync(
        Guid campaignId,
        IReadOnlyList<MerchandisingCampaignMemberReference> members,
        CancellationToken cancellationToken)
    {
        if (members.Count == 0)
        {
            return Array.Empty<AdminMerchCampaignMemberDto>();
        }

        var offerIds = members.Select(m => m.SellerOfferId).ToArray();
        var offerMap = await TraceAsync(
            "Offer",
            "FindOffersBatchAsync",
            () => _offers.FindOffersBatchAsync(offerIds, cancellationToken));
        var variantIds = offerMap.Values.Select(o => o.CatalogVariantId).Distinct().ToArray();
        var variantTitles = await TraceAsync(
            "Catalog",
            "GetVariantTitlesAsync",
            () => _catalog.GetVariantTitlesAsync(variantIds, cancellationToken));
        var sellerIds = offerMap.Values.Select(o => o.SellerPartyId).Distinct().ToArray();
        var sellerName = await TraceAsync(
            "Party",
            "GetDisplayNamesAsync",
            () => _parties.GetDisplayNamesAsync(sellerIds, cancellationToken));
        var now = _clock.UtcNow;
        var basePrices = await TraceAsync(
            "Pricing",
            "ResolvePricesBatchAsync",
            () => _priceLookup.ResolvePricesBatchAsync(
                offerIds, "IR", SalesChannel.Marketplace, "IRR", now, cancellationToken));
        var campaignPrices = await TraceAsync(
            "Pricing",
            "ResolveCampaignPricesBatchAsync",
            () => _priceLookup.ResolveCampaignPricesBatchAsync(
                offerIds, campaignId, "IR", SalesChannel.Marketplace, "IRR", now, cancellationToken));

        var result = new List<AdminMerchCampaignMemberDto>(members.Count);
        foreach (var member in members.OrderBy(m => m.SortOrder).ThenBy(m => m.MembershipId))
        {
            if (!offerMap.TryGetValue(member.SellerOfferId, out var offer))
            {
                continue;
            }

            var title = variantTitles.TryGetValue(offer.CatalogVariantId, out var t) && !string.IsNullOrWhiteSpace(t) ? t : "کالا";
            var seller = sellerName.GetValueOrDefault(offer.SellerPartyId) ?? "فروشنده";
            basePrices.TryGetValue(member.SellerOfferId, out var baseQuote);
            campaignPrices.TryGetValue(member.SellerOfferId, out var campQuote);
            var stock = await _availability.GetAvailabilityAsync(member.SellerOfferId, cancellationToken);
            var available = stock?.Available ?? 0;
            result.Add(new AdminMerchCampaignMemberDto(
                member.SellerOfferId,
                member.SortOrder,
                title,
                seller,
                baseQuote?.Amount ?? 0,
                campQuote?.Amount,
                campQuote?.Currency ?? baseQuote?.Currency ?? "IRR",
                available,
                available > 0));
        }

        return result;
    }

    private static void ValidateWindow(DateTimeOffset startAt, DateTimeOffset? endAt)
    {
        if (endAt is { } end && end <= startAt)
        {
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
        }
    }

    private static void ValidateTranslations(IReadOnlyList<AdminMerchCampaignTranslationDto>? translations)
    {
        if (translations is null || translations.Count == 0 || translations.All(t => string.IsNullOrWhiteSpace(t.Title)))
        {
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
        }
    }

    private static string NormalizeLocale(string locale)
    {
        var raw = string.IsNullOrWhiteSpace(locale) ? "fa-IR" : locale.Trim();
        if (raw.Equals("fa", StringComparison.OrdinalIgnoreCase)) return "fa-IR";
        if (raw.Equals("en", StringComparison.OrdinalIgnoreCase)) return "en-US";
        return raw;
    }

    private static SalesChannel ParseChannel(string? channel)
    {
        if (string.IsNullOrWhiteSpace(channel))
        {
            return SalesChannel.Marketplace;
        }

        return Enum.TryParse<SalesChannel>(channel, true, out var parsed) ? parsed : SalesChannel.Marketplace;
    }

    private static string DeriveRuntime(
        MerchandisingCampaignLifecycleStatus lifecycle,
        DateTimeOffset startAt,
        DateTimeOffset? endAt,
        DateTimeOffset now)
    {
        if (lifecycle == MerchandisingCampaignLifecycleStatus.Draft) return "draft";
        if (lifecycle == MerchandisingCampaignLifecycleStatus.Archived) return "archived";
        if (startAt > now) return "scheduled";
        if (endAt is { } end && end <= now) return "expired";
        return "active";
    }

    /// <summary>
    /// فراخوانی هم‌فرآیند به ماژول مقصد را با canonical <see cref="IModuleCallTracer"/> تزئین می‌کند
    /// (بدون ActivitySource دوم و بدون payload/PII).
    /// </summary>
    private async Task<T> TraceAsync<T>(string targetModule, string operation, Func<Task<T>> action)
    {
        using var trace = _tracer.Begin("Promotion", targetModule, operation);
        try
        {
            var result = await action().ConfigureAwait(false);
            trace.SetOk();
            return result;
        }
        catch (Exception ex)
        {
            trace.SetError(ex);
            throw;
        }
    }
}
