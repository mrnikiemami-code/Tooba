using System.Net;

namespace Tooba.BuildingBlocks.Security;

/// <summary>Current authenticated transport connection address, after the platform's
/// trusted-proxy processing. In-process only: do not return, store or log the address.
/// Feature modules own any keyed partitioning and policy.</summary>
public interface IPlatformVerifiedRequestNetworkReader
{
    /// <summary>Return the verified transport address for the exact live actor, or null.</summary>
    IPAddress? ReadForAuthenticatedActor(Guid actorUserId);
}
