using System.Text.Json;
using Tooba.BuildingBlocks;
using Tooba.Promotion.Domain.Aggregates;
using Tooba.Promotion.Infrastructure.CustomerAudience;
using Tooba.Promotion.Infrastructure.Persistence;

namespace Tooba.Promotion.Infrastructure.Directories;

internal static class FrozenAudience
{
    private sealed record Selection(Guid CampaignId, Guid SelectionSetId, Guid CriterionId, string Side, int MemberCount);
    private sealed record Audience(int Format, string? Definition, Selection[] Sets);

    internal static async Task<bool?> MatchAsync(Guid campaign, EligibilityHeader header, EligibilityInput input,
        ILookup<(Guid RevisionId, string Kind, Guid SelectionSetId), Guid> members)
    {
        try
        {
            var data = JsonSerializer.Deserialize<Audience>(header.Audience);
            if (data is not { Format: 1, Sets: not null } || data.Sets.Any(s => s is null
                || s.CampaignId != campaign || s.SelectionSetId == Guid.Empty || s.MemberCount < 0)) return null;
            if (data.Definition is null) return data.Sets.Length == 0 ? true : null;
            var tree = CampaignCustomerTargetingPolicy.ReadValidated(data.Definition);
            var sets = data.Sets.ToDictionary(x => (x.CriterionId, x.Side));
            if (data.Sets.Any(s => !tree.Nodes.Any(n => n.Kind == "direct_customer"
                && n.Side == s.Side && n.Id == s.CriterionId))) return null;
            var leaves = CampaignCustomerTargetingPolicy.RelevantLeaves(tree);
            if (leaves.Count == 0) return tree.Mode == "all";
            if (input.CustomerUserId is not Guid user || user == Guid.Empty) return null;
            if (tree.Mode == "selected" && tree.Nodes.Any(n => n.Side == "include" && n.Kind == "group"
                && !tree.Nodes.Any(child => child.ParentId == n.Id))) return null;
            var proven = new Dictionary<Guid, bool>();
            foreach (var leaf in leaves)
            {
                if (leaf.Kind == "direct_customer")
                {
                    if (!sets.TryGetValue((leaf.Id, leaf.Side), out var selection)) return null;
                    if (selection.MemberCount == 0)
                    {
                        if (leaf.Side == "include") return null;
                        proven[leaf.Id] = leaf.Operator == "not_in";
                    }
                    else proven[leaf.Id] = members[(header.RevisionId, "customer", selection.SelectionSetId)].Contains(user);
                }
                else
                {
                    if (!input.AudienceFacts.TryGetValue(leaf.Id, out var fact) || fact is not bool known) return null;
                    proven[leaf.Id] = known;
                }
            }
            Task<bool> Probe(CampaignCustomerTreeNode leaf) => Task.FromResult(proven[leaf.Id]);
            if (await CampaignCustomerTargetingPolicy.EvaluateExcludeAsync(tree, Probe)) return false;
            return tree.Mode == "all" || await CampaignCustomerTargetingPolicy.EvaluateIncludeAsync(
                tree, CampaignCustomerTargetingPolicy.IncludeRoot(tree).Id, Probe);
        }
        catch (JsonException) { return null; }
        catch (ContractOperationException) { return null; }
        catch (ArgumentException) { return null; }
    }
}
