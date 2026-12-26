using System.Text.Json;
using Tooba.BuildingBlocks;
using Tooba.Promotion.Contracts.Errors;

namespace Tooba.Promotion.Domain.Aggregates;

/// <summary>Compact authored tree; direct customer identities live only in selection sets, never in this tree.</summary>
public sealed record CampaignCustomerTreeNode(Guid Id, Guid? ParentId, string Side, int SortOrder, string Kind, string Operator);

/// <summary>Campaign audience mode and separate include/exclude tree topology.</summary>
public sealed record CampaignCustomerTreeDefinition(string Mode, IReadOnlyList<CampaignCustomerTreeNode> Nodes);

/// <summary>Campaign-owned durable definition. This is draft authoring, not executable eligibility.</summary>
public sealed class CampaignCustomerTargetTree
{
    private CampaignCustomerTargetTree() { }
    /// <summary>Owning campaign.</summary>
    public Guid CampaignId { get; private set; }
    /// <summary>Bounded serialized tree topology; no selected customer IDs or fake membership references.</summary>
    public string DefinitionJson { get; private set; } = "";

    /// <summary>Maximum topology size follows the existing rule-authoring node budget.</summary>
    public const int MaximumNodes = 256;

    // Persisted shape mirrors the admin wire model (camelCase); reads stay case-insensitive so trees
    // written before this contract are reopened without loss.
    private static readonly JsonSerializerOptions Serializer = new(JsonSerializerDefaults.Web);

    /// <summary>Validate and freeze a tree before any database operation.</summary>
    public static CampaignCustomerTreeDefinition Validate(CampaignCustomerTreeDefinition input)
    {
        if (input is null || input.Mode is not ("all" or "selected") || input.Nodes is null
            || input.Nodes.Count is < 2 or > MaximumNodes) Invalid();
        var nodes = input!.Nodes.ToArray();
        if (nodes.Length is < 2 or > MaximumNodes || nodes.Any(n => n is null || n.Id == Guid.Empty
            || n.ParentId == Guid.Empty || n.SortOrder < 0 || n.Side is not ("include" or "exclude"))
            || nodes.Select(n => n.Id).Distinct().Count() != nodes.Length) Invalid();
        var byId = nodes.ToDictionary(n => n.Id);
        var roots = nodes.Where(n => n.ParentId is null).ToArray();
        if (roots.Length != 2 || roots.Count(n => n.Side == "include") != 1 || roots.Count(n => n.Side == "exclude") != 1
            || roots.Any(n => n.Kind != "group" || n.SortOrder != 0)
            || roots.Single(n => n.Side == "exclude").Operator != "any") Invalid();
        foreach (var node in nodes)
        {
            var children = nodes.Where(n => n.ParentId == node.Id).ToArray();
            if (children.Select(n => n.SortOrder).Distinct().Count() != children.Length) Invalid();
            if (node.Kind == "group")
            {
                if (node.Operator is not ("all" or "any" or "not") || (node.Operator == "not" && children.Length > 1)
                    || (node.Side == "exclude" && node.ParentId is not null)) Invalid();
            }
            else if (node.Kind is not ("direct_customer" or "membership_level" or "customer_group")
                || node.Operator is not ("in" or "not_in") || node.ParentId is null || children.Length != 0) Invalid();

            // Follow the parent chain to its root; reject missing parent, cross-side, cycles and depth > 8.
            var current = node;
            var depth = 1;
            var visited = new HashSet<Guid> { node.Id };
            while (current.ParentId is { } parentId)
            {
                if (!byId.TryGetValue(parentId, out var parent) || parent.Side != node.Side
                    || parent.Kind != "group" || !visited.Add(parentId) || ++depth > 8) Invalid();
                current = parent!;
            }
        }
        return new CampaignCustomerTreeDefinition(input.Mode, nodes.OrderBy(n => n.Side, StringComparer.Ordinal)
            .ThenBy(n => n.ParentId).ThenBy(n => n.SortOrder).ThenBy(n => n.Id).ToArray());
    }

    /// <summary>Creates a durable tree for an existing campaign.</summary>
    public static CampaignCustomerTargetTree Create(Guid campaignId, CampaignCustomerTreeDefinition input)
    {
        if (campaignId == Guid.Empty) Invalid();
        return new CampaignCustomerTargetTree { CampaignId = campaignId, DefinitionJson = JsonSerializer.Serialize(Validate(input), Serializer) };
    }

    /// <summary>Replaces only topology; callers must protect existing selection-set references.</summary>
    public void Replace(CampaignCustomerTreeDefinition input) =>
        DefinitionJson = JsonSerializer.Serialize(Validate(input), Serializer);

    /// <summary>Returns a bounded validated copy of the persisted tree.</summary>
    public CampaignCustomerTreeDefinition Read() =>
        Validate(JsonSerializer.Deserialize<CampaignCustomerTreeDefinition>(DefinitionJson, Serializer)!);

    /// <summary>Direct criterion must belong to the requested side in this persisted campaign tree.</summary>
    public void RequireDirectCriterion(string side, Guid criterionId)
    {
        if (!Read().Nodes.Any(n => n.Id == criterionId && n.Side == side && n.Kind == "direct_customer"))
            throw new ContractOperationException(PromotionErrorCodes.Missing);
    }

    /// <summary>A temporary, revision-bound draft edit may stage a new ID, never an existing node of another kind or side.</summary>
    public void RequireEditableDirectCriterion(string side, Guid criterionId)
    {
        if (criterionId == Guid.Empty || side is not ("include" or "exclude")) Invalid();
        if (Read().Nodes.Any(n => n.Id == criterionId)) RequireDirectCriterion(side, criterionId);
    }

    /// <summary>Membership criterion must be a membership_level or customer_group leaf on the requested side.</summary>
    public void RequireMembershipCriterion(string kind, string side, Guid criterionId)
    {
        if (kind is not (MembershipLevelKind or CustomerGroupKind) || criterionId == Guid.Empty
            || side is not ("include" or "exclude"))
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
        if (!Read().Nodes.Any(n => n.Id == criterionId && n.Side == side && n.Kind == kind))
            throw new ContractOperationException(PromotionErrorCodes.Missing);
    }

    /// <summary>Authored tokens for owner classifications Promotion targets by reference; no foreign types.</summary>
    public const string MembershipLevelKind = "membership_level";
    /// <summary>Authored token for customer-group classification leaves.</summary>
    public const string CustomerGroupKind = "customer_group";

    private static void Invalid() => throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
}
