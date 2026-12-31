using System.Text.Json;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Results;
using Tooba.Promotion.Application.Promotions.Commands;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Application.Validation;
using Tooba.Promotion.Contracts.Checkout.V2;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Endpoints.Storefront;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed class PromotionCouponApplyContractTests
{
    [Fact]
    public void Body_accepts_secret_once_and_body_command_and_receipt_do_not_echo_it()
    {
        var cart = Guid.NewGuid();
        const string secret = "private-test-code";
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        var payload = JsonSerializer.Serialize(new { cartId = cart, expectedCartVersion = 7, code = secret });
        var body = JsonSerializer.Deserialize<ApplyPromotionCouponBody>(payload, options)!;
        var command = body.ToCommand();
        Assert.Equal(cart, command.CartId);
        Assert.Equal(7, command.ExpectedCartVersion);
        Assert.Equal(secret, command.Code);
        Assert.DoesNotContain(secret, body.ToString()!);
        Assert.DoesNotContain(secret, JsonSerializer.Serialize(body, options));
        Assert.DoesNotContain(secret, command.ToString());
        Assert.DoesNotContain(secret, JsonSerializer.Serialize(command, options));
        var reference = Guid.NewGuid();
        var receipt = new PromotionCouponApplyReceipt(reference, DateTimeOffset.UnixEpoch.AddMinutes(1));
        Assert.DoesNotContain(reference.ToString(), receipt.ToString());
        Assert.DoesNotContain(secret, JsonSerializer.Serialize(receipt, options));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("bad code")]
    public async Task Malformed_code_is_not_a_transport_shortcut_around_owner_rate_check(string? code)
    {
        var locator = Guid.NewGuid();
        var command = new ApplyPromotionCouponCommand(locator, 7, code);
        var validator = new ApplyPromotionCouponCommandValidator();
        Assert.True(validator.Validate(command).IsValid);
        Assert.False(validator.Validate(command with { CartId = Guid.Empty }).IsValid);
        Assert.False(validator.Validate(command with { ExpectedCartVersion = 0 }).IsValid);
        var owner = new RecordingOwner();
        var response = await new ApplyPromotionCouponCommandHandler(owner).Handle(command, CancellationToken.None);
        Assert.True(response.IsFailure);
        Assert.Equal(1, owner.Calls);
        Assert.Equal(locator, owner.Cart);
        Assert.Equal(code, owner.Code);
    }

    private sealed class RecordingOwner : IPromotionCouponApplyOperation
    {
        internal int Calls { get; private set; }
        internal Guid Cart { get; private set; }
        internal string? Code { get; private set; }
        public Task<Result<PromotionCouponApplyReceipt>> ApplyAsync(Guid cartId, int expectedCartVersion, string? code,
            CancellationToken token)
        {
            Calls++;
            Cart = cartId;
            Code = code;
            return Task.FromResult(Result.Failure<PromotionCouponApplyReceipt>(
                new SemanticError(PromotionErrorCodes.CheckoutV2Unavailable)));
        }
    }
}
