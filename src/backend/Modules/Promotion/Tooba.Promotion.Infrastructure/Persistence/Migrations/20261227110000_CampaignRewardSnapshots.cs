using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Tooba.Promotion.Infrastructure.Persistence.Migrations;

/// <summary>Adds a version-bound immutable reward projection only; no historical backfill.</summary>
[DbContext(typeof(PromotionDbContext))]
[Migration("20261227110000_CampaignRewardSnapshots")]
public sealed class CampaignRewardSnapshots : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql("""
            CREATE TABLE promotion.campaign_reward_snapshots (
                revision_id uuid NOT NULL,
                campaign_id uuid NOT NULL,
                terms_fingerprint text NOT NULL,
                format integer NOT NULL,
                algorithm integer NOT NULL,
                payload_hash text NOT NULL,
                payload text NOT NULL,
                CONSTRAINT pk_campaign_reward_snapshots PRIMARY KEY (revision_id),
                CONSTRAINT fk_reward_snapshot_eligibility FOREIGN KEY (revision_id)
                    REFERENCES promotion.eligibility_headers(revision_id) ON DELETE RESTRICT,
                CONSTRAINT ck_reward_snapshot_format CHECK (format > 0 AND algorithm > 0)
            );
            CREATE FUNCTION promotion.fn_reward_snapshot_immutable() RETURNS trigger
            LANGUAGE plpgsql AS $$
            BEGIN
                RAISE EXCEPTION 'confirmed reward snapshot is immutable' USING ERRCODE = '23514';
            END;
            $$;
            CREATE TRIGGER trg_reward_snapshot_immutable
            BEFORE UPDATE OR DELETE ON promotion.campaign_reward_snapshots
            FOR EACH ROW EXECUTE FUNCTION promotion.fn_reward_snapshot_immutable();
            """);

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql("""
            DROP TABLE promotion.campaign_reward_snapshots;
            DROP FUNCTION promotion.fn_reward_snapshot_immutable();
            """);
}
