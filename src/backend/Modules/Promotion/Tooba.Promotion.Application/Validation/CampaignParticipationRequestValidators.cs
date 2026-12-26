using FluentValidation;
using Tooba.Promotion.Application.Promotions.Commands;
using Tooba.Promotion.Application.Promotions.Queries;
using Tooba.Promotion.Contracts.Errors;

namespace Tooba.Promotion.Application.Validation;

#pragma warning disable CS1591

public sealed class ConfirmPromotionCampaignCommandValidator : AbstractValidator<ConfirmPromotionCampaignCommand>
{
    public ConfirmPromotionCampaignCommandValidator()
    {
        RuleFor(x => x.Scope).Must(s => s is not null && s.CampaignId != Guid.Empty && s.CallerSellerId is null).WithErrorCode(PromotionErrorCodes.CampaignValidation);
        RuleFor(x => x.ExpectedRevision).GreaterThan(0).WithErrorCode(PromotionErrorCodes.CampaignValidation);
        RuleFor(x => x.ResponseDeadline).NotEmpty().WithErrorCode(PromotionErrorCodes.CampaignValidation);
        RuleFor(x => x.ScopeSpec).NotNull().WithErrorCode(PromotionErrorCodes.CampaignValidation);
        RuleFor(x => x.Currency).NotEmpty().MaximumLength(8).WithErrorCode(PromotionErrorCodes.CampaignValidation);
        RuleFor(x => x.Locale).NotEmpty().MaximumLength(32).WithErrorCode(PromotionErrorCodes.CampaignValidation);
    }
}

public sealed class RespondCampaignParticipationCommandValidator : AbstractValidator<RespondCampaignParticipationCommand>
{
    public RespondCampaignParticipationCommandValidator()
    {
        RuleFor(x => x.SellerPartyId).NotEqual(Guid.Empty).WithErrorCode(PromotionErrorCodes.CampaignValidation);
        RuleFor(x => x.RequestId).NotEqual(Guid.Empty).WithErrorCode(PromotionErrorCodes.CampaignValidation);
    }
}

public sealed class GetCampaignParticipationSummaryQueryValidator : AbstractValidator<GetCampaignParticipationSummaryQuery>
{
    public GetCampaignParticipationSummaryQueryValidator() =>
        RuleFor(x => x.Scope).Must(s => s is not null && s.CampaignId != Guid.Empty && s.CallerSellerId != Guid.Empty).WithErrorCode(PromotionErrorCodes.CampaignValidation);
}

public sealed class ListSellerParticipationInboxQueryValidator : AbstractValidator<ListSellerParticipationInboxQuery>
{
    public ListSellerParticipationInboxQueryValidator()
    {
        RuleFor(x => x.SellerPartyId).NotEqual(Guid.Empty).WithErrorCode(PromotionErrorCodes.CampaignValidation);
        RuleFor(x => x.Page).InclusiveBetween(1, 100000).WithErrorCode(PromotionErrorCodes.CampaignValidation);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 20).WithErrorCode(PromotionErrorCodes.CampaignValidation);
        RuleFor(x => x.Status).MaximumLength(16).WithErrorCode(PromotionErrorCodes.CampaignValidation);
    }
}

public sealed class GetSellerParticipationLetterQueryValidator : AbstractValidator<GetSellerParticipationLetterQuery>
{
    public GetSellerParticipationLetterQueryValidator()
    {
        RuleFor(x => x.SellerPartyId).NotEqual(Guid.Empty).WithErrorCode(PromotionErrorCodes.CampaignValidation);
        RuleFor(x => x.RequestId).NotEqual(Guid.Empty).WithErrorCode(PromotionErrorCodes.CampaignValidation);
    }
}

public sealed class QuoteSellerGiftReplacementCommandValidator : AbstractValidator<QuoteSellerGiftReplacementCommand>
{
    public QuoteSellerGiftReplacementCommandValidator()
    {
        RuleFor(x => x.SellerPartyId).NotEqual(Guid.Empty).WithErrorCode(PromotionErrorCodes.CampaignValidation);
        RuleFor(x => x.RequestId).NotEqual(Guid.Empty).WithErrorCode(PromotionErrorCodes.CampaignValidation);
        RuleFor(x => x.GiftRowId).NotEqual(Guid.Empty).WithErrorCode(PromotionErrorCodes.CampaignValidation);
        RuleFor(x => x.ProposedReferenceOfferId).NotEqual(Guid.Empty).WithErrorCode(PromotionErrorCodes.CampaignValidation);
        RuleFor(x => x.ProposedRowKind).NotEmpty().MaximumLength(16).WithErrorCode(PromotionErrorCodes.CampaignValidation);
        RuleFor(x => x.ProposedBundleRevision).GreaterThanOrEqualTo(1).When(x => x.ProposedBundleRevision.HasValue)
            .WithErrorCode(PromotionErrorCodes.CampaignValidation);
    }
}

public sealed class SubmitSellerGiftReplacementCommandValidator : AbstractValidator<SubmitSellerGiftReplacementCommand>
{
    public SubmitSellerGiftReplacementCommandValidator()
    {
        RuleFor(x => x.SellerPartyId).NotEqual(Guid.Empty).WithErrorCode(PromotionErrorCodes.CampaignValidation);
        RuleFor(x => x.RequestId).NotEqual(Guid.Empty).WithErrorCode(PromotionErrorCodes.CampaignValidation);
        RuleFor(x => x.Submission).NotNull().WithErrorCode(PromotionErrorCodes.CampaignValidation);
        When(x => x.Submission is not null, () =>
        {
            RuleFor(x => x.Submission.GiftRowId).NotEqual(Guid.Empty).WithErrorCode(PromotionErrorCodes.CampaignValidation);
            RuleFor(x => x.Submission.ProposedReferenceOfferId).NotEqual(Guid.Empty)
                .WithErrorCode(PromotionErrorCodes.CampaignValidation);
            RuleFor(x => x.Submission.ProposedRowKind).NotEmpty().MaximumLength(16)
                .WithErrorCode(PromotionErrorCodes.CampaignValidation);
            RuleFor(x => x.Submission.OriginalTermsFingerprint).NotEmpty().Length(64)
                .WithErrorCode(PromotionErrorCodes.CampaignValidation);
            RuleFor(x => x.Submission.ProposedTermsFingerprint).NotEmpty().Length(64)
                .WithErrorCode(PromotionErrorCodes.CampaignValidation);
            RuleFor(x => x.Submission.TermsFingerprint).NotEmpty().Length(64)
                .WithErrorCode(PromotionErrorCodes.CampaignValidation);
            RuleFor(x => x.Submission.ProposedBundleRevision).GreaterThanOrEqualTo(1)
                .When(x => x.Submission.ProposedBundleRevision.HasValue)
                .WithErrorCode(PromotionErrorCodes.CampaignValidation);
        });
    }
}

public sealed class WithdrawSellerGiftReplacementCommandValidator : AbstractValidator<WithdrawSellerGiftReplacementCommand>
{
    public WithdrawSellerGiftReplacementCommandValidator()
    {
        RuleFor(x => x.SellerPartyId).NotEqual(Guid.Empty).WithErrorCode(PromotionErrorCodes.CampaignValidation);
        RuleFor(x => x.RequestId).NotEqual(Guid.Empty).WithErrorCode(PromotionErrorCodes.CampaignValidation);
        RuleFor(x => x.ProposalId).NotEqual(Guid.Empty).WithErrorCode(PromotionErrorCodes.CampaignValidation);
        RuleFor(x => x.ProposalVersion).GreaterThan(0).WithErrorCode(PromotionErrorCodes.CampaignValidation);
    }
}

public sealed class ApproveCampaignGiftReplacementCommandValidator : AbstractValidator<ApproveCampaignGiftReplacementCommand>
{
    public ApproveCampaignGiftReplacementCommandValidator()
    {
        RuleFor(x => x.Scope).Must(s => s is not null && s.Campaign is not null
                && s.Campaign.CampaignId != Guid.Empty && s.Campaign.CallerSellerId != Guid.Empty
                && s.Campaign.OwnerSellerId != Guid.Empty && s.ActorUserId != Guid.Empty)
            .WithErrorCode(PromotionErrorCodes.CampaignValidation);
        RuleFor(x => x.RequestId).NotEqual(Guid.Empty).WithErrorCode(PromotionErrorCodes.CampaignValidation);
        RuleFor(x => x.ProposalId).NotEqual(Guid.Empty).WithErrorCode(PromotionErrorCodes.CampaignValidation);
        RuleFor(x => x.ProposalVersion).GreaterThan(0).WithErrorCode(PromotionErrorCodes.CampaignValidation);
        RuleFor(x => x.TermsFingerprint).NotEmpty().Length(64).WithErrorCode(PromotionErrorCodes.CampaignValidation);
    }
}

public sealed class RejectCampaignGiftReplacementCommandValidator : AbstractValidator<RejectCampaignGiftReplacementCommand>
{
    public RejectCampaignGiftReplacementCommandValidator()
    {
        RuleFor(x => x.Scope).Must(s => s is not null && s.Campaign is not null
                && s.Campaign.CampaignId != Guid.Empty && s.Campaign.CallerSellerId != Guid.Empty
                && s.Campaign.OwnerSellerId != Guid.Empty && s.ActorUserId != Guid.Empty)
            .WithErrorCode(PromotionErrorCodes.CampaignValidation);
        RuleFor(x => x.RequestId).NotEqual(Guid.Empty).WithErrorCode(PromotionErrorCodes.CampaignValidation);
        RuleFor(x => x.ProposalId).NotEqual(Guid.Empty).WithErrorCode(PromotionErrorCodes.CampaignValidation);
        RuleFor(x => x.ProposalVersion).GreaterThan(0).WithErrorCode(PromotionErrorCodes.CampaignValidation);
        RuleFor(x => x.TermsFingerprint).NotEmpty().Length(64).WithErrorCode(PromotionErrorCodes.CampaignValidation);
    }
}

public sealed class GetItemScopeSellerRosterQueryValidator : AbstractValidator<GetItemScopeSellerRosterQuery>
{
    public GetItemScopeSellerRosterQueryValidator() =>
        RuleFor(x => x.Request).Must(r => r is not null && r.OwnerSellerId != Guid.Empty
            && r.Page is >= 1 and <= 100000 && r.Scope is not null
            && r.Currency is { Length: > 0 and <= 8 } && r.Locale is { Length: > 0 and <= 32 } && (r.Search?.Length ?? 0) <= 64)
            .WithErrorCode(PromotionErrorCodes.BenefitSelectionInvalid);
}
