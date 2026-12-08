using Microsoft.AspNetCore.Hosting.Server;

namespace Tooba.Host.Composition;

// No registration in the product container, no configuration flag or HTTP switch.
// Only a private in-process TestServer can supply this internal composition seam.
internal interface IPrivateHostTestRoutes
{
    void Map(IEndpointRouteBuilder endpoints);
}

internal static class PrivateHostTestRoutes
{
    internal static void MapIfRegistered(WebApplication app)
    {
        if (app.Services.GetService<IPrivateHostTestRoutes>() is not { } routes) return;
        var server = app.Services.GetRequiredService<IServer>().GetType();
        if (!app.Environment.IsDevelopment()
            || server.FullName != "Microsoft.AspNetCore.TestHost.TestServer"
            || server.Assembly.GetName().Name != "Microsoft.AspNetCore.TestHost")
            throw new InvalidOperationException("Private test endpoints require an in-process Development TestServer.");
        routes.Map(app);
    }
}
