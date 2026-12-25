namespace Tooba.Promotion.Application.Promotions.Ports;

/// <summary>Owning query's bounded cross-module name lookup; implemented through Party Contracts.</summary>
public interface ICampaignParticipationRosterDirectory
{
    Task<IReadOnlyList<Guid>> SearchIdsByDisplayNameAsync(string term, int take, CancellationToken token);
    Task<IReadOnlyDictionary<Guid, string>> GetDisplayNamesAsync(IReadOnlyList<Guid> ids, CancellationToken token);
}
