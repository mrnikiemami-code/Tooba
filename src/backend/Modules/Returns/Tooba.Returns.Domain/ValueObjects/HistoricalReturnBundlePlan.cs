using System.Text.Json;

namespace Tooba.Returns.Domain.ValueObjects;

/// <summary>One actual original component reservation. Native quantity is the TOTAL accepted checkout hold,
/// not the mutable catalog's quantity per present-day package.</summary>
public sealed record HistoricalReturnBundleComponent(Guid ComponentId, Guid OfferId, Guid VariantId,
    Guid SupplierPartyId, Guid UnitOfMeasureId, int Scale, long Step, long OriginalNativeQuantity,
    Guid InventoryReservationId, string InventoryReceiptReference);

/// <summary>Operator-observed component identity, native quantity, and actual inspection condition.
/// The operator supplies no substitute Offer or stock reservation.</summary>
public sealed record HistoricalBundleObservedComponent(Guid ComponentId, long QuantityScaled, int Scale,
    ReturnItemCondition Condition);

/// <summary>Owner-derived component requirement for the inspection UI, without private stock receipt or reservation IDs.</summary>
public sealed record HistoricalBundleComponentRequirement(Guid ComponentId, Guid OfferId, Guid VariantId,
    Guid UnitOfMeasureId, int Scale, long Step, long QuantityScaled);

/// <summary>Fixed original whole-package binding with distinct actual component reservations.
/// This supported policy never allocates parent stock or independent component buyer money.</summary>
public sealed record HistoricalReturnBundlePlan(Guid BundleId, long Revision, string CompositionFingerprint,
    IReadOnlyList<HistoricalReturnBundleComponent> Components)
{
    /// <summary>Derive exact complete component quantities under the original integer package quantity.
    /// A fractional component native unit or step mismatch refuses the whole package.</summary>
    public IReadOnlyList<HistoricalBundleObservedComponent> Expected(long originalPackages, long packages,
        ReturnItemCondition condition)
    {
        if (BundleId == Guid.Empty || Revision <= 0 || string.IsNullOrWhiteSpace(CompositionFingerprint) ||
            Components is not { Count: > 0 and <= 256 } || originalPackages <= 0 || packages <= 0 ||
            packages > originalPackages || condition is not (ReturnItemCondition.Usable or ReturnItemCondition.Damaged) ||
            Components.Select(x => x.ComponentId).Distinct().Count() != Components.Count ||
            Components.Select(x => x.InventoryReservationId).Distinct().Count() != Components.Count)
            throw new ArgumentException("returns.history.bundle");
        var rows = new List<HistoricalBundleObservedComponent>();
        foreach (var component in Components.OrderBy(x => x.ComponentId))
        {
            if (component.ComponentId == Guid.Empty || component.OfferId == Guid.Empty || component.VariantId == Guid.Empty ||
                component.SupplierPartyId == Guid.Empty || component.UnitOfMeasureId == Guid.Empty ||
                component.Scale is < 0 or > 6 || component.Step <= 0 || component.OriginalNativeQuantity <= 0 ||
                component.InventoryReservationId == Guid.Empty || string.IsNullOrWhiteSpace(component.InventoryReceiptReference) ||
                component.OriginalNativeQuantity % originalPackages != 0)
                throw new ArgumentException("returns.history.bundle_component");
            var perPackage = component.OriginalNativeQuantity / originalPackages;
            if (perPackage <= 0 || perPackage % component.Step != 0)
                throw new ArgumentException("returns.history.bundle_component_step");
            rows.Add(new(component.ComponentId, checked(perPackage * packages), component.Scale, condition));
        }
        return rows;
    }

    /// <summary>Read-side exact required component quantities of the requested complete packages.</summary>
    public IReadOnlyList<HistoricalBundleComponentRequirement> Requirements(long originalPackages, long packages)
    {
        var quantities = Expected(originalPackages, packages, ReturnItemCondition.Usable).ToDictionary(x => x.ComponentId);
        return Components.OrderBy(x => x.ComponentId).Select(x => new HistoricalBundleComponentRequirement(x.ComponentId,
            x.OfferId, x.VariantId, x.UnitOfMeasureId, x.Scale, x.Step, quantities[x.ComponentId].QuantityScaled)).ToArray();
    }

    /// <summary>Canonical exact observed whole-package vector. A mixed-condition package, omitted component,
    /// duplicate component or substitution is not a complete usable/damaged package under this approved policy.</summary>
    public string EncodeInspection(long originalPackages, long packages, ReturnItemCondition condition,
        IReadOnlyList<HistoricalBundleObservedComponent>? observed)
    {
        var expected = Expected(originalPackages, packages, condition);
        if (observed is null || observed.Count != expected.Count ||
            !observed.OrderBy(x => x.ComponentId).SequenceEqual(expected))
            throw new ArgumentException("returns.history.bundle_inspection");
        return JsonSerializer.Serialize(expected);
    }

    /// <summary>Verify the persisted observation rather than treating a parent quantity as component proof.</summary>
    public bool VerifyInspection(long originalPackages, long packages, ReturnItemCondition condition, string? evidence)
    {
        if (evidence is not { Length: > 0 and <= 65536 }) return false;
        try
        {
            var rows = JsonSerializer.Deserialize<HistoricalBundleObservedComponent[]>(evidence);
            return evidence == EncodeInspection(originalPackages, packages, condition, rows);
        }
        catch (Exception ex) when (ex is ArgumentException or JsonException or OverflowException or NullReferenceException)
        { return false; }
    }
}
