using System.Diagnostics;
using System.Diagnostics.Metrics;
using Tooba.Promotion.Contracts.Errors;

namespace Tooba.Promotion.Infrastructure.Directories;

// Only finite outcomes; no claim/campaign/tenant/bucket/operation/PII labels.
internal static class PromotionClaimTelemetry
{
    private static readonly Meter Meter = new("Tooba.Promotion.Claims", "1.0");
    private static readonly Counter<long> Outcomes = Meter.CreateCounter<long>("promotion.claim.operations");
    private static readonly Histogram<double> Duration = Meter.CreateHistogram<double>("promotion.claim.duration", "ms");
    private static readonly Counter<long> TechnicalFailures = Meter.CreateCounter<long>("promotion.claim.technical_failures");
    private static readonly Histogram<double> FenceDuration = Meter.CreateHistogram<double>("promotion.claim.lock_fence_duration", "ms");
    private static readonly Counter<long> ReconciliationFindings = Meter.CreateCounter<long>("promotion.claim.reconciliation.findings");
    private static readonly Histogram<long> ExpiryPageSize = Meter.CreateHistogram<long>("promotion.claim.expiry.overdue_page");
    private static readonly Histogram<double> OldestOverdueAge = Meter.CreateHistogram<double>("promotion.claim.expiry.oldest_age", "s");

    internal static string Outcome(string? code) => code switch
    {
        null => "ok",
        PromotionErrorCodes.CheckoutV2Conflict => "conflict",
        PromotionErrorCodes.CheckoutV2Stale => "stale",
        PromotionErrorCodes.CheckoutV2Capacity => "capacity",
        PromotionErrorCodes.CheckoutV2Retryable => "retryable_lock_or_serialization",
        PromotionErrorCodes.CheckoutV2UnknownOutcome => "unknown",
        _ => "unavailable"
    };

    internal static void Operation(string kind, string outcome, long start)
    {
        Outcomes.Add(1, new KeyValuePair<string, object?>("operation", kind), new KeyValuePair<string, object?>("outcome", outcome));
        Duration.Record(Stopwatch.GetElapsedTime(start).TotalMilliseconds,
            new KeyValuePair<string, object?>("operation", kind), new KeyValuePair<string, object?>("outcome", outcome));
    }

    internal static void Technical(string operation, string reason) => TechnicalFailures.Add(1,
        new KeyValuePair<string, object?>("operation", operation), new KeyValuePair<string, object?>("reason", reason));

    // Wall time of the complete locked read, including SQL and possible lock waits (not pure lock wait time).
    internal static void Fence(string operation, long start) => FenceDuration.Record(Stopwatch.GetElapsedTime(start).TotalMilliseconds,
        new KeyValuePair<string, object?>("operation", operation));

    internal static void Reconciliation(string outcome, int findings, long start)
    {
        Operation("reconcile", outcome, start);
        if (findings > 0) ReconciliationFindings.Add(findings, new KeyValuePair<string, object?>("outcome", outcome));
    }

    // Page count is a lower bound when the page is full, never a fabricated global count.
    internal static void ExpiryPage(int count, bool full, double? oldestSeconds)
    {
        ExpiryPageSize.Record(count, new KeyValuePair<string, object?>("full", full));
        if (oldestSeconds is { } age && age >= 0) OldestOverdueAge.Record(age);
    }
}
