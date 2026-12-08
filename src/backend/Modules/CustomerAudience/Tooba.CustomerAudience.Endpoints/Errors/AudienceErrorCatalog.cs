using Tooba.BuildingBlocks.Presentation.Errors;
using Tooba.CustomerAudience.Contracts.Errors;

namespace Tooba.CustomerAudience.Endpoints.Errors;

/// <summary>Stable HTTP presentation for audience-owned failures.</summary>
public sealed class AudienceErrorCatalog : IErrorCatalogContributor
{
    /// <inheritdoc />
    public IReadOnlyList<ErrorDescriptor> Contribute() =>
    [
        D(CustomerAudienceErrorCodes.Invalid, ErrorClassification.Validation, 400, "Bad Request"),
        D(CustomerAudienceErrorCodes.Missing, ErrorClassification.NotFound, 404, "Not Found"),
        D(CustomerAudienceErrorCodes.Conflict, ErrorClassification.Conflict, 409, "Conflict"),
        D(CustomerAudienceErrorCodes.Retired, ErrorClassification.Conflict, 409, "Conflict"),
        D(CustomerAudienceErrorCodes.LanguageInvalid, ErrorClassification.Validation, 400, "Bad Request"),
        D(CustomerAudienceErrorCodes.Unavailable, ErrorClassification.Platform, 503, "Service Unavailable")
    ];

    private static ErrorDescriptor D(string code, ErrorClassification classification, int status, string fallback) =>
        new(code, classification, status, code, ErrorSeverity.Warning, fallback);
}
