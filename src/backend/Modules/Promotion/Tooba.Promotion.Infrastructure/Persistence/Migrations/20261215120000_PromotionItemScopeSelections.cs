using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Tooba.Promotion.Infrastructure.Persistence;

#nullable disable

namespace Tooba.Promotion.Infrastructure.Persistence.Migrations
{
    /// <summary>Server-owned direct item-scope selection sets, sessions, members and idempotent operations.</summary>
    [DbContext(typeof(PromotionDbContext))]
    [Migration("20261215120000_PromotionItemScopeSelections")]
    public partial class PromotionItemScopeSelections : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                CREATE TABLE promotion.promotion_item_scope_selection_sets (
                    selection_set_id uuid NOT NULL,
                    owner_seller_id uuid NULL,
                    kind character varying(16) NOT NULL,
                    currency character varying(3) NOT NULL,
                    market character varying(16) NOT NULL,
                    member_count integer NOT NULL,
                    revision bigint NOT NULL,
                    created_at timestamp with time zone NOT NULL,
                    updated_at timestamp with time zone NOT NULL,
                    CONSTRAINT pk_promotion_item_scope_selection_sets PRIMARY KEY (selection_set_id),
                    CONSTRAINT ck_item_scope_selection_sets_kind CHECK (kind IN ('offer','product','variant')),
                    CONSTRAINT ck_item_scope_selection_sets_currency CHECK (currency ~ '^[A-Z]{3}$'),
                    CONSTRAINT ck_item_scope_selection_sets_market CHECK (char_length(market) BETWEEN 1 AND 16),
                    CONSTRAINT ck_item_scope_selection_sets_counts CHECK (member_count >= 0 AND member_count <= 500000 AND revision >= 1)
                );
                CREATE INDEX ix_item_scope_selection_sets_owner ON promotion.promotion_item_scope_selection_sets (owner_seller_id, selection_set_id);

                CREATE TABLE promotion.promotion_item_scope_selection_members (
                    selection_set_id uuid NOT NULL,
                    member_id uuid NOT NULL,
                    CONSTRAINT pk_promotion_item_scope_selection_members PRIMARY KEY (selection_set_id, member_id),
                    CONSTRAINT ck_item_scope_selection_members_member CHECK (member_id <> '00000000-0000-0000-0000-000000000000'::uuid),
                    CONSTRAINT fk_item_scope_selection_members_sets FOREIGN KEY (selection_set_id) REFERENCES promotion.promotion_item_scope_selection_sets (selection_set_id) ON DELETE CASCADE
                );
                CREATE INDEX ix_item_scope_selection_members_member ON promotion.promotion_item_scope_selection_members (member_id);

                CREATE TABLE promotion.promotion_item_scope_selection_sessions (
                    session_id uuid NOT NULL,
                    request_id uuid NOT NULL,
                    selection_set_id uuid NULL,
                    owner_seller_id uuid NULL,
                    kind character varying(16) NOT NULL,
                    currency character varying(3) NOT NULL,
                    market character varying(16) NOT NULL,
                    base_set_revision bigint NOT NULL,
                    revision bigint NOT NULL,
                    member_count integer NOT NULL,
                    state character varying(16) NOT NULL,
                    cleared_base boolean NOT NULL,
                    created_at timestamp with time zone NOT NULL,
                    expires_at timestamp with time zone NOT NULL,
                    closed_at timestamp with time zone NULL,
                    committed_set_revision bigint NULL,
                    CONSTRAINT pk_promotion_item_scope_selection_sessions PRIMARY KEY (session_id),
                    CONSTRAINT ck_item_scope_selection_sessions_kind CHECK (kind IN ('offer','product','variant')),
                    CONSTRAINT ck_item_scope_selection_sessions_currency CHECK (currency ~ '^[A-Z]{3}$'),
                    CONSTRAINT ck_item_scope_selection_sessions_market CHECK (char_length(market) BETWEEN 1 AND 16),
                    CONSTRAINT ck_item_scope_selection_sessions_state CHECK (state IN ('editing','confirmed','cancelled','expired')),
                    CONSTRAINT ck_item_scope_selection_sessions_counts CHECK (member_count >= 0 AND member_count <= 500000 AND revision >= 1 AND base_set_revision >= 0),
                    CONSTRAINT ck_item_scope_selection_sessions_window CHECK (expires_at > created_at AND (closed_at IS NULL OR closed_at >= created_at)),
                    CONSTRAINT fk_item_scope_selection_sessions_sets FOREIGN KEY (selection_set_id) REFERENCES promotion.promotion_item_scope_selection_sets (selection_set_id) ON DELETE CASCADE
                );
                CREATE UNIQUE INDEX ux_item_scope_selection_sessions_request ON promotion.promotion_item_scope_selection_sessions (request_id);
                CREATE INDEX ix_item_scope_selection_sessions_expiry ON promotion.promotion_item_scope_selection_sessions (state, expires_at);
                CREATE INDEX ix_item_scope_selection_sessions_set ON promotion.promotion_item_scope_selection_sessions (selection_set_id);

                CREATE TABLE promotion.promotion_item_scope_selection_session_members (
                    session_id uuid NOT NULL,
                    member_id uuid NOT NULL,
                    is_selected boolean NOT NULL,
                    CONSTRAINT pk_promotion_item_scope_selection_session_members PRIMARY KEY (session_id, member_id),
                    CONSTRAINT ck_item_scope_selection_session_members_member CHECK (member_id <> '00000000-0000-0000-0000-000000000000'::uuid),
                    CONSTRAINT fk_item_scope_selection_session_members_sessions FOREIGN KEY (session_id) REFERENCES promotion.promotion_item_scope_selection_sessions (session_id) ON DELETE CASCADE
                );
                CREATE INDEX ix_item_scope_selection_session_members_effective ON promotion.promotion_item_scope_selection_session_members (session_id, is_selected, member_id);

                CREATE TABLE promotion.promotion_item_scope_selection_operations (
                    operation_id uuid NOT NULL,
                    scope_key character varying(64) NOT NULL,
                    kind character varying(32) NOT NULL,
                    fingerprint character varying(64) NOT NULL,
                    result_revision bigint NOT NULL,
                    result_member_count integer NOT NULL,
                    added integer NOT NULL,
                    removed integer NOT NULL,
                    created_at timestamp with time zone NOT NULL,
                    CONSTRAINT pk_promotion_item_scope_selection_operations PRIMARY KEY (operation_id),
                    CONSTRAINT ck_item_scope_selection_operations_counts CHECK (result_revision >= 1 AND result_member_count >= 0 AND added >= 0 AND removed >= 0)
                );
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP TABLE promotion.promotion_item_scope_selection_operations;
                DROP TABLE promotion.promotion_item_scope_selection_session_members;
                DROP TABLE promotion.promotion_item_scope_selection_sessions;
                DROP TABLE promotion.promotion_item_scope_selection_members;
                DROP TABLE promotion.promotion_item_scope_selection_sets;
                """);
        }
    }
}
