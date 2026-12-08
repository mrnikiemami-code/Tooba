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
    /// <summary>محاسبه سررسید از زمان معتبر و سیاست سرور.</summary>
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

/// <summary>اجرای فرمان آماده‌سازی از درگاه مالک.</summary>
public sealed class PrepareAudienceBulkCommandHandler(IAudienceBulkPreparationStore store, IAudienceBulkExpiryPolicy expiry)
    : IRequestHandler<PrepareAudienceBulkCommand, Result<AudienceBulkPreparation>>
{
    /// <inheritdoc />
    public Task<Result<AudienceBulkPreparation>> Handle(PrepareAudienceBulkCommand r, CancellationToken token) =>
        AudienceOperation.ExecuteAsync(() => store.PrepareAsync(new(r.Scope, r.Actor, r.Selection.Action,
            r.Selection.ReferenceId, r.Filter), r.Selection.OperationId, r.Selection.Preview, expiry.GetExpiry(), token));
}

/// <summary>اجرای فرمان تأیید از درگاه مالک.</summary>
public sealed class CommitAudienceBulkCommandHandler(IAudienceBulkCommitStore store)
    : IRequestHandler<CommitAudienceBulkCommand, Result<AudienceBulkReceipt>>
{
    /// <inheritdoc />
    public Task<Result<AudienceBulkReceipt>> Handle(CommitAudienceBulkCommand r, CancellationToken token) =>
        AudienceOperation.ExecuteAsync(() => store.CommitAsync(r.Selection.Bind(r.Scope, r.Actor),
            r.ExpectedRevision, r.Filter, token));
}

/// <summary>اجرای فرمان لغو از درگاه مالک.</summary>
public sealed class CancelAudienceBulkCommandHandler(IAudienceBulkCancellationStore store)
    : IRequestHandler<CancelAudienceBulkCommand, Result<AudienceBulkPreparation>>
{
    /// <inheritdoc />
    public Task<Result<AudienceBulkPreparation>> Handle(CancelAudienceBulkCommand r, CancellationToken token) =>
        AudienceOperation.ExecuteAsync(() => store.CancelAsync(r.Selection.Bind(r.Scope, r.Actor), r.ExpectedRevision, token));
}

/// <summary>اعتبارسنجی مشترک شکل انتخاب؛ مالک زیرساخت مجدداً هویت و نسخه را کنترل می‌کند.</summary>
public abstract class AudienceBulkCommandValidator<T> : AudienceRequestValidator<T>
{
    /// <summary>کنترل شناسه، هش، تعداد و نسخه مرجع.</summary>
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

/// <summary>اعتبارسنجی شکل فرمان آماده‌سازی.</summary>
public sealed class PrepareAudienceBulkCommandValidator : AudienceBulkCommandValidator<PrepareAudienceBulkCommand>
{
    /// <summary>ثبت قواعد اعتبارسنجی فرمان.</summary>
    public PrepareAudienceBulkCommandValidator()
    {
        RuleFor(x => x.Scope).Must(ValidScope).WithErrorCode(InvalidInput);
        RuleFor(x => x.Actor).NotEmpty().WithErrorCode(InvalidInput);
        RuleFor(x => x.Selection).Must(ValidSelection).WithErrorCode(InvalidInput);
        RuleFor(x => x.Filter).NotNull().WithErrorCode(InvalidInput);
    }
}

/// <summary>اعتبارسنجی شکل فرمان تأیید.</summary>
public sealed class CommitAudienceBulkCommandValidator : AudienceBulkCommandValidator<CommitAudienceBulkCommand>
{
    /// <summary>ثبت قواعد اعتبارسنجی فرمان.</summary>
    public CommitAudienceBulkCommandValidator()
    {
        RuleFor(x => x.Scope).Must(ValidScope).WithErrorCode(InvalidInput);
        RuleFor(x => x.Actor).NotEmpty().WithErrorCode(InvalidInput);
        RuleFor(x => x.Selection).Must(ValidSelection).WithErrorCode(InvalidInput);
        RuleFor(x => x.ExpectedRevision).GreaterThan(0).WithErrorCode(InvalidInput);
        RuleFor(x => x.Filter).NotNull().WithErrorCode(InvalidInput);
    }
}

/// <summary>اعتبارسنجی شکل فرمان لغو.</summary>
public sealed class CancelAudienceBulkCommandValidator : AudienceBulkCommandValidator<CancelAudienceBulkCommand>
{
    /// <summary>ثبت قواعد اعتبارسنجی فرمان.</summary>
    public CancelAudienceBulkCommandValidator()
    {
        RuleFor(x => x.Scope).Must(ValidScope).WithErrorCode(InvalidInput);
        RuleFor(x => x.Actor).NotEmpty().WithErrorCode(InvalidInput);
        RuleFor(x => x.Selection).Must(ValidSelection).WithErrorCode(InvalidInput);
        RuleFor(x => x.ExpectedRevision).GreaterThan(0).WithErrorCode(InvalidInput);
    }
}
