namespace Tooba.Promotion.Application.Promotions.Ports;

/// <summary>One authorized visible customer row, using the canonical UserId.</summary>
public sealed record CampaignCustomerDirectoryRow(Guid CustomerUserId, string DisplayName, string? ContactMobile,
    int OrderCount, DateTimeOffset LastOrderAt, string Status, bool IsSelected);

/// <summary>TotalCount is the entire filtered authorized result, not the current page or unscoped set count.</summary>
public sealed record CampaignCustomerDirectoryPage(IReadOnlyList<CampaignCustomerDirectoryRow> Rows,
    int Page, int PageSize, int TotalCount, long SessionRevision);

/// <summary>Selection state only for the admitted visible identities, never the full set.</summary>
public sealed record CampaignCustomerProbeReceipt(IReadOnlyList<Guid> SelectedIds, long SessionRevision);
