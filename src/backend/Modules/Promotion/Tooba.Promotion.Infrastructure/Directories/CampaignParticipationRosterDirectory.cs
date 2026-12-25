using Tooba.Party.Contracts.Ports;
using Tooba.Promotion.Application.Promotions.Ports;

namespace Tooba.Promotion.Infrastructure.Directories;

/// <summary>Translates the owning Promotion query's name lookups to the public Party contract.</summary>
internal sealed class CampaignParticipationRosterDirectory(IPartyLookup parties) : ICampaignParticipationRosterDirectory
{
    public Task<IReadOnlyList<Guid>> SearchIdsByDisplayNameAsync(string term, int take, CancellationToken token) =>
        parties.SearchIdsByDisplayNameAsync(term, take, token);

    public Task<IReadOnlyDictionary<Guid, string>> GetDisplayNamesAsync(IReadOnlyList<Guid> ids, CancellationToken token) =>
        parties.GetDisplayNamesAsync(ids, token);
}
