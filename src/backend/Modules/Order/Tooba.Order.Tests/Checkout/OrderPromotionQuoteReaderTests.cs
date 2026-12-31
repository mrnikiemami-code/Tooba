using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Results;
using Tooba.Order.Application.Checkout.Process;
using Tooba.Promotion.Contracts.Checkout.V2;
using Xunit;

namespace Tooba.Order.Tests.Checkout;

public sealed class OrderPromotionQuoteReaderTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UnixEpoch.AddDays(1);

    private static (OrderQuoteOwnerCapture Owner, CheckoutAssessmentRequest Request, PromotionQuoteProposal Proposal) Fixture()
    {
        var cart = Guid.NewGuid();
        var seller = Guid.NewGuid();
        var method = Guid.NewGuid();
        var line = Guid.NewGuid();
        var price = Guid.NewGuid();
        var group = Guid.NewGuid();
        var benefit = Guid.NewGuid();
        var owner = new OrderQuoteOwnerCapture(cart, 7, "IRR", 0, 2, method,
            [new(line, seller, price, 2m, 0, 100)], [new(group, seller, 2, [line], 20)], []);
        var request = new CheckoutAssessmentRequest(cart, 7, Payment: new("IRR", method), ShippingSelectionRevision: 2);
        var identity = new PromotionQuoteIdentity(cart, 7, "IRR", 0, 1, new string('a', 64), 1,
            new string('b', 64), new string('c', 64), Now, Now.AddMinutes(5), 2, method);
        var proposal = new PromotionQuoteProposal(identity, Guid.NewGuid(), Guid.NewGuid(), 1, new string('d', 64),
            [new(line, seller, price, 2m, 0, 100, 90, [new(benefit, 2, 2, 100, 10, 90)])],
            [new(group, seller, 2, [line], 20, 15, [new(benefit, 5)])], [], [],
            [new(benefit, 7, null)], 100, 90, 20, 15);
        return (owner, request, proposal);
    }

    [Fact]
    public async Task Uses_one_cart_quote_and_reconciles_line_and_group_allocations_without_deferred_award_discount()
    {
        var (owner, request, proposal) = Fixture();
        var port = new QuotePort(PromotionQuoteOutcome.Quoted(proposal));
        var result = await new OrderPromotionQuoteReader(port).ReadAsync(request, owner, Now, default);
        Assert.True(result.IsSuccess);
        Assert.Equal(PromotionQuoteStatus.Quoted, result.Value.Status);
        Assert.Equal(1, port.Calls);
        Assert.Same(request, port.Request);
        Assert.Equal(90L, result.Value.Proposal!.MerchandiseNetMinor);
        Assert.Equal(15L, result.Value.Proposal!.ShippingNetMinor);
    }

    [Theory]
    [InlineData("line")]
    [InlineData("shipping")]
    [InlineData("total")]
    [InlineData("payment")]
    [InlineData("expired")]
    public async Task Rejects_changed_owner_material_and_never_returns_a_partial_money_projection(string change)
    {
        var (owner, request, proposal) = Fixture();
        proposal = change switch
        {
            "line" => proposal with { Lines = [proposal.Lines[0] with { PriceId = Guid.NewGuid() }] },
            "shipping" => proposal with { ShippingGroups = [proposal.ShippingGroups[0] with { SelectionRevision = 3 }] },
            "total" => proposal with { MerchandiseNetMinor = 83 },
            "payment" => proposal with { Identity = proposal.Identity with { PaymentMethodId = Guid.NewGuid() } },
            _ => proposal with { Identity = proposal.Identity with { ValidUntil = Now } }
        };
        var port = new QuotePort(PromotionQuoteOutcome.Quoted(proposal));
        var result = await new OrderPromotionQuoteReader(port).ReadAsync(request, owner, Now, default);
        Assert.Equal(PromotionQuoteStatus.RepriceRequired, result.Value.Status);
        Assert.Null(result.Value.Proposal);
        Assert.Equal(1, port.Calls);
    }

    [Fact]
    public async Task Rejects_incomplete_partition_and_stale_request_before_calling_promotion()
    {
        var (owner, request, proposal) = Fixture();
        var port = new QuotePort(PromotionQuoteOutcome.Quoted(proposal));
        var reader = new OrderPromotionQuoteReader(port);
        var incomplete = await reader.ReadAsync(request, owner with { ShippingGroups = [] }, Now, default);
        var stale = await reader.ReadAsync(request with { ExpectedCartVersion = 8 }, owner, Now, default);
        Assert.Equal(PromotionQuoteStatus.IncompleteFacts, incomplete.Value.Status);
        Assert.Equal(PromotionQuoteStatus.RepriceRequired, stale.Value.Status);
        Assert.Equal(0, port.Calls);
    }

    [Fact]
    public async Task Complete_no_eligible_is_distinct_from_missing_or_blocked_economics()
    {
        var (owner, request, proposal) = Fixture();
        var port = new QuotePort(PromotionQuoteOutcome.NoEligible(proposal.Identity));
        var result = await new OrderPromotionQuoteReader(port).ReadAsync(request, owner, Now, default);
        Assert.Equal(PromotionQuoteStatus.NoEligible, result.Value.Status);
        Assert.Null(result.Value.Proposal);
        var blocked = await new OrderPromotionQuoteReader(new QuotePort(PromotionQuoteOutcome.Blocked()))
            .ReadAsync(request, owner, Now, default);
        Assert.Equal(PromotionQuoteStatus.PolicyBlocked, blocked.Value.Status);
        Assert.Null(blocked.Value.Identity);
    }

    [Fact]
    public async Task Reconciles_fractional_lines_at_owner_price_group_level_not_independent_line_rounding()
    {
        var (owner, request, proposal) = Fixture();
        var a = owner.Lines[0] with { Quantity = 0.5m, QuantityPrecision = 1, OriginalMinor = 1, ExactOriginalMinor = 0.5m };
        var b = a with { LineId = Guid.NewGuid() };
        owner = owner with { Lines = [a, b], OwnerRounding = QuantityRoundingMode.Nearest,
            ShippingGroups = [owner.ShippingGroups[0] with { PaidLineIds = [a.LineId, b.LineId] }] };
        var line = proposal.Lines[0] with { Quantity = 0.5m, QuantityPrecision = 1,
            OriginalMinor = 1, RemainingMinor = 1, Awards = [] };
        proposal = proposal with { Lines = [line, line with { LineId = b.LineId, OriginalMinor = 0, RemainingMinor = 0 }],
            ShippingGroups = [proposal.ShippingGroups[0] with { PaidLineIds = [a.LineId, b.LineId] }],
            MerchandiseOriginalMinor = 1, MerchandiseNetMinor = 1 };
        var correct = await new OrderPromotionQuoteReader(new QuotePort(PromotionQuoteOutcome.Quoted(proposal)))
            .ReadAsync(request, owner, Now, default);
        Assert.Equal(PromotionQuoteStatus.Quoted, correct.Value.Status);
        var inflated = proposal with { Lines = [line, line with { LineId = b.LineId }],
            MerchandiseOriginalMinor = 2, MerchandiseNetMinor = 2 };
        var forged = await new OrderPromotionQuoteReader(new QuotePort(PromotionQuoteOutcome.Quoted(inflated)))
            .ReadAsync(request, owner, Now, default);
        Assert.Equal(PromotionQuoteStatus.RepriceRequired, forged.Value.Status);
    }

    [Fact]
    public async Task Waiting_for_shipping_permits_diagnostic_but_never_a_monetary_proposal()
    {
        var (owner, request, proposal) = Fixture();
        owner = owner with { ShippingGroups = [], ShippingSelectionRevision = null, AwaitingShipping = true };
        request = request with { ShippingSelectionRevision = null };
        proposal = proposal with { Identity = proposal.Identity with { ShippingSelectionRevision = null } };
        var port = new QuotePort(PromotionQuoteOutcome.Quoted(proposal));
        var result = await new OrderPromotionQuoteReader(port).ReadAsync(request, owner, Now, default);
        Assert.Equal(PromotionQuoteStatus.IncompleteFacts, result.Value.Status);
        Assert.Null(result.Value.Proposal);
        Assert.Equal(1, port.Calls);
    }

    private sealed class QuotePort(PromotionQuoteOutcome outcome) : IPromotionQuoteV2
    {
        public int Calls { get; private set; }
        public CheckoutAssessmentRequest? Request { get; private set; }
        public Task<Result<PromotionQuoteOutcome>> QuoteCartAsync(CheckoutAssessmentRequest request, CancellationToken token)
        {
            Calls++;
            Request = request;
            return Task.FromResult(Result.Success(outcome));
        }
    }
}
