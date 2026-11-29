namespace Tooba.Offer.Endpoints.Admin;

/// <summary>Single physical delete intent. ExpectedVersion is the offer's durable updated_at revision.</summary>
public sealed record OfferDeleteHttpRequest(string? ExpectedVersion, Guid? OperationId, Guid? SellerPartyId = null);

/// <summary>Bulk physical delete intent; every item is independently authorized and receipted.</summary>
public sealed record OfferBulkDeleteHttpRequest(IReadOnlyList<OfferBulkDeleteHttpItem>? Items);

/// <summary>One bulk item with its own expected revision and idempotency key.</summary>
public sealed record OfferBulkDeleteHttpItem(Guid OfferId, string? ExpectedVersion, Guid? OperationId, Guid? SellerPartyId = null);

/// <summary>Per-item durable outcome; mixed results are allowed in one bulk response.</summary>
public sealed record OfferDeleteHttpResult(Guid OfferId, string Status, string? ErrorCode, string? OperationId);

/// <summary>Bulk physical delete response with one durable result per deduplicated Offer.</summary>
/// <param name="Items">Per-item outcomes.</param>
public sealed record OfferBulkDeleteHttpResponse(IReadOnlyList<OfferDeleteHttpResult> Items);