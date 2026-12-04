using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Application.Promotions.Ports;

public interface IPromotionReferenceSetAdmission
{
    Task RequireEligibleAsync(PromotionReferenceSetOperands operands, Guid? actualOwnerSellerId, CancellationToken token);
}
