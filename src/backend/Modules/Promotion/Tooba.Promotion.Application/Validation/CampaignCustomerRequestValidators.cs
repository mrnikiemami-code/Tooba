using FluentValidation;
using Tooba.BuildingBlocks.Grid;
using Tooba.Promotion.Application.Promotions.Commands;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Application.Promotions.Queries;
using Tooba.Promotion.Domain.Aggregates;

namespace Tooba.Promotion.Application.Validation;

#pragma warning disable CS1591

/// <summary>Transport shape only. The owning domain/store still enforces authorization, revision and business invariants.</summary>
public abstract class CampaignCustomerRequestValidator<T> : AbstractValidator<T>
{
    protected const string InvalidInput = "promotion.validation.customer_input_invalid";

    protected static bool ValidPage(GridQueryRequest? query) =>
        query is not null && query.Page >= 1
        && query.Page <= int.MaxValue / CampaignCustomerPagePolicy.MaximumPageSize
        && query.PageSize is >= 1 and <= CampaignCustomerPagePolicy.MaximumPageSize;
}

public sealed class ReadCampaignCustomerTargetTreeQueryValidator : CampaignCustomerRequestValidator<ReadCampaignCustomerTargetTreeQuery>
{
    public ReadCampaignCustomerTargetTreeQueryValidator()
    {
        RuleFor(x => x.Scope).Must(s => s is not null && s.Campaign is not null && s.Campaign.CampaignId != Guid.Empty)
            .WithErrorCode(PromotionValidationCodes.CampaignIdRequired);

    }
}

public sealed class SaveCampaignCustomerTargetTreeCommandValidator : CampaignCustomerRequestValidator<SaveCampaignCustomerTargetTreeCommand>
{
    public SaveCampaignCustomerTargetTreeCommandValidator()
    {
        RuleFor(x => x.Scope).Must(s => s is not null && s.Campaign is not null && s.Campaign.CampaignId != Guid.Empty)
            .WithErrorCode(PromotionValidationCodes.CampaignIdRequired);
        RuleFor(x => x.ExpectedCampaignRevision).GreaterThan(0)
            .WithErrorCode(InvalidInput);
        RuleFor(x => x.Definition).Must(d => d is not null && d.Nodes is { Count: >= 2 and <= CampaignCustomerTargetTree.MaximumNodes })
            .WithErrorCode(InvalidInput);
    }
}

public sealed class InspectCampaignCustomerCommittedSelectionQueryValidator : CampaignCustomerRequestValidator<InspectCampaignCustomerCommittedSelectionQuery>
{
    public InspectCampaignCustomerCommittedSelectionQueryValidator()
    {
        RuleFor(x => x.Scope).Must(s => s is not null && s.Campaign is not null && s.Campaign.CampaignId != Guid.Empty)
            .WithErrorCode(PromotionValidationCodes.CampaignIdRequired);
        RuleFor(x => x.CriterionId).NotEqual(Guid.Empty)
            .WithErrorCode(InvalidInput);
        RuleFor(x => x.Side).Must(s => s is "include" or "exclude")
            .WithErrorCode(InvalidInput);
    }
}

public sealed class BeginCampaignCustomerEditCommandValidator : CampaignCustomerRequestValidator<BeginCampaignCustomerEditCommand>
{
    public BeginCampaignCustomerEditCommandValidator()
    {
        RuleFor(x => x.Scope).Must(s => s is not null && s.Campaign is not null && s.Campaign.CampaignId != Guid.Empty)
            .WithErrorCode(PromotionValidationCodes.CampaignIdRequired);
        RuleFor(x => x.RequestId).NotEqual(Guid.Empty)
            .WithErrorCode(InvalidInput);
        RuleFor(x => x.CriterionId).NotEqual(Guid.Empty)
            .WithErrorCode(InvalidInput);
        RuleFor(x => x.Side).Must(s => s is "include" or "exclude")
            .WithErrorCode(InvalidInput);
        RuleFor(x => x.ExpectedCampaignRevision).GreaterThan(0)
            .WithErrorCode(InvalidInput);
        RuleFor(x => x.ExpectedSetRevision).GreaterThanOrEqualTo(0)
            .WithErrorCode(InvalidInput);
    }
}

public sealed class PreviewCampaignCustomerMatchesQueryValidator : CampaignCustomerRequestValidator<PreviewCampaignCustomerMatchesQuery>
{
    public PreviewCampaignCustomerMatchesQueryValidator()
    {
        RuleFor(x => x.Scope).Must(s => s is not null && s.Campaign is not null && s.Campaign.CampaignId != Guid.Empty)
            .WithErrorCode(PromotionValidationCodes.CampaignIdRequired);
        RuleFor(x => x.Query).NotNull()
            .WithErrorCode(InvalidInput);
    }
}

public sealed class GetCampaignCustomerEditQueryValidator : CampaignCustomerRequestValidator<GetCampaignCustomerEditQuery>
{
    public GetCampaignCustomerEditQueryValidator()
    {
        RuleFor(x => x.Scope).Must(s => s is not null && s.Campaign is not null && s.Campaign.CampaignId != Guid.Empty)
            .WithErrorCode(PromotionValidationCodes.CampaignIdRequired);
        RuleFor(x => x.SessionId).NotEqual(Guid.Empty)
            .WithErrorCode(InvalidInput);
    }
}

public sealed class ReadCampaignCustomerCandidatesQueryValidator : CampaignCustomerRequestValidator<ReadCampaignCustomerCandidatesQuery>
{
    public ReadCampaignCustomerCandidatesQueryValidator()
    {
        RuleFor(x => x.Scope).Must(s => s is not null && s.Campaign is not null && s.Campaign.CampaignId != Guid.Empty)
            .WithErrorCode(PromotionValidationCodes.CampaignIdRequired);
        RuleFor(x => x.SessionId).NotEqual(Guid.Empty)
            .WithErrorCode(InvalidInput);
        RuleFor(x => x.ExpectedRevision).GreaterThan(0)
            .WithErrorCode(InvalidInput);
        RuleFor(x => x.Query).Must(ValidPage)
            .WithErrorCode(InvalidInput);
    }
}

public sealed class ReadSelectedCampaignCustomersQueryValidator : CampaignCustomerRequestValidator<ReadSelectedCampaignCustomersQuery>
{
    public ReadSelectedCampaignCustomersQueryValidator()
    {
        RuleFor(x => x.Scope).Must(s => s is not null && s.Campaign is not null && s.Campaign.CampaignId != Guid.Empty)
            .WithErrorCode(PromotionValidationCodes.CampaignIdRequired);
        RuleFor(x => x.SessionId).NotEqual(Guid.Empty)
            .WithErrorCode(InvalidInput);
        RuleFor(x => x.ExpectedRevision).GreaterThan(0)
            .WithErrorCode(InvalidInput);
        RuleFor(x => x.Query).Must(q => ValidPage(q) && q!.Sort is not { Count: > 0 })
            .WithErrorCode(InvalidInput);
    }
}

public sealed class ProbeCampaignCustomerSelectionQueryValidator : CampaignCustomerRequestValidator<ProbeCampaignCustomerSelectionQuery>
{
    public ProbeCampaignCustomerSelectionQueryValidator()
    {
        RuleFor(x => x.Scope).Must(s => s is not null && s.Campaign is not null && s.Campaign.CampaignId != Guid.Empty)
            .WithErrorCode(PromotionValidationCodes.CampaignIdRequired);
        RuleFor(x => x.SessionId).NotEqual(Guid.Empty)
            .WithErrorCode(InvalidInput);
        RuleFor(x => x.ExpectedRevision).GreaterThan(0)
            .WithErrorCode(InvalidInput);
        RuleFor(x => x.Ids).Must(ids => ids is { Count: >= 1 and <= CampaignCustomerPagePolicy.MaximumPageSize })
            .WithErrorCode(InvalidInput);
    }
}

public sealed class ApplyCampaignCustomerDeltaCommandValidator : CampaignCustomerRequestValidator<ApplyCampaignCustomerDeltaCommand>
{
    public ApplyCampaignCustomerDeltaCommandValidator()
    {
        RuleFor(x => x.Scope).Must(s => s is not null && s.Campaign is not null && s.Campaign.CampaignId != Guid.Empty)
            .WithErrorCode(PromotionValidationCodes.CampaignIdRequired);
        RuleFor(x => x.SessionId).NotEqual(Guid.Empty)
            .WithErrorCode(InvalidInput);
        RuleFor(x => x.OperationId).NotEqual(Guid.Empty)
            .WithErrorCode(InvalidInput);
        RuleFor(x => x.ExpectedRevision).GreaterThan(0)
            .WithErrorCode(InvalidInput);
        RuleFor(x => x.Add).NotNull()
            .WithErrorCode(InvalidInput);
        RuleFor(x => x.Remove).NotNull()
            .WithErrorCode(InvalidInput);
        RuleFor(x => x).Must(x => x.Add is not null && x.Remove is not null && (long)x.Add.Count + x.Remove.Count is >= 1 and <= CampaignCustomerDeltaPolicy.MaximumIds)
            .WithErrorCode(InvalidInput);
    }
}

public sealed class SelectAllCampaignCustomersCommandValidator : CampaignCustomerRequestValidator<SelectAllCampaignCustomersCommand>
{
    public SelectAllCampaignCustomersCommandValidator()
    {
        RuleFor(x => x.Scope).Must(s => s is not null && s.Campaign is not null && s.Campaign.CampaignId != Guid.Empty)
            .WithErrorCode(PromotionValidationCodes.CampaignIdRequired);
        RuleFor(x => x.SessionId).NotEqual(Guid.Empty)
            .WithErrorCode(InvalidInput);
        RuleFor(x => x.OperationId).NotEqual(Guid.Empty)
            .WithErrorCode(InvalidInput);
        RuleFor(x => x.ExpectedRevision).GreaterThan(0)
            .WithErrorCode(InvalidInput);
        RuleFor(x => x.ExpectedMatchingCount).InclusiveBetween(0, CampaignCustomerSelectionSet.MaximumMembers)
            .WithErrorCode(InvalidInput);
        RuleFor(x => x.ConfirmedFingerprint).Must(s => s is { Length: 64 } && s.All(Uri.IsHexDigit))
            .WithErrorCode(InvalidInput);
        RuleFor(x => x.Query).NotNull()
            .WithErrorCode(InvalidInput);
    }
}

public sealed class ClearCampaignCustomerSelectionCommandValidator : CampaignCustomerRequestValidator<ClearCampaignCustomerSelectionCommand>
{
    public ClearCampaignCustomerSelectionCommandValidator()
    {
        RuleFor(x => x.Scope).Must(s => s is not null && s.Campaign is not null && s.Campaign.CampaignId != Guid.Empty)
            .WithErrorCode(PromotionValidationCodes.CampaignIdRequired);
        RuleFor(x => x.SessionId).NotEqual(Guid.Empty)
            .WithErrorCode(InvalidInput);
        RuleFor(x => x.OperationId).NotEqual(Guid.Empty)
            .WithErrorCode(InvalidInput);
        RuleFor(x => x.ExpectedRevision).GreaterThan(0)
            .WithErrorCode(InvalidInput);
    }
}

public sealed class ConfirmCampaignCustomerEditCommandValidator : CampaignCustomerRequestValidator<ConfirmCampaignCustomerEditCommand>
{
    public ConfirmCampaignCustomerEditCommandValidator()
    {
        RuleFor(x => x.Scope).Must(s => s is not null && s.Campaign is not null && s.Campaign.CampaignId != Guid.Empty)
            .WithErrorCode(PromotionValidationCodes.CampaignIdRequired);
        RuleFor(x => x.SessionId).NotEqual(Guid.Empty)
            .WithErrorCode(InvalidInput);
        RuleFor(x => x.ExpectedRevision).GreaterThan(0)
            .WithErrorCode(InvalidInput);
    }
}

public sealed class CancelCampaignCustomerEditCommandValidator : CampaignCustomerRequestValidator<CancelCampaignCustomerEditCommand>
{
    public CancelCampaignCustomerEditCommandValidator()
    {
        RuleFor(x => x.Scope).Must(s => s is not null && s.Campaign is not null && s.Campaign.CampaignId != Guid.Empty)
            .WithErrorCode(PromotionValidationCodes.CampaignIdRequired);
        RuleFor(x => x.SessionId).NotEqual(Guid.Empty)
            .WithErrorCode(InvalidInput);
        RuleFor(x => x.ExpectedRevision).GreaterThan(0)
            .WithErrorCode(InvalidInput);
    }
}
