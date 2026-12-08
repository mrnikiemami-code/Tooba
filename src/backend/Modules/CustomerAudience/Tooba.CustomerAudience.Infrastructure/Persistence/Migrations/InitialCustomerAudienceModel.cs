using Microsoft.EntityFrameworkCore;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

namespace Tooba.CustomerAudience.Infrastructure.Persistence.Migrations;

/// <summary>Frozen target metadata for the initial migration; never reference mutable current mappings here.</summary>
internal static class InitialCustomerAudienceModel
{
    internal static void Build(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("customer_audience").HasAnnotation("ProductVersion", "8.0.11").HasAnnotation("Relational:MaxIdentifierLength", 63);
        NpgsqlModelBuilderExtensions.UseIdentityByDefaultColumns(modelBuilder);
        modelBuilder.Entity("Tooba.CustomerAudience.Domain.Aggregates.AudienceMaster", b =>
        {
            b.Property<Guid>("Id").ValueGeneratedNever().HasColumnType("uuid").HasColumnName("id");
            b.Property<string>("TenantKey").IsRequired().HasMaxLength(128).HasColumnType("character varying(128)").HasColumnName("tenant_key");
            b.Property<string>("Market").IsRequired().HasMaxLength(16).HasColumnType("character varying(16)").HasColumnName("market");
            b.Property<Guid>("SellerKey").HasColumnType("uuid").HasColumnName("seller_key");
            b.Property<int>("Kind").HasColumnType("integer").HasColumnName("kind");
            b.Property<string>("Code").IsRequired().HasMaxLength(64).HasColumnType("character varying(64)").HasColumnName("code");
            b.Property<bool>("IsActive").HasColumnType("boolean").HasColumnName("is_active");
            b.Property<long>("Revision").IsConcurrencyToken().HasColumnType("bigint").HasColumnName("revision");
            b.Property<DateTimeOffset>("CreatedAt").HasColumnType("timestamp with time zone").HasColumnName("created_at");
            b.Property<DateTimeOffset>("UpdatedAt").HasColumnType("timestamp with time zone").HasColumnName("updated_at");
            b.Property<DateTimeOffset?>("RetiredAt").HasColumnType("timestamp with time zone").HasColumnName("retired_at");
            b.HasKey("Id").HasName("pk_audience_masters");
            b.HasAlternateKey("Id", "TenantKey", "Market", "SellerKey", "Kind").HasName("ak_audience_master_scope");
            b.HasIndex("TenantKey", "Market", "SellerKey", "Kind", "Code").IsUnique().HasDatabaseName("ux_audience_master_code");
            b.HasIndex("TenantKey", "Market", "SellerKey", "Kind", "IsActive", "Id").HasDatabaseName("ix_audience_master_active");
            b.ToTable("audience_masters", "customer_audience", t =>
            {
                t.HasCheckConstraint("ck_audience_master_kind", "kind IN (1, 2)");
                t.HasCheckConstraint("ck_audience_master_revision", "revision >= 1");
                t.HasCheckConstraint("ck_audience_master_retirement", "(is_active AND retired_at IS NULL) OR (NOT is_active AND retired_at IS NOT NULL)");
            });
        });

        modelBuilder.Entity("Tooba.CustomerAudience.Domain.Aggregates.AudienceCustomerState", b =>
        {
            b.Property<string>("TenantKey").IsRequired().HasMaxLength(128).HasColumnType("character varying(128)").HasColumnName("tenant_key");
            b.Property<string>("Market").IsRequired().HasMaxLength(16).HasColumnType("character varying(16)").HasColumnName("market");
            b.Property<Guid>("SellerKey").HasColumnType("uuid").HasColumnName("seller_key");
            b.Property<Guid>("CustomerUserId").HasColumnType("uuid").HasColumnName("customer_user_id");
            b.Property<long>("Revision").IsConcurrencyToken().HasColumnType("bigint").HasColumnName("revision");
            b.HasKey("TenantKey", "Market", "SellerKey", "CustomerUserId").HasName("pk_audience_customer_states");
            b.ToTable("audience_customer_states", "customer_audience", t =>
            {
                t.HasCheckConstraint("ck_audience_state_revision", "revision >= 0");
            });
        });

        modelBuilder.Entity("Tooba.CustomerAudience.Domain.Aggregates.AudienceMasterLabel", b =>
        {
            b.Property<Guid>("MasterId").HasColumnType("uuid").HasColumnName("master_id");
            b.Property<Guid>("LanguageId").HasColumnType("uuid").HasColumnName("language_id");
            b.Property<string>("Text").IsRequired().HasMaxLength(128).HasColumnType("character varying(128)").HasColumnName("text");
            b.HasKey("MasterId", "LanguageId").HasName("pk_audience_master_labels");
            b.ToTable("audience_master_labels", "customer_audience");
        });

        modelBuilder.Entity("Tooba.CustomerAudience.Domain.Aggregates.AudienceAssignmentPeriod", b =>
        {
            b.Property<Guid>("Id").ValueGeneratedNever().HasColumnType("uuid").HasColumnName("id");
            b.Property<string>("TenantKey").IsRequired().HasMaxLength(128).HasColumnType("character varying(128)").HasColumnName("tenant_key");
            b.Property<string>("Market").IsRequired().HasMaxLength(16).HasColumnType("character varying(16)").HasColumnName("market");
            b.Property<Guid>("SellerKey").HasColumnType("uuid").HasColumnName("seller_key");
            b.Property<Guid>("CustomerUserId").HasColumnType("uuid").HasColumnName("customer_user_id");
            b.Property<Guid>("ReferenceId").HasColumnType("uuid").HasColumnName("reference_id");
            b.Property<int>("Kind").HasColumnType("integer").HasColumnName("kind");
            b.Property<DateTimeOffset>("From").HasColumnType("timestamp with time zone").HasColumnName("from");
            b.Property<DateTimeOffset?>("To").HasColumnType("timestamp with time zone").HasColumnName("to");
            b.Property<Guid>("AssignedBy").HasColumnType("uuid").HasColumnName("assigned_by");
            b.Property<Guid?>("EndedBy").HasColumnType("uuid").HasColumnName("ended_by");
            b.HasKey("Id").HasName("pk_audience_assignment_periods");
            b.HasIndex("ReferenceId", "TenantKey", "Market", "SellerKey", "Kind").HasDatabaseName("ix_audience_period_master_scope");
            b.HasIndex("TenantKey", "Market", "SellerKey", "CustomerUserId").IsUnique().HasFilter("kind = 1 AND \"to\" IS NULL").HasDatabaseName("ux_audience_current_level");
            b.HasIndex("TenantKey", "Market", "SellerKey", "CustomerUserId", "ReferenceId").IsUnique().HasFilter("kind = 2 AND \"to\" IS NULL").HasDatabaseName("ux_audience_current_group");
            b.HasIndex("TenantKey", "Market", "SellerKey", "CustomerUserId", "From", "Id").HasDatabaseName("ix_audience_customer_history");
            b.HasIndex("ReferenceId", "CustomerUserId").HasFilter("\"to\" IS NULL").HasDatabaseName("ix_audience_current_reference");
            b.ToTable("audience_assignment_periods", "customer_audience", t =>
            {
                t.HasCheckConstraint("ck_audience_period_kind", "kind IN (1, 2)");
                t.HasCheckConstraint("ck_audience_period_end", "(\"to\" IS NULL AND ended_by IS NULL) OR (\"to\" IS NOT NULL AND ended_by IS NOT NULL AND \"to\" >= \"from\")");
            });
        });

        modelBuilder.Entity("Tooba.CustomerAudience.Domain.Aggregates.AudienceMasterLabel", b =>
        {
            b.HasOne("Tooba.CustomerAudience.Domain.Aggregates.AudienceMaster", null).WithMany("Labels")
                .HasForeignKey("MasterId")
                .OnDelete(DeleteBehavior.Cascade).IsRequired().HasConstraintName("fk_audience_label_master");
        });
        modelBuilder.Entity("Tooba.CustomerAudience.Domain.Aggregates.AudienceAssignmentPeriod", b =>
        {
            b.HasOne("Tooba.CustomerAudience.Domain.Aggregates.AudienceCustomerState", null).WithMany()
                .HasForeignKey("TenantKey", "Market", "SellerKey", "CustomerUserId")
                .OnDelete(DeleteBehavior.Restrict).IsRequired().HasConstraintName("fk_audience_period_state");
            b.HasOne("Tooba.CustomerAudience.Domain.Aggregates.AudienceMaster", null).WithMany()
                .HasForeignKey("ReferenceId", "TenantKey", "Market", "SellerKey", "Kind").HasPrincipalKey("Id", "TenantKey", "Market", "SellerKey", "Kind")
                .OnDelete(DeleteBehavior.Restrict).IsRequired().HasConstraintName("fk_audience_period_master");
        });
        modelBuilder.Entity("Tooba.CustomerAudience.Domain.Aggregates.AudienceMaster", b => b.Navigation("Labels"));
    }
}
