using Tooba.BuildingBlocks;
using Tooba.Promotion.Contracts.Errors;

namespace Tooba.Promotion.Domain.Aggregates;

/// <summary>
/// نسخهٔ تألیفی پروموشن؛ مستقل از وضعیت اجرایی قدیمی. این مرحله فقط پیش‌نویس
/// و انصراف را می‌پذیرد و هیچ مسیر انتشار یا اجرای اقتصادی ندارد.
/// </summary>
public sealed class PromotionVersion
{
    private PromotionVersion() { }

/// <summary>Promotion customer selection public member.</summary>
    public Guid PromotionVersionId { get; private set; }
/// <summary>Promotion customer selection public member.</summary>
    public Guid PromotionId { get; private set; }
/// <summary>Promotion customer selection public member.</summary>
    public int VersionNumber { get; private set; }
/// <summary>Promotion customer selection public member.</summary>
    public string State { get; private set; } = "draft";
/// <summary>Promotion customer selection public member.</summary>
    public long Revision { get; private set; }
/// <summary>Promotion customer selection public member.</summary>
    public DateTimeOffset CreatedAt { get; private set; }
/// <summary>Promotion customer selection public member.</summary>
    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>شناسه‌ها از مرز مالک و شماره نسخه از تاریخچهٔ همان پروموشن می‌آیند.</summary>
    public static PromotionVersion CreateDraft(Guid id, Guid promotionId, int versionNumber, DateTimeOffset now)
    {
        if (id == Guid.Empty || promotionId == Guid.Empty || versionNumber < 1)
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);

        return new PromotionVersion
        {
            PromotionVersionId = id, PromotionId = promotionId, VersionNumber = versionNumber,
            State = "draft", Revision = 1, CreatedAt = now, UpdatedAt = now
        };
    }

    /// <summary>تمام تغییرات نسخه و اعضای شرط باید از همین قفل خوش‌بینانه عبور کنند.</summary>
    public void AdvanceRevision(long expectedRevision, DateTimeOffset now)
    {
        if (State != "draft" || Revision != expectedRevision || Revision == long.MaxValue)
            throw new ContractOperationException(PromotionErrorCodes.AuthoringRevisionConflict);
        Revision++;
        UpdatedAt = now;
    }

    /// <summary>Bound per rule version, including the root; membership rows are not tree nodes.</summary>
    public const int MaxConditionNodes = 256;

/// <summary>Promotion customer selection public member.</summary>
    public void RequireConditionNodeCapacity(int existingNodes, int additionalNodes)
    {
        if (State != "draft" || existingNodes < 0 || existingNodes > MaxConditionNodes
            || additionalNodes < 1 || additionalNodes > MaxConditionNodes - existingNodes)
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
    }

/// <summary>Promotion customer selection public member.</summary>
    public void Abandon(long expectedRevision, DateTimeOffset now)
    {
        AdvanceRevision(expectedRevision, now);
        State = "abandoned";
    }
}
