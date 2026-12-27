using FluentValidation;
using Tooba.Promotion.Application.Promotions.Commands;
using Tooba.Promotion.Application.Promotions.Queries;

namespace Tooba.Promotion.Application.Validation;

public sealed class CreatePromotionCampaignDraftCommandValidator : CampaignCustomerRequestValidator<CreatePromotionCampaignDraftCommand>
{
    public CreatePromotionCampaignDraftCommandValidator()
    {
        RuleFor(x => x.AuthorizedOwnerSellerId).Must(id => id != Guid.Empty).WithErrorCode(InvalidInput);
        RuleFor(x => x.Name).NotEmpty().MaximumLength(256).WithErrorCode(InvalidInput);
        RuleFor(x => x.EffectiveFrom).NotEmpty().WithErrorCode(InvalidInput);
    }
}

public sealed class GetPromotionCampaignDraftQueryValidator : CampaignCustomerRequestValidator<GetPromotionCampaignDraftQuery>
{
    public GetPromotionCampaignDraftQueryValidator() =>
        RuleFor(x => x.Scope).Must(s => s is not null && s.CampaignId != Guid.Empty && s.CallerSellerId != Guid.Empty)
            .WithErrorCode(InvalidInput);
}

public sealed class ListPromotionCampaignDraftsQueryValidator : CampaignCustomerRequestValidator<ListPromotionCampaignDraftsQuery>
{
    public ListPromotionCampaignDraftsQueryValidator()
    {
        RuleFor(x => x.AuthorizedOwnerSellerId).Must(id => id != Guid.Empty).WithErrorCode(InvalidInput);
        RuleFor(x => x.AuthorizedOwnerSellerId).Null().When(x => x.SellerOwnedOnly).WithErrorCode(InvalidInput);
        RuleFor(x => x.Page).InclusiveBetween(1, 100000).WithErrorCode(InvalidInput);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 20).WithErrorCode(InvalidInput);
    }
}

public sealed class QueryPromotionCampaignGridValidator : CampaignCustomerRequestValidator<QueryPromotionCampaignGrid>
{
    public QueryPromotionCampaignGridValidator()
    {
        RuleFor(x => x.AuthorizedOwnerSellerId).Must(id => id != Guid.Empty).WithErrorCode(InvalidInput);
        RuleFor(x => x.AuthorizedOwnerSellerId).Null().When(x => x.SellerOwnedOnly).WithErrorCode(InvalidInput);
        RuleFor(x => x.Culture).NotEmpty().MaximumLength(32).WithErrorCode(InvalidInput);
        RuleFor(x => x.Query).NotNull().WithErrorCode(InvalidInput);
        RuleFor(x => x.Query.Page).InclusiveBetween(1, 100000).When(x => x.Query is not null).WithErrorCode(InvalidInput);
        RuleFor(x => x.Query.PageSize).InclusiveBetween(1, 20).When(x => x.Query is not null).WithErrorCode(InvalidInput);
    }
}
