using System.Net;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Options;
using Tooba.BuildingBlocks.Security;

namespace Tooba.Host;

/// <summary>Transport facts only. The existing middleware accepts forwarded values
/// only from explicitly trusted proxies. Never inspect request headers here.</summary>
internal sealed class HostVerifiedRequestNetworkReader(IHttpContextAccessor accessor,
    ICurrentAuthenticatedUser user, IOptions<ForwardedHeadersOptions> forwarding)
    : IPlatformVerifiedRequestNetworkReader
{
    public IPAddress? ReadForAuthenticatedActor(Guid actorUserId)
    {
        if (actorUserId == Guid.Empty || !user.IsAuthenticated || user.UserId != actorUserId
            || accessor.HttpContext is not { } context || context.Connection.RemoteIpAddress is not { } raw) return null;
        var address = Normalize(raw);
        if (address.Equals(IPAddress.Any) || address.Equals(IPAddress.IPv6Any) || address.Equals(IPAddress.None))
            return null;
        // A socket still identified as a configured forwarding hop is not a verified
        // end connection. Deny rather than accept a header or allocate a fallback key.
        var options = forwarding.Value;
        if ((options.ForwardedHeaders & ForwardedHeaders.XForwardedFor) != 0
            && options.KnownProxies.Any(proxy => Normalize(proxy).Equals(address))) return null;
        return ReferenceEquals(accessor.HttpContext, context) && user.IsAuthenticated && user.UserId == actorUserId
            ? new IPAddress(address.GetAddressBytes()) : null;
    }

    private static IPAddress Normalize(IPAddress address) => address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;
}
