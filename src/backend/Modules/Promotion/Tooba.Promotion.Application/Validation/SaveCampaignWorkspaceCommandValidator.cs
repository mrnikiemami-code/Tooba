using FluentValidation;
using Tooba.Promotion.Application.Promotions.Commands;

namespace Tooba.Promotion.Application.Validation;

/// <summary>Transport-level input bounds; owning domain/store operations revalidate every reference.</summary>
public sealed class SaveCampaignWorkspaceCommandValidator : CampaignCustomerRequestValidator<SaveCampaignWorkspaceCommand>
{
    public SaveCampaignWorkspaceCommandValidator()
    {
        RuleFor(x => x.Scope).Must(s => s is not null && s.Campaign is not null && s.ActorUserId != Guid.Empty
            && s.Campaign.CampaignId != Guid.Empty && s.Campaign.CallerSellerId != Guid.Empty
            && s.Campaign.OwnerSellerId != Guid.Empty).WithErrorCode(InvalidInput);
        RuleFor(x => x.Grant).NotNull().WithErrorCode(InvalidInput);
        RuleFor(x => x.Input).NotNull().WithErrorCode(InvalidInput);
        When(x => x.Input is not null, () =>
        {
            RuleFor(x => x.Input.ExpectedRevision).GreaterThan(0).WithErrorCode(InvalidInput);
            RuleFor(x => x.Input.Name).NotEmpty().MaximumLength(256).WithErrorCode(InvalidInput);
            RuleFor(x => x.Input.Document).NotNull().WithErrorCode(InvalidInput);
            RuleFor(x => x.Input.CustomerTree).NotNull().WithErrorCode(InvalidInput);
            RuleFor(x => x.Input.OpenedCustomerSets).NotNull().WithErrorCode(InvalidInput);
            RuleFor(x => x.Input.CustomerSelections).NotNull().WithErrorCode(InvalidInput);
            RuleFor(x => x.Input.Rule).NotNull().WithErrorCode(InvalidInput);
            RuleFor(x => x.Input.Market).Must(m => m is null || (m.Length is > 0 and <= 16 && m == m.Trim()))
                .WithErrorCode(InvalidInput);
            RuleFor(x => x.Input.Profile!.Description).MaximumLength(2000)
                .When(x => x.Input?.Profile?.Description is not null).WithErrorCode(InvalidInput);
        });
    }
}
