using Microsoft.AspNetCore.Http;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Security;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Endpoints.Admin;
using Tooba.Promotion.Endpoints.Authoring;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed class CampaignCustomerAccessTests
{
    [Fact]
    public async Task Resolves_actor_from_server_and_rechecks_both_boundaries_for_every_request()
    {
        var actor = Guid.NewGuid();
        var campaign = Guid.NewGuid();
        var promotion = new PromotionGate();
        var directory = new DirectoryGate(actor);
        var access = new CampaignCustomerAccess(promotion, directory);
        var http = new DefaultHttpContext();

        var first = await access.RequirePlatformAsync(http, campaign, CancellationToken.None);
        Assert.Equal(actor, first.Scope.ActorUserId);
        Assert.Equal(campaign, first.Scope.Campaign.CampaignId);
        Assert.Null(first.Scope.Campaign.CallerSellerId);
        Assert.Equal(actor, first.Grant.ActorUserId);
        Assert.Equal(campaign, first.Grant.CampaignId);
        Assert.Null(first.Grant.SellerPartyId);
        Assert.Null(first.Grant.Market);
        CampaignCustomerDirectoryGrantPolicy.RequireCampaignOwner(first.Scope, first.Grant, null);
        Assert.Throws<ContractOperationException>(() =>
            CampaignCustomerDirectoryGrantPolicy.RequireCampaignOwner(first.Scope, first.Grant, Guid.NewGuid()));

        directory.Actor = Guid.NewGuid();
        var second = await access.RequirePlatformAsync(http, campaign, CancellationToken.None);
        Assert.NotEqual(first.Scope.ActorUserId, second.Scope.ActorUserId);
        Assert.Equal(directory.Actor, second.Grant.ActorUserId);
        Assert.Equal(2, promotion.Calls);
        Assert.Equal(2, directory.Calls);
    }

    [Fact]
    public async Task Revoked_or_unavailable_directory_never_returns_a_cached_grant()
    {
        var promotion = new PromotionGate();
        var directory = new DirectoryGate(Guid.NewGuid());
        var access = new CampaignCustomerAccess(promotion, directory);
        var http = new DefaultHttpContext();
        var campaign = Guid.NewGuid();
        await access.RequirePlatformAsync(http, campaign, CancellationToken.None);
        directory.Failure = new SemanticException(new SemanticError(PromotionErrorCodes.Missing));
        var error = await Assert.ThrowsAsync<SemanticException>(() =>
            access.RequirePlatformAsync(http, campaign, CancellationToken.None));
        Assert.Same(directory.Failure, error);
        Assert.Equal(2, promotion.Calls);
        Assert.Equal(2, directory.Calls);
    }

    [Fact]
    public async Task Campaign_denial_stops_before_directory_access_and_empty_identity_fails_closed()
    {
        var promotion = new PromotionGate { Failure = new SemanticException(new SemanticError(PromotionErrorCodes.Missing)) };
        var directory = new DirectoryGate(Guid.NewGuid());
        var access = new CampaignCustomerAccess(promotion, directory);
        var http = new DefaultHttpContext();
        await Assert.ThrowsAsync<SemanticException>(() =>
            access.RequirePlatformAsync(http, Guid.NewGuid(), CancellationToken.None));
        Assert.Equal(0, directory.Calls);
        promotion.Failure = null;
        directory.Actor = Guid.Empty;
        await Assert.ThrowsAsync<SemanticException>(() =>
            access.RequirePlatformAsync(http, Guid.NewGuid(), CancellationToken.None));
        directory.Actor = Guid.NewGuid();
        await Assert.ThrowsAsync<SemanticException>(() =>
            access.RequirePlatformAsync(http, Guid.Empty, CancellationToken.None));
    }

    private sealed class PromotionGate : IPromotionAdminAuthorizer
    {
        public int Calls { get; private set; }
        public Exception? Failure { get; set; }
        public Task RequireAuthorizedAsync(HttpContext context, CancellationToken cancellationToken)
        {
            Calls++;
            return Failure is null ? Task.CompletedTask : Task.FromException(Failure);
        }
    }

    private sealed class DirectoryGate(Guid actor) : IAdminPanelAccess
    {
        public Guid Actor { get; set; } = actor;
        public int Calls { get; private set; }
        public Exception? Failure { get; set; }
        public Task<Guid> RequireAuthorizedAsync(HttpRequest request, CancellationToken cancellationToken)
        {
            Calls++;
            return Failure is null ? Task.FromResult(Actor) : Task.FromException<Guid>(Failure);
        }
    }
}
