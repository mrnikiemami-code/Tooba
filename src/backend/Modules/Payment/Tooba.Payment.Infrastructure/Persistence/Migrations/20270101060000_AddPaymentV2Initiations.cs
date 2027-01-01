using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Tooba.Payment.Infrastructure.Persistence.Migrations;

/// <summary>Forward-only original Payment owner operation and attempt dispatch fence.</summary>
[DbContext(typeof(PaymentDbContext))]
[Migration("20270101060000_AddPaymentV2Initiations")]
public sealed class AddPaymentV2Initiations : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            CREATE TABLE payment.v2_initiations (
                operation_id uuid PRIMARY KEY,
                checkout_id uuid NOT NULL UNIQUE,
                payment_id uuid NOT NULL UNIQUE REFERENCES payment.payments(payment_id) ON DELETE RESTRICT,
                attempt_id uuid NOT NULL UNIQUE,
                payment_method_id uuid NOT NULL REFERENCES payment.payment_methods(payment_method_id) ON DELETE RESTRICT,
                actor_user_id uuid NOT NULL,
                store_id uuid NOT NULL,
                provider_code varchar(64) NOT NULL,
                policy_reference varchar(256) NOT NULL,
                payload text NOT NULL,
                payload_fingerprint varchar(64) NOT NULL,
                state integer NOT NULL,
                prepared_at timestamptz NOT NULL,
                dispatch_claimed_at timestamptz NULL,
                provider_request_reference varchar(128) NULL,
                provider_recorded_at timestamptz NULL,
                redirect_url varchar(4096) NULL,
                redirect_expires_at timestamptz NULL,
                CONSTRAINT ck_v2_initiation_state CHECK (
                    (state = 1 AND dispatch_claimed_at IS NULL AND provider_request_reference IS NULL AND provider_recorded_at IS NULL AND redirect_url IS NULL AND redirect_expires_at IS NULL)
                    OR (state = 2 AND dispatch_claimed_at IS NOT NULL AND provider_request_reference IS NULL AND provider_recorded_at IS NULL AND redirect_url IS NULL AND redirect_expires_at IS NULL)
                    OR (state = 3 AND dispatch_claimed_at IS NOT NULL AND provider_request_reference IS NOT NULL AND provider_recorded_at IS NOT NULL AND redirect_url IS NOT NULL AND redirect_expires_at IS NOT NULL)
                )
            );
            CREATE FUNCTION payment.fence_v2_initiation() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                IF TG_OP = 'DELETE' THEN
                    RAISE EXCEPTION 'payment.v2.original_immutable';
                END IF;
                IF (NEW.operation_id, NEW.checkout_id, NEW.payment_id, NEW.attempt_id,
                    NEW.payment_method_id, NEW.actor_user_id, NEW.store_id, NEW.provider_code,
                    NEW.policy_reference, NEW.payload, NEW.payload_fingerprint, NEW.prepared_at)
                    IS DISTINCT FROM
                   (OLD.operation_id, OLD.checkout_id, OLD.payment_id, OLD.attempt_id,
                    OLD.payment_method_id, OLD.actor_user_id, OLD.store_id, OLD.provider_code,
                    OLD.policy_reference, OLD.payload, OLD.payload_fingerprint, OLD.prepared_at)
                   OR NOT ((OLD.state = 1 AND NEW.state = 2)
                        OR (OLD.state = 2 AND NEW.state = 3 AND NEW.dispatch_claimed_at = OLD.dispatch_claimed_at)) THEN
                    RAISE EXCEPTION 'payment.v2.original_immutable';
                END IF;
                RETURN NEW;
            END;
            $$;
            CREATE TRIGGER tr_v2_initiation_fence BEFORE UPDATE OR DELETE ON payment.v2_initiations
                FOR EACH ROW EXECUTE FUNCTION payment.fence_v2_initiation();
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Restore verified pre-migration backup; do not discard original Payment operations.");
}
