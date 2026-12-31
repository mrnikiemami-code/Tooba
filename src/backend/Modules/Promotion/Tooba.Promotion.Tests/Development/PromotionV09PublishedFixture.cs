using System.Data;
using Microsoft.EntityFrameworkCore;
using Tooba.Promotion.Domain.Aggregates;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Infrastructure.Directories;
using Tooba.Promotion.Infrastructure.Persistence;
using Xunit;

namespace Tooba.Promotion.Tests.Development;

/// <summary>Provisions exact writer inputs in the isolated V09 database only. Test-only owner
/// eligibility/admission references are not approvals; no triggers or constraints are bypassed.
/// This fixture is not an end-to-end test of the S11 authoring or S14 publication service.</summary>
internal static class PromotionV09PublishedFixture
{
    internal static async Task<long> SeedLastUnitAsync(PromotionDbContext db, PromotionReservePreparedPlan prepared,
        CampaignRewardSnapshot snapshot, CancellationToken token, bool coupon = false)
    {
        var plan = prepared.Receipt;
        var h = plan.Header;
        var pub = Assert.Single(plan.LocalFence.Publications);
        var terms = CampaignRewardSnapshotCodec.Decode(snapshot);
        Assert.NotNull(terms);
        Assert.Equal(pub.PayloadHash, snapshot.PayloadHash);
        Assert.Equal(pub.CampaignId, snapshot.CampaignId);
        Assert.Equal(pub.RevisionId, snapshot.RevisionId);
        if (coupon)
        {
            Assert.True(terms!.HasCoupon);
            Assert.Equal("code", terms.Document.Limits!.ClaimPolicy);
            Assert.Null(terms.Document.Limits.MaxCampaignOrders);
        }
        else Assert.Equal<int?>(1, terms!.Document.Limits!.MaxCampaignOrders);
        var seller = terms.SellerPartyId;
        Assert.NotNull(seller);
        var at = h.AcceptedFrom;
        var created = at.AddDays(-2);
        var start = at.AddDays(-1);
        var until = at.AddHours(1);
        var actor = h.Subject.ActorUserId!.Value;
        var budget = new CampaignRewardWorkBudget(new(100000, 4000000));
        var scopeHash = CampaignEconomicPublicationPolicy.ScopeHash(h.Scope, budget, token);
        var definition = new CampaignCapacityDefinition(pub.CampaignId, h.Currency, h.CurrencyScale, null,
            CampaignCapacityCalendar.Unspecified, null, null, null, null);
        var definitionHash = CampaignEconomicPublicationPolicy.DefinitionHash(definition, budget, token);
        var evidenceHash = new string('e', 64);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
        var commercial = CommercialCampaign.CreateDraft(pub.CampaignId, seller, "V09 test-only capacity",
            start, until, created, h.Scope.Market);
        var revision = CampaignContractRevision.CreateDraft(pub.RevisionId, pub.CampaignId, 1,
            "V09 test-only capacity", seller, h.Scope.Market, h.Currency, start, until, null, pub.TermsFingerprint, created);
        revision.UpdateProfile(null, null, true, created);
        db.Add(commercial);
        db.Add(revision);
        await db.SaveChangesAsync(token);
        if (coupon)
        {
            // Synthetic legacy authoring only in the disposable DB. The accepted reward
            // snapshot still contains no raw code and the M2 writer never queries this text.
            db.Add(CampaignLimits.Create(pub.RevisionId, terms.Document.Limits! with { CouponCode = "TEST-ONLY-V11" }, created));
            await db.SaveChangesAsync(token);
        }

        // The writer does not evaluate the S12 eligibility payload. These bounded seed rows
        // satisfy the real publication FK/material guard; the accepted plan itself was calculated
        // by the domain policies using the same actual encoded reward snapshot.
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO promotion.eligibility_headers (revision_id,terms_fingerprint,audience,rule_count)
            VALUES ({pub.RevisionId},{pub.TermsFingerprint},jsonb_build_object(),1)
            """, token);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO promotion.eligibility_rules (revision_id,promotion_id,promotion_version_id,version_number,payload)
            VALUES ({pub.RevisionId},{terms.PromotionId},{terms.PromotionVersionId},{terms.RuleVersion},jsonb_build_object())
            """, token);
        db.Add(snapshot);
        await db.SaveChangesAsync(token);
        foreach (var lifecycle in new[] { "confirmed", "published", "active" })
        {
            revision.TransitionTo(lifecycle, at);
            await db.SaveChangesAsync(token);
        }
        db.Add(new CampaignCapacityDefinitionRow
        {
            CampaignId = pub.CampaignId, Currency = h.Currency, CurrencyScale = h.CurrencyScale,
            Calendar = (int)CampaignCapacityCalendar.Unspecified, DefinitionVersion = 1,
            DefinitionHash = definitionHash, ProofReference = "TEST-ONLY-V09-DEFINITION", CreatedAt = at
        });
        await db.SaveChangesAsync(token);
        db.Add(new CampaignEconomicPublicationRow
        {
            CampaignId = pub.CampaignId, RevisionId = pub.RevisionId, PublicationVersion = pub.PublicationVersion,
            PublishedCommercialRevision = pub.CommercialRevision, PromotionId = terms.PromotionId,
            PromotionVersionId = terms.PromotionVersionId, RuleVersion = terms.RuleVersion,
            TermsFingerprint = pub.TermsFingerprint, PayloadHash = pub.PayloadHash,
            ScopeFingerprint = scopeHash, DeploymentId = h.Scope.DeploymentId, Edition = h.Scope.Edition.ToString(),
            TenantId = h.Scope.TenantId, StoreId = h.Scope.StoreId, Market = h.Scope.Market,
            PolicyVersion = h.Policy.Version, PolicyFingerprint = h.Policy.Fingerprint,
            CapacityDefinitionHash = definitionHash, AdmissionEvidenceHash = evidenceHash,
            Combinable = true, Currency = h.Currency, CurrencyScale = h.CurrencyScale, ActorId = actor, PublishedAt = at
        });
        await db.SaveChangesAsync(token);
        db.Add(new CampaignEconomicAdmissionProofRow
        {
            CampaignId = pub.CampaignId, RevisionId = pub.RevisionId, Epoch = pub.Epoch,
            CommercialRevision = pub.CommercialRevision, EvidenceHash = evidenceHash, ValidUntil = until,
            RecordedAt = at, ProofPayload = "{\"fixture\":\"TEST-ONLY-V09\"}"
        });
        db.Add(new CampaignEconomicStateRow
        {
            CampaignId = pub.CampaignId, CurrentRevisionId = pub.RevisionId, Epoch = pub.Epoch,
            CommercialRevision = pub.CommercialRevision, AdmissionOpen = true, AdmissionEvidenceHash = evidenceHash,
            AdmissionValidUntil = until, UpdatedAt = at
        });
        foreach (var b in plan.LocalFence.Buckets)
        {
            var i = b.Identity;
            db.Add(new PromotionCapacityRow
            {
                CampaignId = i.CampaignId, BucketKey = b.BucketKey, Kind = (int)i.Kind, Scale = b.Scale,
                Currency = i.Currency, FunderRole = i.PartyType, ProviderId = i.ProviderId, CustomerId = i.CustomerId,
                Period = i.Period, WindowStart = i.WindowStart, WindowEnd = b.WindowEnd, DefinitionVersion = 1,
                LimitMode = b.LimitMode, EffectiveLimitUnits = b.EffectiveLimitUnits, Version = b.OwnerVersion,
                Reserved = 0, Consumed = 0
            });
        }
        await db.SaveChangesAsync(token);
        await tx.CommitAsync(token);
        // Publication state changes advanced the real generation. Accept a new plan against it.
        return await db.Database.SqlQuery<long>($"""
            SELECT version AS "Value" FROM promotion.promotion_generation WHERE id=1
            """).SingleAsync(token);
    }
}
