using FluentValidation;
using Tooba.Promotion.Application.Promotions.Commands;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Application.Promotions.Queries;

namespace Tooba.Promotion.Application.Validation;

/// <summary>Transport validation for the contract snapshot query.</summary>
public sealed class GetCampaignContractQueryValidator : CampaignCustomerRequestValidator<GetCampaignContractQuery>
{
    /// <summary>Creates the validator.</summary>
    public GetCampaignContractQueryValidator() =>
        RuleFor(x => x.Scope).Must(ValidScope).WithErrorCode(InvalidInput);

    private static bool ValidScope(PromotionCampaignScope? s) =>
        s is not null && s.CampaignId != Guid.Empty && s.CallerSellerId != Guid.Empty
        && s.OwnerSellerId != Guid.Empty;
}

/// <summary>Transport validation for saving a contract draft.</summary>
public sealed class SaveCampaignContractDraftCommandValidator
    : CampaignCustomerRequestValidator<SaveCampaignContractDraftCommand>
{
    /// <summary>Creates the validator.</summary>
    public SaveCampaignContractDraftCommandValidator()
    {
        RuleFor(x => x.Scope).Must(ValidScope).WithErrorCode(InvalidInput);
        RuleFor(x => x.ExpectedRevision).GreaterThanOrEqualTo(0).WithErrorCode(InvalidInput);
        RuleFor(x => x.Name).NotEmpty().MaximumLength(256).WithErrorCode(InvalidInput);
        RuleFor(x => x.Market).Must(m => m is null || (m.Length is > 0 and <= 16 && m == m.Trim()))
            .WithErrorCode(InvalidInput);
        RuleFor(x => x.Document).NotNull().WithErrorCode(InvalidInput);
        RuleFor(x => x.Document!.Currency).Must(c => c is not null && c.Trim().Length == 3)
            .When(x => x.Document is not null).WithErrorCode(InvalidInput);
        RuleFor(x => x.Profile!.Description).MaximumLength(2000)
            .When(x => x.Profile?.Description is not null).WithErrorCode(InvalidInput);
        RuleFor(x => x.Profile!.Names).Must(names => names is null || names.Count <= 32
                && names.All(pair => pair.Key is { Length: > 0 and <= 32 }
                    && (pair.Value is null || pair.Value.Length <= 200)))
            .When(x => x.Profile?.Names is not null).WithErrorCode(InvalidInput);
    }

    private static bool ValidScope(PromotionCampaignScope? s) =>
        s is not null && s.CampaignId != Guid.Empty && s.CallerSellerId != Guid.Empty
        && s.OwnerSellerId != Guid.Empty;
}

/// <summary>Transport validation for a contract lifecycle transition.</summary>
public sealed class TransitionCampaignContractCommandValidator
    : CampaignCustomerRequestValidator<TransitionCampaignContractCommand>
{
    /// <summary>Creates the validator.</summary>
    public TransitionCampaignContractCommandValidator()
    {
        RuleFor(x => x.Scope).Must(s => s is not null && s.CampaignId != Guid.Empty
            && s.CallerSellerId != Guid.Empty && s.OwnerSellerId != Guid.Empty).WithErrorCode(InvalidInput);
        RuleFor(x => x.ExpectedRevision).GreaterThanOrEqualTo(0).WithErrorCode(InvalidInput);
        RuleFor(x => x.RevisionId).Must(id => id != Guid.Empty).WithErrorCode(InvalidInput);
        RuleFor(x => x.NextStatus).NotEmpty().MaximumLength(16).WithErrorCode(InvalidInput);
        RuleFor(x => x.Reason).MaximumLength(256).WithErrorCode(InvalidInput);
        RuleFor(x => x.ActorPartyId).Must(id => id != Guid.Empty).WithErrorCode(InvalidInput);
    }
}
