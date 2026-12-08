using FluentValidation;
using MediatR;
using Tooba.BuildingBlocks.Grid;
using Tooba.BuildingBlocks.Results;
using Tooba.CustomerAudience.Application.Composition;
using Tooba.CustomerAudience.Application.Validation;
using Tooba.CustomerAudience.Contracts.Dtos;

namespace Tooba.CustomerAudience.Application.Assignments.Bulk;

/// <summary>پیش‌نمایش تمام مشتریان فیلترشده؛ عامل و محدوده فقط از مرز مجاز سرور.</summary>
public sealed record PreviewAudienceBulkAssignmentQuery(AudienceScope Scope, Guid Actor,
    AudienceAssignmentAction Action, Guid? ReferenceId, GridQueryRequest Filter)
    : IRequest<Result<AudienceBulkPreview>>;

/// <summary>درگاه خواندن پیش‌نمایش، مستقل از نوشتن انتساب.</summary>
public interface IAudienceBulkPreviewStore
{
    /// <summary>محاسبه انتخاب تحت محدوده معتبر، بدون تغییر عضویت.</summary>
    Task<AudienceBulkPreview> PreviewAsync(PreviewAudienceBulkAssignmentQuery request, CancellationToken token);
}

/// <summary>اجرای پیش‌نمایش از مسیر CQRS.</summary>
public sealed class PreviewAudienceBulkAssignmentQueryHandler(IAudienceBulkPreviewStore store)
    : IRequestHandler<PreviewAudienceBulkAssignmentQuery, Result<AudienceBulkPreview>>
{
    /// <inheritdoc />
    public Task<Result<AudienceBulkPreview>> Handle(PreviewAudienceBulkAssignmentQuery request, CancellationToken token)
        => AudienceOperation.ExecuteAsync(() => store.PreviewAsync(request, token));
}

/// <summary>اعتبارسنجی شکل درخواست؛ معنای فیلتر در مالک Order بررسی می‌شود.</summary>
public sealed class PreviewAudienceBulkAssignmentQueryValidator : AudienceRequestValidator<PreviewAudienceBulkAssignmentQuery>
{
    /// <summary>کنترل عمل، مرجع و محدوده پیش از خواندن.</summary>
    public PreviewAudienceBulkAssignmentQueryValidator()
    {
        RuleFor(x => x.Scope).Must(ValidScope).WithErrorCode(InvalidInput);
        RuleFor(x => x.Actor).NotEmpty().WithErrorCode(InvalidInput);
        RuleFor(x => x.Action).IsInEnum().WithErrorCode(InvalidInput);
        RuleFor(x => x).Must(x => x.Action == AudienceAssignmentAction.ClearLevel ? x.ReferenceId is null
            : x.ReferenceId is { } id && id != Guid.Empty).WithErrorCode(InvalidInput);
        RuleFor(x => x.Filter).NotNull().WithErrorCode(InvalidInput);
    }
}
