using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text.Json;
using Tooba.BuildingBlocks;
using Tooba.CustomerAudience.Contracts.Dtos;
using Tooba.CustomerAudience.Contracts.Errors;

namespace Tooba.CustomerAudience.Application.Assignments.Bulk;

/// <summary>خلاصه نسخه‌دار و محدود در حافظه؛ مجوز یا رسید انجام عملیات نیست.</summary>
public sealed record AudienceBulkPreview(int MatchedCount, string SelectionFingerprint, string QueryFingerprint, long? TargetRevision);

/// <summary>اثر انگشت ترتیبی جمعیت و نسخه‌های آن، بدون نگهداری مجموعه شناسه‌ها.</summary>
public sealed class AudienceBulkFingerprint : IDisposable
{
    private readonly IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
    private Guid? previous;
    private int count;
    private bool completed;
    private readonly string queryFingerprint;
    private readonly long? targetRevision;

    /// <summary>محدوده، عامل، عمل، مرجع و نسخه مرجع به خلاصه انتخاب مقید می‌شوند.</summary>
    public AudienceBulkFingerprint(AudienceScope scope, Guid actor, AudienceAssignmentAction action,
        Guid? referenceId, long? targetRevision, string queryFingerprint)
    {
        this.queryFingerprint = queryFingerprint;
        this.targetRevision = targetRevision;
        hash.AppendData(JsonSerializer.SerializeToUtf8Bytes(new
        {
            Version = 1, Purpose = "customer-audience.bulk-preview", Scope = scope,
            Actor = actor, Action = action, ReferenceId = referenceId, TargetRevision = targetRevision,
            QueryFingerprint = queryFingerprint
        }));
    }

    /// <summary>پذیرش تنها شناسه‌های یکتا و صعودی با نسخه معتبر.</summary>
    public void Append(Guid id, long revision)
    {
        if (completed) throw new InvalidOperationException("Fingerprint is complete.");
        if (id == Guid.Empty || revision < 0 || (previous.HasValue && previous.Value.CompareTo(id) >= 0))
            throw new ContractOperationException(CustomerAudienceErrorCodes.Invalid);
        if (revision == long.MaxValue)
            throw new ContractOperationException(CustomerAudienceErrorCodes.Conflict);
        Span<byte> row = stackalloc byte[24];
        id.TryWriteBytes(row[..16]);
        BinaryPrimitives.WriteInt64BigEndian(row[16..], revision);
        hash.AppendData(row);
        previous = id;
        count = checked(count + 1);
    }

    /// <summary>خروجی فقط شمارش، هش و نسخه مرجع است؛ هیچ شناسه مشتری بازگردانده نمی‌شود.</summary>
    public AudienceBulkPreview Complete()
    {
        if (completed) throw new InvalidOperationException("Fingerprint is complete.");
        completed = true;
        return new(count, Convert.ToHexString(hash.GetHashAndReset()), queryFingerprint, targetRevision);
    }

    /// <inheritdoc />
    public void Dispose() => hash.Dispose();
}
