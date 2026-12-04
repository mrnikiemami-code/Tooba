namespace Tooba.Fulfillment.Contracts.Shipping;

/// <summary>Exact active canonical method-code admission, not checkout eligibility or rate authority.</summary>
public interface IShippingMethodReferenceLookup
{
    Task<IReadOnlyList<string>> ResolveActiveAsync(string[] codes, CancellationToken cancellationToken);
}
