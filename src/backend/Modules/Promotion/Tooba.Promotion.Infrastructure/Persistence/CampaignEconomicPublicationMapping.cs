using Microsoft.EntityFrameworkCore;
using Tooba.Promotion.Domain.Aggregates;

namespace Tooba.Promotion.Infrastructure.Persistence;

internal static class CampaignEconomicPublicationMapping
{
    internal static void Map(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<CampaignEconomicGenerationRow>(b =>
        {
            b.Property(x => x.Id).HasColumnType("integer").HasColumnName("id").ValueGeneratedNever();
            b.Property(x => x.Version).HasColumnType("bigint").HasColumnName("version").IsConcurrencyToken();
            b.Property(x => x.LastMutationXid).HasColumnType("text").HasColumnName("last_mutation_xid");
            b.HasKey(x => x.Id).HasName("pk_promotion_generation");
            b.ToTable("promotion_generation", "promotion", t =>
            {
                t.HasCheckConstraint("ck_pgen_one", "id = 1 AND version > 0");
            });
        });
        modelBuilder.Entity<CampaignCapacityDefinitionRow>(b =>
        {
            b.Property(x => x.CampaignId).HasColumnType("uuid").HasColumnName("campaign_id").ValueGeneratedNever();
            b.Property(x => x.Currency).HasColumnType("text").HasColumnName("currency").IsRequired();
            b.Property(x => x.CurrencyScale).HasColumnType("integer").HasColumnName("currency_scale");
            b.Property(x => x.CustomerPeriod).HasColumnType("text").HasColumnName("customer_period");
            b.Property(x => x.Calendar).HasColumnType("integer").HasColumnName("calendar");
            b.Property(x => x.ZoneId).HasColumnType("text").HasColumnName("zone_id");
            b.Property(x => x.ZoneRulesVersion).HasColumnType("text").HasColumnName("zone_rules_version");
            b.Property(x => x.WeekStart).HasColumnType("integer").HasColumnName("week_start");
            b.Property(x => x.CampaignStart).HasColumnType("timestamp with time zone").HasColumnName("campaign_start");
            b.Property(x => x.DefinitionVersion).HasColumnType("bigint").HasColumnName("definition_version");
            b.Property(x => x.ProofReference).HasColumnType("text").HasColumnName("proof_reference").IsRequired();
            b.Property(x => x.DefinitionHash).HasColumnType("text").HasColumnName("definition_hash").IsRequired();
            b.Property(x => x.CreatedAt).HasColumnType("timestamp with time zone").HasColumnName("created_at");
            b.HasKey(x => x.CampaignId).HasName("pk_campaign_capacity_definitions");
            b.ToTable("campaign_capacity_definitions", "promotion", t =>
            {
                t.HasCheckConstraint("ck_pcdef_currency", "currency ~ '^[A-Z]{3}$' AND currency_scale BETWEEN 0 AND 4");
                t.HasCheckConstraint("ck_pcdef_version", "definition_version > 0 AND char_length(proof_reference) > 0 AND definition_hash ~ '^[0-9a-f]{64}$'");
                t.HasCheckConstraint("ck_pcdef_calendar", "((customer_period IS NULL OR customer_period = 'campaign') AND calendar = 0 AND zone_id IS NULL AND zone_rules_version IS NULL AND week_start IS NULL AND ((customer_period IS NULL AND campaign_start IS NULL) OR (customer_period IS NOT NULL AND customer_period = 'campaign' AND campaign_start IS NOT NULL))) OR (customer_period IS NOT NULL AND customer_period IN ('day','week','month') AND calendar IN (1,2) AND zone_id IS NOT NULL AND char_length(zone_id)>0 AND zone_rules_version IS NOT NULL AND char_length(zone_rules_version)>0 AND campaign_start IS NULL AND ((customer_period = 'week' AND week_start BETWEEN 0 AND 6 AND week_start IS NOT NULL) OR (customer_period <> 'week' AND week_start IS NULL)))");
            });
            b.HasOne<CommercialCampaign>().WithMany().HasForeignKey(x => x.CampaignId).OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_pcdef_campaign");
        });
        modelBuilder.Entity<CampaignEconomicPublicationRow>(b =>
        {
            b.Property(x => x.RevisionId).HasColumnType("uuid").HasColumnName("revision_id").ValueGeneratedNever();
            b.Property(x => x.CampaignId).HasColumnType("uuid").HasColumnName("campaign_id");
            b.Property(x => x.PublicationVersion).HasColumnType("bigint").HasColumnName("publication_version");
            b.Property(x => x.PublishedCommercialRevision).HasColumnType("bigint").HasColumnName("published_commercial_revision");
            b.Property(x => x.PromotionId).HasColumnType("uuid").HasColumnName("promotion_id");
            b.Property(x => x.PromotionVersionId).HasColumnType("uuid").HasColumnName("promotion_version_id");
            b.Property(x => x.RuleVersion).HasColumnType("integer").HasColumnName("rule_version");
            b.Property(x => x.TermsFingerprint).HasColumnType("text").HasColumnName("terms_fingerprint").IsRequired();
            b.Property(x => x.PayloadHash).HasColumnType("text").HasColumnName("payload_hash").IsRequired();
            b.Property(x => x.ScopeFingerprint).HasColumnType("text").HasColumnName("scope_fingerprint").IsRequired();
            b.Property(x => x.DeploymentId).HasColumnType("text").HasColumnName("deployment_id");
            b.Property(x => x.Edition).HasColumnType("text").HasColumnName("edition");
            b.Property(x => x.TenantId).HasColumnType("text").HasColumnName("tenant_id");
            b.Property(x => x.StoreId).HasColumnType("uuid").HasColumnName("store_id");
            b.Property(x => x.Market).HasColumnType("text").HasColumnName("market");
            b.Property(x => x.PolicyVersion).HasColumnType("bigint").HasColumnName("policy_version");
            b.Property(x => x.PolicyFingerprint).HasColumnType("text").HasColumnName("policy_fingerprint").IsRequired();
            b.Property(x => x.CapacityDefinitionHash).HasColumnType("text").HasColumnName("capacity_definition_hash").IsRequired();
            b.Property(x => x.AdmissionEvidenceHash).HasColumnType("text").HasColumnName("admission_evidence_hash").IsRequired();
            b.Property(x => x.Combinable).HasColumnType("boolean").HasColumnName("combinable");
            b.Property(x => x.Currency).HasColumnType("text").HasColumnName("currency").IsRequired();
            b.Property(x => x.CurrencyScale).HasColumnType("integer").HasColumnName("currency_scale");
            b.Property(x => x.ActorId).HasColumnType("uuid").HasColumnName("actor_id");
            b.Property(x => x.PublishedAt).HasColumnType("timestamp with time zone").HasColumnName("published_at");
            b.HasKey(x => x.RevisionId).HasName("pk_campaign_publications");
            b.HasAlternateKey(x => new { x.CampaignId, x.RevisionId }).HasName("ak_cpub_campaign_revision");
            b.HasIndex(x => new { x.ScopeFingerprint, x.PolicyVersion, x.PolicyFingerprint }).HasDatabaseName("ix_cpub_policy_scope");
            b.HasIndex(x => new { x.ScopeFingerprint, x.CampaignId }).HasDatabaseName("ix_cpub_scope_campaign");
            b.ToTable("campaign_publications", "promotion", t =>
            {
                t.HasCheckConstraint("ck_cpub_owner_route", "(deployment_id IS NULL AND edition IS NULL AND tenant_id IS NULL AND store_id IS NULL AND market IS NULL) OR (deployment_id IS NOT NULL AND char_length(btrim(deployment_id)) BETWEEN 1 AND 128 AND char_length(deployment_id) <= 128 AND edition IS NOT NULL AND store_id IS NOT NULL AND store_id <> '00000000-0000-0000-0000-000000000000'::uuid AND market IS NOT NULL AND char_length(btrim(market)) > 0 AND ((edition = 'Marketplace' AND tenant_id IS NULL) OR (edition = 'SingleStore' AND tenant_id IS NOT NULL AND char_length(btrim(tenant_id)) BETWEEN 1 AND 128 AND char_length(tenant_id) <= 128)))");
                t.HasCheckConstraint("ck_cpub_versions", "publication_version > 0 AND published_commercial_revision > 0 AND rule_version > 0 AND policy_version > 0");
                t.HasCheckConstraint("ck_cpub_hashes", "terms_fingerprint ~ '^[0-9a-f]{64}$' AND payload_hash ~ '^[0-9a-f]{64}$' AND scope_fingerprint ~ '^[0-9a-f]{64}$' AND policy_fingerprint ~ '^[0-9a-f]{64}$' AND capacity_definition_hash ~ '^[0-9a-f]{64}$' AND admission_evidence_hash ~ '^[0-9a-f]{64}$'");
                t.HasCheckConstraint("ck_cpub_currency", "currency ~ '^[A-Z]{3}$' AND currency_scale BETWEEN 0 AND 4");
                t.HasCheckConstraint("ck_cpub_ids", "revision_id <> '00000000-0000-0000-0000-000000000000'::uuid AND campaign_id <> '00000000-0000-0000-0000-000000000000'::uuid AND promotion_id <> '00000000-0000-0000-0000-000000000000'::uuid AND promotion_version_id <> '00000000-0000-0000-0000-000000000000'::uuid AND actor_id <> '00000000-0000-0000-0000-000000000000'::uuid");
            });
            b.HasOne<CampaignContractRevision>().WithMany().HasForeignKey(x => x.RevisionId).OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_cpub_revision");
            b.HasOne<CommercialCampaign>().WithMany().HasForeignKey(x => x.CampaignId).OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_cpub_campaign");
            b.HasOne<CampaignCapacityDefinitionRow>().WithMany().HasForeignKey(x => x.CampaignId).OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_cpub_definition");
        });
        modelBuilder.Entity<CampaignEconomicStateRow>(b =>
        {
            b.Property(x => x.CampaignId).HasColumnType("uuid").HasColumnName("campaign_id").ValueGeneratedNever();
            b.Property(x => x.CurrentRevisionId).HasColumnType("uuid").HasColumnName("current_revision_id");
            b.Property(x => x.AdmissionOpen).HasColumnType("boolean").HasColumnName("admission_open");
            b.Property(x => x.AdmissionEvidenceHash).HasColumnType("text").HasColumnName("admission_evidence_hash");
            b.Property(x => x.AdmissionValidUntil).HasColumnType("timestamp with time zone").HasColumnName("admission_valid_until");
            b.Property(x => x.Epoch).HasColumnType("bigint").HasColumnName("epoch").IsConcurrencyToken();
            b.Property(x => x.CommercialRevision).HasColumnType("bigint").HasColumnName("commercial_revision");
            b.Property(x => x.UpdatedAt).HasColumnType("timestamp with time zone").HasColumnName("updated_at");
            b.HasKey(x => x.CampaignId).HasName("pk_campaign_execution_state");
            b.HasIndex(x => new { x.CampaignId, x.CurrentRevisionId }).HasDatabaseName("ix_cstate_publication");
            b.HasIndex(x => new { x.AdmissionOpen, x.CampaignId }).HasFilter("admission_open").HasDatabaseName("ix_cstate_open");
            b.ToTable("campaign_execution_state", "promotion", t =>
            {
                t.HasCheckConstraint("ck_cstate_version", "epoch > 0 AND commercial_revision > 0");
                t.HasCheckConstraint("ck_cstate_open", "(NOT admission_open AND admission_evidence_hash IS NULL AND admission_valid_until IS NULL) OR (admission_open AND current_revision_id IS NOT NULL AND admission_evidence_hash IS NOT NULL AND admission_evidence_hash ~ '^[0-9a-f]{64}$' AND admission_valid_until IS NOT NULL AND admission_valid_until > updated_at)");
            });
            b.HasOne<CommercialCampaign>().WithMany().HasForeignKey(x => x.CampaignId).OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_cstate_campaign");
            b.HasOne<CampaignEconomicPublicationRow>().WithMany().HasForeignKey(x => new { x.CampaignId, x.CurrentRevisionId }).HasPrincipalKey(x => new { x.CampaignId, x.RevisionId }).OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_cstate_publication");
        });
        modelBuilder.Entity<CampaignEconomicAdmissionProofRow>(b =>
        {
            b.Property(x => x.CampaignId).HasColumnType("uuid").HasColumnName("campaign_id");
            b.Property(x => x.Epoch).HasColumnType("bigint").HasColumnName("epoch");
            b.Property(x => x.RevisionId).HasColumnType("uuid").HasColumnName("revision_id");
            b.Property(x => x.CommercialRevision).HasColumnType("bigint").HasColumnName("commercial_revision");
            b.Property(x => x.EvidenceHash).HasColumnType("text").HasColumnName("evidence_hash").IsRequired();
            b.Property(x => x.ValidUntil).HasColumnType("timestamp with time zone").HasColumnName("valid_until");
            b.Property(x => x.RecordedAt).HasColumnType("timestamp with time zone").HasColumnName("recorded_at");
            b.Property(x => x.ProofPayload).HasColumnType("jsonb").HasColumnName("proof_payload").IsRequired();
            b.HasKey(x => new { x.CampaignId, x.Epoch }).HasName("pk_economic_admission_proofs");
            b.HasIndex(x => new { x.CampaignId, x.RevisionId }).HasDatabaseName("ix_economic_proofs_publication");
            b.ToTable("campaign_economic_admission_proofs", "promotion", t =>
            {
                t.HasCheckConstraint("ck_economic_proof_version", "epoch > 0 AND commercial_revision > 0 AND valid_until > recorded_at");
                t.HasCheckConstraint("ck_economic_proof_payload", "evidence_hash ~ '^[0-9a-f]{64}$' AND jsonb_typeof(proof_payload) = 'object'");
            });
            b.HasOne<CampaignEconomicPublicationRow>().WithMany().HasForeignKey(x => new { x.CampaignId, x.RevisionId })
                .HasPrincipalKey(x => new { x.CampaignId, x.RevisionId }).OnDelete(DeleteBehavior.Restrict)
                .HasConstraintName("fk_economic_proofs_publication");
        });
        modelBuilder.Entity<CampaignEconomicPolicyRevocationRow>(b =>
        {
            b.Property(x => x.ScopeFingerprint).HasColumnType("text").HasColumnName("scope_fingerprint").IsRequired();
            b.Property(x => x.PolicyVersion).HasColumnType("bigint").HasColumnName("policy_version");
            b.Property(x => x.PolicyFingerprint).HasColumnType("text").HasColumnName("policy_fingerprint").IsRequired();
            b.Property(x => x.ProofReference).HasColumnType("text").HasColumnName("proof_reference").IsRequired();
            b.Property(x => x.RevokedAt).HasColumnType("timestamp with time zone").HasColumnName("revoked_at");
            b.HasKey(x => new { x.ScopeFingerprint, x.PolicyVersion, x.PolicyFingerprint }).HasName("pk_economic_policy_revocations");
            b.ToTable("campaign_economic_policy_revocations", "promotion", t =>
            {
                t.HasCheckConstraint("ck_economic_revocation_identity", "scope_fingerprint ~ '^[0-9a-f]{64}$' AND policy_version > 0 AND policy_fingerprint ~ '^[0-9a-f]{64}$' AND char_length(btrim(proof_reference)) > 0");
            });
        });
    }
}
