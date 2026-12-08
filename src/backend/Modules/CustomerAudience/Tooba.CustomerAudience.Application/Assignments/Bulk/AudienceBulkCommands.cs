using FluentValidation;
using MediatR;
using Tooba.BuildingBlocks.Grid;
using Tooba.BuildingBlocks.Results;
using Tooba.CustomerAudience.Application.Composition;
using Tooba.CustomerAudience.Application.Validation;
using Tooba.CustomerAudience.Contracts.Dtos;
using Tooba.CustomerAudience.Domain.Aggregates;

namespace Tooba.CustomerAudience.Application.Assignments.Bulk;

/// <summary>محتوای ثابت انتخاب؛ بدون محدوده یا هویت عامل.</summary>
public sealed record AudienceBulkSelection(Guid OperationId, AudienceAssignmentAction Action,
    Guid? ReferenceId, AudienceBulkPreview Preview)
{
    internal AudienceBulkIdentity Bind(AudienceScope scope, Guid actor) =>
        new(OperationId, scope, actor, Action, ReferenceId, Preview.TargetRevision,
            Preview.QueryFingerprint, Preview.SelectionFingerprint, Preview.MatchedCount);
}

/// <summary>زمان انقضا فقط از سیاست پیکربندی معتبر سرور.</summary>
public interface IAudienceBulkExpiryPolicy
{
    DateTimeOffset GetExpiry();
}

/// <summary>آماده‌سازی انتخاب دقیق با عامل و محدوده احراز شده.</summary>
public sealed record PrepareAudienceBulkCommand(AudienceScope Scope, Guid Actor, AudienceBulkSelection Selection,
    GridQueryRequest Filter) : IRequest<Result<AudienceBulkPreparation>>;

/// <summary>تأیید نسخه اولیه انتخاب با فیلتر دقیق.</summary>
public sealed record CommitAudienceBulkCommand(AudienceScope Scope, Guid Actor, AudienceBulkSelection Selection,
    long ExpectedRevision, GridQueryRequest Filter) : IRequest<Result<AudienceBulkReceipt>>;

/// <summary>لغو نسخه اولیه انتخاب، بدون تغییر عضویت.</summary>
public sealed record CancelAudienceBulkCommand(AudienceScope Scope, Guid Actor, AudienceBulkSelection Selection,
    long ExpectedRevision) : IRequest<Result<AudienceBulkPreparation>>;

public sealed class PrepareAudienceBulkCommandHandler(IAudienceBulkPreparationStore store, IAudienceBulkExpiryPolicy expiry)
    : IRequestHandler<PrepareAudienceBulkCommand, Result<AudienceBulkPreparation>>
{
    public Task<Result<AudienceBulkPreparation>> Handle(PrepareAudienceBulkCommand r, CancellationToken token) =>
        AudienceOperation.ExecuteAsync(() => store.PrepareAsync(new(r.Scope, r.Actor, r.Selection.Action,
            r.Selection.ReferenceId, r.Filter), r.Selection.OperationId, r.Selection.Preview, expiry.GetExpiry(), token));
}

public sealed class CommitAudienceBulkCommandHandler(IAudienceBulkCommitStore store)
    : IRequestHandler<CommitAudienceBulkCommand, Result<AudienceBulkReceipt>>
{
    public Task<Result<AudienceBulkReceipt>> Handle(CommitAudienceBulkCommand r, CancellationToken token) =>
        AudienceOperation.ExecuteAsync(() => store.CommitAsync(r.Selection.Bind(r.Scope, r.Actor),
            r.ExpectedRevision, r.Filter, token));
}

public sealed class CancelAudienceBulkCommandHandler(IAudienceBulkCancellationStore store)
    : IRequestHandler<CancelAudienceBulkCommand, Result<AudienceBulkPreparation>>
{
    public Task<Result<AudienceBulkPreparation>> Handle(CancelAudienceBulkCommand r, CancellationToken token) =>
        AudienceOperation.ExecuteAsync(() => store.CancelAsync(r.Selection.Bind(r.Scope, r.Actor), r.ExpectedRevision, token));
}

/// <summary>اعتبارسنجی مشترک شکل انتخاب؛ مالک زیرساخت مجدداً هویت و نسخه را کنترل می‌کند.</summary>
public abstract class AudienceBulkCommandValidator<T> : AudienceRequestValidator<T>
{
    protected static bool ValidSelection(AudienceBulkSelection? s) =>
        s is { OperationId: var id, Preview: { } p } && id != Guid.Empty
        && Enum.IsDefined(s.Action) && p.MatchedCount > 0
        && !string.IsNullOrWhiteSpace(p.QueryFingerprint) && p.QueryFingerprint.Length <= 128
        && p.SelectionFingerprint is { Length: 64 }
        && p.SelectionFingerprint.All(c => c is >= '0' and <= '9' or >= 'A' and <= 'F')
        && (s.Action == AudienceAssignmentAction.ClearLevel
            ? s.ReferenceId is null && p.TargetRevision is null
            : s.ReferenceId is { } reference && reference != Guid.Empty && p.TargetRevision is > 0);
}

public sealed class PrepareAudienceBulkCommandValidator : AudienceBulkCommandValidator<PrepareAudienceBulkCommand>
{
    public PrepareAudienceBulkCommandValidator()
    {
        RuleFor(x => x.Scope).Must(ValidScope).WithErrorCode(InvalidInput);
        RuleFor(x => x.Actor).NotEmpty().WithErrorCode(InvalidInput);
        RuleFor(x => x.Selection).Must(ValidSelection).WithErrorCode(InvalidInput);
        RuleFor(x => x.Filter).NotNull().WithErrorCode(InvalidInput);
    }
}

public sealed class CommitAudienceBulkCommandValidator : AudienceBulkCommandValidator<CommitAudienceBulkCommand>
{
    public CommitAudienceBulkCommandValidator()
    {
        RuleFor(x => x.Scope).Must(ValidScope).WithErrorCode(InvalidInput);
        RuleFor(x => x.Actor).NotEmpty().WithErrorCode(InvalidInput);
        RuleFor(x => x.Selection).Must(ValidSelection).WithErrorCode(InvalidInput);
        RuleFor(x => x.ExpectedRevision).GreaterThan(0).WithErrorCode(InvalidInput);
        RuleFor(x => x.Filter).NotNull().WithErrorCode(InvalidInput);
    }
}

public sealed class CancelAudienceBulkCommandValidator : AudienceBulkCommandValidator<CancelAudienceBulkCommand>
{
    public CancelAudienceBulkCommandValidator()
    {
        RuleFor(x => x.Scope).Must(ValidScope).WithErrorCode(InvalidInput);
        RuleFor(x => x.Actor).NotEmpty().WithErrorCode(InvalidInput);
        RuleFor(x => x.Selection).Must(ValidSelection).WithErrorCode(InvalidInput);
        RuleFor(x => x.ExpectedRevision).GreaterThan(0).WithErrorCode(InvalidInput);
    }
}
