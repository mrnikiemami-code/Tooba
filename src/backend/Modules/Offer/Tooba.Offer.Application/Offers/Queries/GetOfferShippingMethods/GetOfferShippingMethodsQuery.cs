using MediatR;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Results;
using Tooba.Fulfillment.Contracts.Shipping;
using Tooba.Localization.Contracts.Ports;
using Tooba.Offer.Application.Offers.Ports;
using Tooba.Offer.Application.Offers.ReadModels;
using Tooba.Offer.Application.Offers.Shipping;
using Tooba.Offer.Contracts.Dtos;
using Tooba.Shipping.Contracts.Authoring;

namespace Tooba.Offer.Application.Offers.Queries.GetOfferShippingMethods;

/// <summary>Reads the current selection and the published active eligible methods of one existing offer.</summary>
/// <param name="OfferId">Existing offer identity.</param>
/// <param name="LanguageCode">Active UI language code for the stored display name.</param>
public sealed record GetOfferShippingMethodsQuery(Guid OfferId, string? LanguageCode = null, int Page = 1, int PageSize = 100, string? Search = null, Guid? SellerPartyId = null)
    : IRequest<Result<OfferShippingMethodOptionsPage>>;

/// <summary>
/// Admin-only read orchestration; no write and no publication. The eligible list is bounded to the offer's
/// own trusted owner and real shipping type; an unresolved owner/type yields a true empty list, not an error.
/// </summary>
public sealed class GetOfferShippingMethodsHandler(
    IOfferStore store,
    IOfferShippingMethodStore shippingMethods,
    IShippingTypeReader shippingTypes,
    IOfferShippingMethodLookup methodCatalog,
    ICurrentEdition edition,
    ICurrentTenant tenant,
    ILanguageLookup? languages = null)
    : IRequestHandler<GetOfferShippingMethodsQuery, Result<OfferShippingMethodOptionsPage>>
{
    /// <inheritdoc />
    public async Task<Result<OfferShippingMethodOptionsPage>> Handle(
        GetOfferShippingMethodsQuery request,
        CancellationToken cancellationToken)
    {
        var offer = await store.GetByIdAsync(request.OfferId, cancellationToken);
        if (offer is null || (request.SellerPartyId is Guid sellerId && offer.SellerPartyId != sellerId))
        {
            return OfferReadModelComposer.NotFound<OfferShippingMethodOptionsPage>();
        }

        var responsibilities = offer.FulfillmentResponsibility is null
            ? (OfferFulfillmentResponsibility?)null
            : (OfferFulfillmentResponsibility)(int)offer.FulfillmentResponsibility.Value;
        var mode = offer.ShippingSelectionMode is null
            ? OfferShippingSelectionMode.Automatic
            : (OfferShippingSelectionMode)(int)offer.ShippingSelectionMode.Value;
        var selected = await shippingMethods.ListMethodIdsAsync(offer.OfferId, cancellationToken);

        var methods = await OfferShippingMethodOptionsReader.ListAsync(
            methodCatalog, shippingTypes, edition, tenant,
            responsibilities, offer.FulfillmentShippingTypeId, offer.SellerPartyId,
            request.LanguageCode, cancellationToken);

        // Sellers may read only their own persisted selection, never the platform candidate catalog.
        if (request.SellerPartyId is not null)
            methods = methods.Where(row => selected.Contains(row.MethodId)).ToArray();

        string? typeLabel = null;
        if (offer.FulfillmentShippingTypeId is Guid typeId)
        {
            var type = (await shippingTypes.GetByIdsAsync([typeId], cancellationToken))
                .SingleOrDefault(row => row.ShippingTypeId == typeId);
            if (type is not null)
            {
                var registry = languages is null ? [] : await languages.ListAsync(cancellationToken);
                var active = registry.Where(row => row.IsActive == true).ToArray();
                var language = active.FirstOrDefault(row => string.Equals(row.Code, request.LanguageCode, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(row.Culture, request.LanguageCode, StringComparison.OrdinalIgnoreCase));
                var fallback = active.FirstOrDefault(row => row.IsDefault);
                typeLabel = type.Translations.FirstOrDefault(row => row.LanguageId == language?.LanguageId)?.Name
                    ?? type.Translations.FirstOrDefault(row => row.LanguageId == fallback?.LanguageId)?.Name
                    ?? type.Code;
            }
        }
        return Result.Success(OfferShippingMethodOptionsReader.Page(
            responsibilities, offer.FulfillmentShippingTypeId, mode, selected, methods,
            request.Page, request.PageSize, request.Search, selected) with { ShippingTypeLabel = typeLabel });
    }
}

/// <summary>
/// Reads the published active eligible methods for a would-be offer (admin create surface, before an Offer
/// exists). No write; the owner is still derived from the trusted edition/tenant context and the selected real
/// seller of the offer being composed.
/// </summary>
/// <param name="Responsibility">Selected responsibility or <c>null</c>.</param>
/// <param name="ShippingTypeId">Selected real shipping type id or <c>null</c>.</param>
/// <param name="SellerPartyId">Selected selling party (the offer's own seller), or <c>null</c>.</param>
/// <param name="LanguageCode">Active UI language code for the stored display name.</param>
public sealed record ListOfferShippingMethodOptionsQuery(
    OfferFulfillmentResponsibility? Responsibility,
    Guid? ShippingTypeId,
    Guid? SellerPartyId,
    string? LanguageCode = null,
    int Page = 1, int PageSize = 100, string? Search = null,
    IReadOnlyList<Guid>? IncludeIds = null) : IRequest<Result<OfferShippingMethodOptionsPage>>;

/// <summary>Admin-only create-surface read of eligible methods; no persistence.</summary>
public sealed class ListOfferShippingMethodOptionsHandler(
    IShippingTypeReader shippingTypes,
    IOfferShippingMethodLookup methodCatalog,
    ICurrentEdition edition,
    ICurrentTenant tenant)
    : IRequestHandler<ListOfferShippingMethodOptionsQuery, Result<OfferShippingMethodOptionsPage>>
{
    /// <inheritdoc />
    public async Task<Result<OfferShippingMethodOptionsPage>> Handle(
        ListOfferShippingMethodOptionsQuery request,
        CancellationToken cancellationToken)
    {
        var methods = await OfferShippingMethodOptionsReader.ListAsync(
            methodCatalog, shippingTypes, edition, tenant,
            request.Responsibility, request.ShippingTypeId, request.SellerPartyId ?? Guid.Empty,
            request.LanguageCode, cancellationToken);

        return Result.Success(OfferShippingMethodOptionsReader.Page(
            request.Responsibility, request.ShippingTypeId, OfferShippingSelectionMode.Automatic, [],
            methods, request.Page, request.PageSize, request.Search, request.IncludeIds ?? []));
    }
}

/// <summary>
/// Shared read of eligible published methods; used by both the edit and create surfaces.
/// </summary>
internal static class OfferShippingMethodOptionsReader
{
    internal static OfferShippingMethodOptionsPage Page(
        OfferFulfillmentResponsibility? responsibility, Guid? typeId, OfferShippingSelectionMode mode,
        IReadOnlyList<Guid> selected, IReadOnlyList<OfferShippingMethodOption> methods,
        int page, int pageSize, string? search, IReadOnlyList<Guid> includeIds)
    {
        page = Math.Clamp(page, 1, 100_000);
        pageSize = Math.Clamp(pageSize, 1, 100);
        var term = search?.Trim();
        var filtered = string.IsNullOrEmpty(term) ? methods : methods.Where(row =>
            row.Label.Contains(term, StringComparison.OrdinalIgnoreCase)
            || row.ServiceCode.Contains(term, StringComparison.OrdinalIgnoreCase)
            || (row.OptionCode?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false)
            || (row.OptionCode is not null && $"{row.ServiceCode}:{row.OptionCode}".Contains(term, StringComparison.OrdinalIgnoreCase))).ToArray();
        var included = includeIds.ToHashSet();
        return new OfferShippingMethodOptionsPage(responsibility, typeId, mode, selected,
            filtered.Skip((page - 1) * pageSize).Take(pageSize).ToArray(), page, pageSize, filtered.Count,
            methods.Where(row => included.Contains(row.MethodId)).ToArray());
    }

    internal static async Task<IReadOnlyList<OfferShippingMethodOption>> ListAsync(
        IOfferShippingMethodLookup methodCatalog,
        IShippingTypeReader shippingTypes,
        ICurrentEdition edition,
        ICurrentTenant tenant,
        OfferFulfillmentResponsibility? responsibility,
        Guid? shippingTypeId,
        Guid sellerPartyId,
        string? languageCode,
        CancellationToken cancellationToken)
    {
        if (responsibility is null || shippingTypeId is not Guid typeId)
        {
            return [];
        }

        var types = await shippingTypes.GetByIdsAsync([typeId], cancellationToken);
        var type = types.SingleOrDefault(candidate => candidate.ShippingTypeId == typeId);
        if (type is null || !type.IsActive)
        {
            return [];
        }

        var owner = OfferShippingOwnerResolver.Resolve(edition, tenant, responsibility, sellerPartyId);
        if (owner is null)
        {
            return [];
        }

        var rows = await methodCatalog.ListAsync(
            new OfferShippingMethodQuery(
                owner.Value.Kind, owner.Value.TenantId, owner.Value.SellerPartyId, typeId, languageCode),
            cancellationToken);

        return rows
            .GroupBy(row => row.MethodId)
            .Select(group => group.First())
            .OrderBy(row => row.ServiceCode, StringComparer.Ordinal)
            .ThenBy(row => row.OptionCode, StringComparer.Ordinal)
            .ThenBy(row => row.MethodId)
            .Select(row => new OfferShippingMethodOption(
                row.MethodId,
                row.ServiceCode,
                row.OptionCode,
                row.Label))
            .ToArray();
    }
}
