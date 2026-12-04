using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Application.Promotions.Ports;

/// <summary>Draft operand admission via trusted commerce context and reference owners.</summary>
public interface IPromotionScalarReferenceAdmission
{
    Task RequireEligibleAsync(PromotionScalarOperands operands, Guid? actualOwnerSellerId, CancellationToken token);
}
