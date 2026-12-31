using System.Net;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Options;
using Tooba.BuildingBlocks.Security;
using Xunit;

namespace Tooba.Host.Tests;

public sealed class HostVerifiedRequestNetworkReaderTests
{
    private sealed record Actor(Guid? UserId, bool IsAuthenticated) : ICurrentAuthenticatedUser;

    [Fact]
    public void Current_authenticated_socket_is_authoritative_not_untrusted_request_headers()
    {
        var actor = Guid.NewGuid();
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = IPAddress.Parse("192.0.2.10");
        context.Request.Headers["X-Forwarded-For"] = "198.51.100.1";
        var accessor = new HttpContextAccessor { HttpContext = context };
        try
        {
            var forwarding = new ForwardedHeadersOptions { ForwardedHeaders = ForwardedHeaders.XForwardedFor };
            var proxy = IPAddress.Parse("192.0.2.20");
            forwarding.KnownProxies.Add(proxy);
            var reader = new HostVerifiedRequestNetworkReader(accessor, new Actor(actor, true), Options.Create(forwarding));
            Assert.Equal(context.Connection.RemoteIpAddress, reader.ReadForAuthenticatedActor(actor));
            Assert.Null(reader.ReadForAuthenticatedActor(Guid.NewGuid()));
            context.Connection.RemoteIpAddress = proxy;
            Assert.Null(reader.ReadForAuthenticatedActor(actor)); // middleware did not resolve the forwarding hop
            context.Connection.RemoteIpAddress = null;
            Assert.Null(reader.ReadForAuthenticatedActor(actor));
            var unauthenticated = new HostVerifiedRequestNetworkReader(accessor, new Actor(actor, false), Options.Create(forwarding));
            context.Connection.RemoteIpAddress = IPAddress.Parse("192.0.2.10");
            Assert.Null(unauthenticated.ReadForAuthenticatedActor(actor));
        }
        finally { accessor.HttpContext = null; }
    }
}
