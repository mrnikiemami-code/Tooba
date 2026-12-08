using System.Globalization;
using Microsoft.Extensions.Configuration;
using Tooba.BuildingBlocks;
using Tooba.CustomerAudience.Application.Assignments.Bulk;
using Tooba.CustomerAudience.Contracts.Errors;

namespace Tooba.CustomerAudience.Infrastructure.DependencyInjection;

/// <summary>سیاست انقضای سمت سرور؛ بدون مقدار پیش‌فرض یا دریافت زمان از مرورگر.</summary>
internal sealed class AudienceBulkExpiryPolicy(IConfiguration configuration, IClock clock) : IAudienceBulkExpiryPolicy
{
    public DateTimeOffset GetExpiry()
    {
        var raw = configuration["CustomerAudience:Bulk:LifetimeSeconds"];
        if (!int.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds) || seconds <= 0)
            throw new ContractOperationException(CustomerAudienceErrorCodes.Invalid);
        return clock.UtcNow.ToUniversalTime().AddSeconds(seconds);
    }
}
