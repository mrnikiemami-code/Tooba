using Tooba.BuildingBlocks;
using Tooba.CustomerAudience.Contracts.Dtos;
using Tooba.CustomerAudience.Contracts.Errors;
using Tooba.CustomerAudience.Domain.Aggregates;
using Xunit;

namespace Tooba.CustomerAudience.Tests.Domain;

public sealed class AudienceMasterTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UnixEpoch;
    private static readonly AudienceScope Scope = new("tenant-1", "IR", null);

    [Theory]
    [InlineData(AudienceReferenceKind.MembershipLevel)]
    [InlineData(AudienceReferenceKind.CustomerGroup)]
    public void Master_has_stable_identity_and_registry_keyed_labels(AudienceReferenceKind kind)
    {
        var language = Guid.NewGuid();
        var thirdLanguage = Guid.NewGuid();
        var id = Guid.NewGuid();
        var master = AudienceMaster.Create(id, Scope, kind, " silver ", [new(language, " Silver ")], Now);
        master.Rename(1, [new(language, "Silver"), new(thirdLanguage, "Argent")], Now.AddSeconds(1));
        Assert.Equal(id, master.Id);
        Assert.Equal("SILVER", master.Code);
        Assert.Equal(kind, master.Kind);
        Assert.Equal(2, master.Revision);
        Assert.Equal(2, master.Labels.Count);
        Assert.Contains(master.ToReference().Labels, x => x.LanguageId == thirdLanguage && x.Text == "Argent");
    }

    [Fact]
    public void Retire_is_non_destructive_and_versioned()
    {
        var lang = Guid.NewGuid();
        var master = AudienceMaster.Create(Guid.NewGuid(), Scope, AudienceReferenceKind.MembershipLevel, "GOLD", [new(lang, "Gold")], Now);
        master.Retire(1, Now.AddDays(1));
        Assert.False(master.IsActive);
        Assert.Equal(Now.AddDays(1), master.RetiredAt);
        Assert.Single(master.ToReference().Labels);
        Assert.Equal(CustomerAudienceErrorCodes.Conflict, Assert.Throws<ContractOperationException>(() => master.Retire(1, Now)).Code);
        Assert.Equal(CustomerAudienceErrorCodes.Retired, Assert.Throws<ContractOperationException>(() => master.Rename(2, [new(lang, "Other")], Now)).Code);
    }

    [Fact]
    public void Reactivate_restores_a_retired_master_without_changing_identity_or_history()
    {
        var lang = Guid.NewGuid();
        var id = Guid.NewGuid();
        var master = AudienceMaster.Create(id, Scope, AudienceReferenceKind.CustomerGroup, "VIP", [new(lang, "VIP")], Now);
        master.Retire(1, Now.AddDays(1));
        Assert.Equal(CustomerAudienceErrorCodes.Conflict, Assert.Throws<ContractOperationException>(() => master.Reactivate(1, Now)).Code);
        master.Reactivate(2, Now.AddDays(2));
        Assert.True(master.IsActive);
        Assert.Null(master.RetiredAt);
        Assert.Equal(id, master.Id);
        Assert.Equal("VIP", master.Code);
        Assert.Equal(3, master.Revision);
        Assert.Equal(Now.AddDays(2), master.UpdatedAt);
        Assert.Equal(CustomerAudienceErrorCodes.Conflict, Assert.Throws<ContractOperationException>(() => master.Reactivate(3, Now)).Code);
        Assert.Equal(CustomerAudienceErrorCodes.Conflict, Assert.Throws<ContractOperationException>(() => master.Reactivate(1, Now)).Code);
    }

    [Fact]
    public void Reject_empty_seller_unknown_kind_duplicate_language_or_missing_market()
    {
        var lang = Guid.NewGuid();
        Assert.Throws<ContractOperationException>(() => AudienceMaster.RequireScope(Scope with { SellerPartyId = Guid.Empty }, AudienceReferenceKind.CustomerGroup));
        Assert.Throws<ContractOperationException>(() => AudienceMaster.RequireScope(Scope with { Market = "" }, AudienceReferenceKind.CustomerGroup));
        Assert.Throws<ContractOperationException>(() => AudienceMaster.RequireScope(Scope, (AudienceReferenceKind)0));
        Assert.Throws<ContractOperationException>(() => AudienceMaster.Create(Guid.NewGuid(), Scope, AudienceReferenceKind.CustomerGroup,
            "CODE", [new(lang, "One"), new(lang, "Two")], Now));
    }
}
