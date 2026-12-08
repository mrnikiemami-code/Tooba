using Microsoft.EntityFrameworkCore;

namespace Tooba.CustomerAudience.Infrastructure.Persistence.Migrations;

/// <summary>Frozen additive target model; independent of mutable runtime mappings.</summary>
internal static class BulkCustomerAudienceModel
{
    internal static void Build(ModelBuilder modelBuilder)
    {
        InitialCustomerAudienceModel.Build(modelBuilder);
        modelBuilder.Entity("Tooba.CustomerAudience.Domain.Aggregates.AudienceBulkOperation", b =>
        {
            b.Property<Guid>("OperationId").ValueGeneratedNever().HasColumnType("uuid").HasColumnName("operation_id");
            b.Property<string>("TenantKey").IsRequired().HasMaxLength(128).HasColumnType("character varying(128)").HasColumnName("tenant_key");
            b.Property<string>("Market").IsRequired().HasMaxLength(16).HasColumnType("character varying(16)").HasColumnName("market");
            b.Property<Guid>("SellerKey").HasColumnType("uuid").HasColumnName("seller_key");
            b.Property<Guid>("Actor").HasColumnType("uuid").HasColumnName("actor");
            b.Property<int>("Action").HasColumnType("integer").HasColumnName("action");
            b.Property<Guid?>("ReferenceId").HasColumnType("uuid").HasColumnName("reference_id");
            b.Property<long?>("TargetRevision").HasColumnType("bigint").HasColumnName("target_revision");
            b.Property<string>("QueryFingerprint").IsRequired().HasMaxLength(128).HasColumnType("character varying(128)").HasColumnName("query_fingerprint");
            b.Property<string>("SelectionFingerprint").IsRequired().HasMaxLength(64).HasColumnType("character varying(64)").HasColumnName("selection_fingerprint");
            b.Property<int>("MatchedCount").HasColumnType("integer").HasColumnName("matched_count");
            b.Property<int>("Status").HasColumnType("integer").HasColumnName("status");
            b.Property<long>("Revision").IsConcurrencyToken().HasColumnType("bigint").HasColumnName("revision");
            b.Property<DateTimeOffset>("PreparedAt").HasColumnType("timestamp with time zone").HasColumnName("prepared_at");
            b.Property<DateTimeOffset>("ExpiresAt").HasColumnType("timestamp with time zone").HasColumnName("expires_at");
            b.Property<DateTimeOffset?>("FinishedAt").HasColumnType("timestamp with time zone").HasColumnName("finished_at");
            b.Property<int?>("ChangedCount").HasColumnType("integer").HasColumnName("changed_count");
            b.HasKey("OperationId").HasName("pk_audience_bulk_operations");
            b.HasIndex("Status", "ExpiresAt", "OperationId").HasDatabaseName("ix_audience_bulk_expiry");
            b.ToTable("audience_bulk_operations", "customer_audience", t =>
            {
                t.HasCheckConstraint("ck_audience_bulk_action", "action IN (1, 2, 3, 4) AND ((action = 2 AND reference_id IS NULL AND target_revision IS NULL) OR (action <> 2 AND reference_id IS NOT NULL AND target_revision IS NOT NULL AND target_revision > 0))");
                t.HasCheckConstraint("ck_audience_bulk_counts", "matched_count > 0 AND (changed_count IS NULL OR (changed_count >= 0 AND changed_count <= matched_count))");
                t.HasCheckConstraint("ck_audience_bulk_time", "expires_at > prepared_at AND (finished_at IS NULL OR finished_at >= prepared_at)");
                t.HasCheckConstraint("ck_audience_bulk_lifecycle", "(status = 1 AND revision = 1 AND finished_at IS NULL AND changed_count IS NULL) OR (status = 2 AND revision = 2 AND finished_at IS NOT NULL AND finished_at < expires_at AND changed_count IS NOT NULL) OR (status = 3 AND revision = 2 AND finished_at IS NOT NULL AND finished_at < expires_at AND changed_count IS NULL) OR (status = 4 AND revision = 2 AND finished_at IS NOT NULL AND finished_at >= expires_at AND changed_count IS NULL)");
                t.HasCheckConstraint("ck_audience_bulk_digest", "length(selection_fingerprint) = 64 AND length(query_fingerprint) > 0");
            });
        });
        modelBuilder.Entity("Tooba.CustomerAudience.Domain.Aggregates.AudienceBulkStagedCustomer", b =>
        {
            b.Property<Guid>("OperationId").HasColumnType("uuid").HasColumnName("operation_id");
            b.Property<Guid>("CustomerUserId").HasColumnType("uuid").HasColumnName("customer_user_id");
            b.Property<long>("ExpectedRevision").HasColumnType("bigint").HasColumnName("expected_revision");
            b.HasKey("OperationId", "CustomerUserId").HasName("pk_audience_bulk_rows");
            b.ToTable("audience_bulk_rows", "customer_audience", t =>
            {
                t.HasCheckConstraint("ck_audience_bulk_row_revision", "expected_revision >= 0 AND expected_revision < 9223372036854775807");
            });
        });
        modelBuilder.Entity("Tooba.CustomerAudience.Domain.Aggregates.AudienceBulkStagedCustomer", b =>
        {
            b.HasOne("Tooba.CustomerAudience.Domain.Aggregates.AudienceBulkOperation", null).WithMany()
                .HasForeignKey("OperationId").OnDelete(DeleteBehavior.Restrict).IsRequired()
                .HasConstraintName("fk_audience_bulk_row_operation");
        });
    }
}
