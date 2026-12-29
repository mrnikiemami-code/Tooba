using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Tooba.Promotion.Infrastructure.Persistence.Migrations;

/// <summary>Forward-only routing metadata and durable admission invalidation. No historical grant or owner is inferred.</summary>
[DbContext(typeof(PromotionDbContext))]
[Migration("20261229121000_PromotionEconomicPublicationRouting")]
public sealed class PromotionEconomicPublicationRouting : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        -- A pre-routing open publication cannot be assigned an owner by inference.
        -- Stop rather than silently close a real commitment or send a foreign event.
        LOCK TABLE promotion.campaign_publications, promotion.campaign_execution_state IN ACCESS EXCLUSIVE MODE NOWAIT;
        DO $$ BEGIN
            IF EXISTS (SELECT 1 FROM promotion.campaign_execution_state WHERE admission_open)
            THEN RAISE EXCEPTION 'Existing economic admission requires approved owner reconciliation' USING ERRCODE = '23514';
            END IF;
        END $$;

        ALTER TABLE promotion.campaign_publications
            ADD COLUMN deployment_id text, ADD COLUMN edition text, ADD COLUMN tenant_id text,
            ADD COLUMN store_id uuid, ADD COLUMN market text;
        ALTER TABLE promotion.campaign_publications ADD CONSTRAINT ck_cpub_owner_route
            CHECK ((deployment_id IS NULL AND edition IS NULL AND tenant_id IS NULL AND store_id IS NULL AND market IS NULL) OR (deployment_id IS NOT NULL AND char_length(btrim(deployment_id)) BETWEEN 1 AND 128 AND char_length(deployment_id) <= 128 AND edition IS NOT NULL AND store_id IS NOT NULL AND store_id <> '00000000-0000-0000-0000-000000000000'::uuid AND market IS NOT NULL AND char_length(btrim(market)) > 0 AND ((edition = 'Marketplace' AND tenant_id IS NULL) OR (edition = 'SingleStore' AND tenant_id IS NOT NULL AND char_length(btrim(tenant_id)) BETWEEN 1 AND 128 AND char_length(tenant_id) <= 128))));

        CREATE FUNCTION promotion.fn_economic_publication_route_guard() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            IF NEW.deployment_id IS NULL OR NOT EXISTS (
                SELECT 1 FROM promotion.campaign_contract_revisions r
                WHERE r.revision_id = NEW.revision_id AND r.campaign_id = NEW.campaign_id AND r.market = NEW.market
            ) THEN RAISE EXCEPTION 'economic publication route missing or invalid' USING ERRCODE = '23514';
            END IF;
            RETURN NEW;
        END $$;
        CREATE TRIGGER trg_economic_publication_route_guard BEFORE INSERT ON promotion.campaign_publications
            FOR EACH ROW EXECUTE FUNCTION promotion.fn_economic_publication_route_guard();

        CREATE FUNCTION promotion.fn_economic_state_route_guard() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            IF NEW.admission_open AND NOT EXISTS (
                SELECT 1 FROM promotion.campaign_publications p
                WHERE p.campaign_id = NEW.campaign_id AND p.revision_id = NEW.current_revision_id
                    AND p.deployment_id IS NOT NULL
            ) THEN RAISE EXCEPTION 'economic admission has no verified publication route' USING ERRCODE = '23514';
            END IF;
            RETURN NEW;
        END $$;
        -- Any local state mutation fences outstanding plans, even if not invoked through
        -- the application. Existing generation lock is NOWAIT and transaction-deduplicated.
        CREATE TRIGGER trg_economic_state_fence BEFORE INSERT OR UPDATE OR DELETE ON promotion.campaign_execution_state
            FOR EACH STATEMENT EXECUTE FUNCTION promotion.fn_economic_generation_trigger();
        CREATE TRIGGER trg_economic_state_route_guard BEFORE INSERT OR UPDATE ON promotion.campaign_execution_state
            FOR EACH ROW EXECUTE FUNCTION promotion.fn_economic_state_route_guard();

        CREATE FUNCTION promotion.fn_economic_admission_closed_outbox() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            -- Use the old admitted revision, not a possibly changed pointer. The route
            -- is immutable and comes from the original trusted publication, never session/Host hints.
            IF EXISTS (
                SELECT 1 FROM old_state o JOIN new_state n USING (campaign_id)
                LEFT JOIN promotion.campaign_publications p
                    ON p.campaign_id = o.campaign_id AND p.revision_id = o.current_revision_id
                WHERE o.admission_open AND NOT n.admission_open AND p.deployment_id IS NULL
            ) THEN RAISE EXCEPTION 'economic invalidation route missing' USING ERRCODE = '23514';
            END IF;
            INSERT INTO promotion.outbox_messages
                (id, occurred_at, event_type, payload, version, tenant_id, deployment_id, edition, attempt_count)
            SELECT gen_random_uuid(), n.updated_at, 'promotion.economic-state.changed.v1',
                jsonb_build_object('campaignId', o.campaign_id, 'revisionId', o.current_revision_id,
                    'epoch', n.epoch, 'admissionOpen', false)::text,
                1, p.tenant_id, p.deployment_id, p.edition, 0
            FROM old_state o JOIN new_state n USING (campaign_id)
            JOIN promotion.campaign_publications p
                ON p.campaign_id = o.campaign_id AND p.revision_id = o.current_revision_id
            WHERE o.admission_open AND NOT n.admission_open;
            RETURN NULL;
        END $$;
        CREATE TRIGGER trg_economic_admission_closed_outbox AFTER UPDATE ON promotion.campaign_execution_state
            REFERENCING OLD TABLE AS old_state NEW TABLE AS new_state
            FOR EACH STATEMENT EXECUTE FUNCTION promotion.fn_economic_admission_closed_outbox();
        """);

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DO $$ BEGIN
            IF EXISTS (SELECT 1 FROM promotion.campaign_publications WHERE deployment_id IS NOT NULL)
            THEN RAISE EXCEPTION 'Cannot downgrade while scoped economic publication evidence exists' USING ERRCODE = '23514';
            END IF;
        END $$;
        DROP TRIGGER trg_economic_admission_closed_outbox ON promotion.campaign_execution_state;
        DROP FUNCTION promotion.fn_economic_admission_closed_outbox();
        DROP TRIGGER trg_economic_state_route_guard ON promotion.campaign_execution_state;
        DROP TRIGGER trg_economic_state_fence ON promotion.campaign_execution_state;
        DROP FUNCTION promotion.fn_economic_state_route_guard();
        DROP TRIGGER trg_economic_publication_route_guard ON promotion.campaign_publications;
        DROP FUNCTION promotion.fn_economic_publication_route_guard();
        ALTER TABLE promotion.campaign_publications DROP CONSTRAINT ck_cpub_owner_route,
            DROP COLUMN deployment_id, DROP COLUMN edition, DROP COLUMN tenant_id, DROP COLUMN store_id, DROP COLUMN market;
        """);
}
