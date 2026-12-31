using Tooba.BuildingBlocks;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Application.Promotions.Queries;
using Tooba.Promotion.Application.Validation;
using Tooba.Promotion.Contracts.Checkout.V2;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Infrastructure.Directories;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed class PromotionHypotheticalScenarioTests
{
    private static readonly DateTimeOffset At = new(2027, 1, 2, 3, 4, 5, TimeSpan.Zero);
    private static readonly string Terms = new('a', 64);

    [Fact]
    public void Scenario_key_binds_exact_revision_actor_scope_mode_and_hypothetical_time()
    {
        var scope = new CampaignPolicyScope("test", ToobaEdition.SingleStore, "tenant-a", Guid.NewGuid(), "IR");
        var actor = Guid.NewGuid();
        var snapshot = new CampaignContractSnapshot(Guid.NewGuid(), null, "scenario", At, null, 7,
            Guid.NewGuid(), 2, 1, CampaignContractLifecycles.Draft, "IR", "IRR", null, Terms,
            null, null, null, null, null, null, null, null, [], []);
        var input = new CampaignHypotheticalScenarioInput(Guid.NewGuid(), At);
        string Key(CampaignPolicyScope ns, Guid who, CampaignContractSnapshot revision,
            CampaignHypotheticalScenarioInput scenario, int channel = 0) =>
            PromotionHypotheticalScenarioReader.Fingerprint(ns, who, channel, revision, scenario,
                new(new(100_000, 1_000_000)), default);
        var key = Key(scope, actor, snapshot, input);
        Assert.NotEqual(key, Key(scope with { TenantId = "tenant-b" }, actor, snapshot, input));
        Assert.NotEqual(key, Key(scope, Guid.NewGuid(), snapshot, input));
        Assert.NotEqual(key, Key(scope, actor, snapshot with { CampaignRevision = 8 }, input));
        Assert.NotEqual(key, Key(scope, actor, snapshot with { RevisionNumber = 3 }, input));
        Assert.NotEqual(key, Key(scope, actor, snapshot with { Lifecycle = CampaignContractLifecycles.Active }, input));
        Assert.NotEqual(key, Key(scope, actor, snapshot, input with { ScenarioId = Guid.NewGuid() }));
        Assert.NotEqual(key, Key(scope, actor, snapshot, input with { EvaluatedAt = At.AddTicks(10) }));
        Assert.NotEqual(key, Key(scope, actor, snapshot, input, 1));
    }

    [Fact]
    public void Scenario_result_is_current_only_inside_the_intersected_owner_window()
    {
        var result = new CampaignHypotheticalScenarioRead(CampaignCompositionStatus.Evaluated,
            ValidFrom: At, ValidUntil: At.AddMinutes(1));
        Assert.False(result.IsCurrent(At.AddTicks(-1)));
        Assert.True(result.IsCurrent(At));
        Assert.True(result.IsCurrent(At.AddMinutes(1).AddTicks(-1)));
        Assert.False(result.IsCurrent(At.AddMinutes(1)));
        Assert.False((result with { ValidUntil = null }).IsCurrent(At));
    }

    [Fact]
    public void Simulator_input_cannot_mix_owner_scenario_and_live_cart()
    {
        var scenario = new CampaignHypotheticalScenarioInput(Guid.NewGuid(), At);
        var cart = new CheckoutAssessmentRequest(Guid.NewGuid(), 1);
        var input = new CampaignSimulatorRequest("hypothetical", Guid.NewGuid(), 1, Terms, Scenario: scenario);
        var validator = new SimulatePromotionCampaignQueryValidator();
        bool Valid(CampaignSimulatorRequest request) => validator.Validate(new SimulatePromotionCampaignQuery(null!, request)).IsValid;
        Assert.True(Valid(input));
        Assert.False(Valid(input with { Cart = cart }));
        Assert.False(Valid(input with { Scenario = null }));
        Assert.False(Valid(input with { Scenario = scenario with { EvaluatedAt = At.AddTicks(1) } }));
        Assert.False(Valid(input with { Scenario = scenario with { EvaluatedAt = At.ToOffset(TimeSpan.FromHours(3)) } }));
        Assert.True(Valid(input with { Mode = "actual-cart", Cart = cart, Scenario = null }));
        Assert.False(Valid(input with { Mode = "actual-cart", Cart = cart }));
    }
}
