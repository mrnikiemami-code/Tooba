using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Tooba.Promotion.Infrastructure.Persistence.Migrations;

/// <summary>مرز مشترک و ماندگار محدودیت تلاش کوپن.</summary>
[DbContext(typeof(PromotionDbContext))]
[Migration("20261230100000_PromotionCouponSharedRateBoundary")]
public sealed class PromotionCouponSharedRateBoundary : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE promotion.promotion_coupon_rate_scopes (
            scope_fingerprint text NOT NULL,
            policy_version bigint NOT NULL,
            policy_fingerprint text NOT NULL,
            window_seconds integer NOT NULL,
            window_start_seconds bigint NOT NULL,
            scope_limit integer NOT NULL,
            subject_limit integer NOT NULL,
            network_limit integer NOT NULL,
            admitted integer NOT NULL,
            CONSTRAINT pk_coupon_rate_scopes PRIMARY KEY (scope_fingerprint),
            CONSTRAINT ck_coupon_rate_scope_shape CHECK (scope_fingerprint ~ '^[0-9a-f]{64}$' AND policy_fingerprint ~ '^[0-9a-f]{64}$' AND policy_version > 0 AND window_seconds BETWEEN 1 AND 604800 AND window_start_seconds >= 0 AND window_start_seconds % window_seconds = 0),
            CONSTRAINT ck_coupon_rate_scope_limits CHECK (scope_limit BETWEEN 1 AND 10000 AND subject_limit BETWEEN 1 AND scope_limit AND network_limit BETWEEN 1 AND scope_limit AND admitted BETWEEN 0 AND 10000)
        );
        CREATE TABLE promotion.promotion_coupon_rate_partitions (
            scope_fingerprint text NOT NULL,
            dimension integer NOT NULL,
            partition_fingerprint text NOT NULL,
            admitted integer NOT NULL,
            CONSTRAINT pk_coupon_rate_partitions PRIMARY KEY (scope_fingerprint, dimension, partition_fingerprint),
            CONSTRAINT ck_coupon_rate_partition_shape CHECK (scope_fingerprint ~ '^[0-9a-f]{64}$' AND partition_fingerprint ~ '^[0-9a-f]{64}$' AND dimension IN (1,2) AND admitted BETWEEN 1 AND 10000),
            CONSTRAINT fk_coupon_rate_partition_scope FOREIGN KEY (scope_fingerprint) REFERENCES promotion.promotion_coupon_rate_scopes(scope_fingerprint) ON DELETE RESTRICT
        );
        CREATE FUNCTION promotion.record_coupon_attempt(
            p_scope text, p_subject text, p_network text, p_version bigint, p_policy text,
            p_window integer, p_scope_limit integer, p_subject_limit integer, p_network_limit integer,
            p_from timestamptz, p_until timestamptz
        ) RETURNS boolean LANGUAGE plpgsql VOLATILE STRICT
        SET search_path = pg_catalog
        AS $rate$
        DECLARE
            v_now timestamptz;
            v_start bigint;
            v_state promotion.promotion_coupon_rate_scopes%ROWTYPE;
            v_subject integer;
            v_network integer;
        BEGIN
            IF pg_is_in_recovery() OR p_scope !~ '^[0-9a-f]{64}$' OR p_subject !~ '^[0-9a-f]{64}$'
               OR p_network !~ '^[0-9a-f]{64}$' OR p_policy !~ '^[0-9a-f]{64}$'
               OR p_version <= 0 OR p_window NOT BETWEEN 1 AND 604800
               OR p_scope_limit NOT BETWEEN 1 AND 10000 OR p_subject_limit NOT BETWEEN 1 AND p_scope_limit
               OR p_network_limit NOT BETWEEN 1 AND p_scope_limit OR p_from >= p_until THEN
                RETURN false;
            END IF;
            v_now := clock_timestamp();
            IF v_now < p_from OR v_now >= p_until OR v_now < '1970-01-01T00:00:00Z'::timestamptz THEN
                RETURN false;
            END IF;
            v_start := floor(extract(epoch FROM v_now) / p_window)::bigint * p_window;
            INSERT INTO promotion.promotion_coupon_rate_scopes
                (scope_fingerprint,policy_version,policy_fingerprint,window_seconds,window_start_seconds,
                 scope_limit,subject_limit,network_limit,admitted)
            VALUES (p_scope,p_version,p_policy,p_window,v_start,p_scope_limit,p_subject_limit,p_network_limit,0)
            ON CONFLICT (scope_fingerprint) DO NOTHING;
            -- All attempts in the same scope serialize in this exact order. No foreign
            -- module access or code/token locks. A competing scope uses a distinct row.
            SELECT * INTO STRICT v_state FROM promotion.promotion_coupon_rate_scopes
                WHERE scope_fingerprint=p_scope FOR UPDATE;
            -- Recheck DB time AFTER the lock. Never borrow an expired approval or move
            -- a bucket backward. Rate window width cannot be changed via an attempt.
            v_now := clock_timestamp();
            IF v_now < p_from OR v_now >= p_until OR v_now < '1970-01-01T00:00:00Z'::timestamptz
               OR p_window <> v_state.window_seconds OR p_version < v_state.policy_version
               OR (p_version = v_state.policy_version AND
                   (p_policy <> v_state.policy_fingerprint OR p_scope_limit <> v_state.scope_limit
                     OR p_subject_limit <> v_state.subject_limit OR p_network_limit <> v_state.network_limit)) THEN
                RETURN false;
            END IF;
            v_start := floor(extract(epoch FROM v_now) / p_window)::bigint * p_window;
            IF v_start < v_state.window_start_seconds THEN RETURN false; END IF;
            IF v_start > v_state.window_start_seconds THEN
                -- At most two partitions for each formerly admitted attempt. The
                -- technical 10k aggregate bound limits this indexed scope deletion.
                DELETE FROM promotion.promotion_coupon_rate_partitions WHERE scope_fingerprint=p_scope;
                v_state.admitted := 0;
            END IF;
            -- New approved policy retains current-window counts, even if a tighter
            -- policy denies this attempt. An older valid lease cannot re-open it.
            UPDATE promotion.promotion_coupon_rate_scopes SET policy_version=p_version,
                policy_fingerprint=p_policy, window_start_seconds=v_start, scope_limit=p_scope_limit,
                subject_limit=p_subject_limit, network_limit=p_network_limit, admitted=v_state.admitted
                WHERE scope_fingerprint=p_scope;
            IF v_state.admitted >= p_scope_limit THEN RETURN false; END IF;
        
            SELECT admitted INTO v_subject FROM promotion.promotion_coupon_rate_partitions
                WHERE scope_fingerprint=p_scope AND dimension=1 AND partition_fingerprint=p_subject;
            SELECT admitted INTO v_network FROM promotion.promotion_coupon_rate_partitions
                WHERE scope_fingerprint=p_scope AND dimension=2 AND partition_fingerprint=p_network;
            IF coalesce(v_subject,0) >= p_subject_limit OR coalesce(v_network,0) >= p_network_limit THEN RETURN false; END IF;
            -- Only attempts allowed to reach the lookup are charged. A denied attempt
            -- can never create an unbounded partition or get a code/key read.
            INSERT INTO promotion.promotion_coupon_rate_partitions AS part
                (scope_fingerprint,dimension,partition_fingerprint,admitted)
            VALUES (p_scope,1,p_subject,1),(p_scope,2,p_network,1)
            ON CONFLICT (scope_fingerprint,dimension,partition_fingerprint)
            DO UPDATE SET admitted=part.admitted+1;
            UPDATE promotion.promotion_coupon_rate_scopes SET admitted=admitted+1 WHERE scope_fingerprint=p_scope;
            RETURN true;
        END;
        $rate$;
        """);

    // Security counter state and monotonic active policy must not be silently
    // reset by a downgrade. Planned forward migration is required instead.
    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("promotion.coupon.rate_boundary_forward_only");
}
