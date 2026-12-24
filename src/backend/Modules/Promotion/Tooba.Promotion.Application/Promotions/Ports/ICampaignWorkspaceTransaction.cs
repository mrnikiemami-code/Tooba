namespace Tooba.Promotion.Application.Promotions.Ports;

/// <summary>One owning Promotion transaction for the composite workspace command. A fault aborts every write.</summary>
public interface ICampaignWorkspaceTransaction
{
    Task<T> ExecuteAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken token);
}
