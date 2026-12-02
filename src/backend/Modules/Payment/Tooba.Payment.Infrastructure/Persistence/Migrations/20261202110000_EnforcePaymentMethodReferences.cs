using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tooba.Payment.Infrastructure.Persistence.Migrations;

/// <summary>Enforces Payment-owned historical method references independently of provider snapshots.</summary>
[DbContext(typeof(PaymentDbContext))]
[Migration("20261202110000_EnforcePaymentMethodReferences")]
public sealed class EnforcePaymentMethodReferences : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Additive and transactional: an unknown historical provider or inconsistent attempt aborts
        // the entire migration. Never delete, relabel, or silently assign unknown historical facts.
        migrationBuilder.Sql(
            """
            CREATE FUNCTION payment.resolve_method_reference(execution_code text)
            RETURNS uuid LANGUAGE plpgsql AS $$
            DECLARE resolved_id uuid;
            BEGIN
                SELECT payment_method_id INTO resolved_id
                FROM payment.payment_methods
                WHERE code = CASE lower(btrim(execution_code))
                    WHEN 'fake' THEN 'gateway'
                    WHEN 'fake-fail' THEN 'gateway'
                    WHEN 'webhook' THEN 'gateway'
                    WHEN 'fail-closed' THEN 'gateway'
                    ELSE lower(btrim(execution_code))
                END;
                IF resolved_id IS NULL THEN
                    RAISE EXCEPTION USING ERRCODE = '23503',
                        MESSAGE = 'payment.method.reference_unresolved',
                        DETAIL = 'Unmapped payment execution code: ' || coalesce(execution_code, '<null>');
                END IF;
                RETURN resolved_id;
            END;
            $$;

            ALTER TABLE payment.payments ADD COLUMN payment_method_id uuid;
            ALTER TABLE payment.attempts ADD COLUMN payment_method_id uuid;
            ALTER TABLE payment.payment_method_hold_overrides ADD COLUMN payment_method_id uuid;

            UPDATE payment.payments
                SET payment_method_id = payment.resolve_method_reference(provider_code);
            UPDATE payment.payment_method_hold_overrides
                SET payment_method_id = payment.resolve_method_reference(provider_code);

            DO $$
            BEGIN
                IF EXISTS (
                    SELECT 1 FROM payment.attempts a
                    LEFT JOIN payment.payments p ON p.payment_id = a.payment_id
                    WHERE p.payment_id IS NULL
                       OR lower(btrim(a.provider_code)) IS DISTINCT FROM lower(btrim(p.provider_code))
                ) THEN
                    RAISE EXCEPTION USING ERRCODE = '23514',
                        MESSAGE = 'payment.method.attempt_identity_mismatch';
                END IF;
            END;
            $$;
            UPDATE payment.attempts a SET payment_method_id = p.payment_method_id
                FROM payment.payments p WHERE p.payment_id = a.payment_id;

            ALTER TABLE payment.payments ALTER COLUMN payment_method_id SET NOT NULL;
            ALTER TABLE payment.attempts ALTER COLUMN payment_method_id SET NOT NULL;
            ALTER TABLE payment.payment_method_hold_overrides ALTER COLUMN payment_method_id SET NOT NULL;

            ALTER TABLE payment.payments ADD CONSTRAINT fk_payments_method_reference
                FOREIGN KEY (payment_method_id) REFERENCES payment.payment_methods(payment_method_id) ON DELETE RESTRICT;
            ALTER TABLE payment.attempts ADD CONSTRAINT fk_attempts_method_reference
                FOREIGN KEY (payment_method_id) REFERENCES payment.payment_methods(payment_method_id) ON DELETE RESTRICT;
            ALTER TABLE payment.payment_method_hold_overrides ADD CONSTRAINT fk_payment_method_hold_overrides_method_reference
                FOREIGN KEY (payment_method_id) REFERENCES payment.payment_methods(payment_method_id) ON DELETE RESTRICT;

            CREATE INDEX ix_payments_method_reference ON payment.payments(payment_method_id);
            CREATE INDEX ix_attempts_method_reference ON payment.attempts(payment_method_id);
            CREATE INDEX ix_payment_method_hold_overrides_method_reference ON payment.payment_method_hold_overrides(payment_method_id);

            -- A single persistence resolver covers existing EF and SQL import writers. Foreign keys
            -- take the PostgreSQL key-share lock even if a concurrent delete already passed its read.
            CREATE FUNCTION payment.bind_method_reference()
            RETURNS trigger LANGUAGE plpgsql AS $$
            DECLARE expected_id uuid;
            BEGIN
                IF TG_OP = 'UPDATE' THEN
                    IF NEW.provider_code IS DISTINCT FROM OLD.provider_code
                       OR NEW.payment_method_id IS DISTINCT FROM OLD.payment_method_id THEN
                        RAISE EXCEPTION USING ERRCODE = '23514',
                            MESSAGE = 'payment.method.reference_immutable';
                    END IF;
                    RETURN NEW;
                END IF;
                expected_id := payment.resolve_method_reference(NEW.provider_code);
                IF NEW.payment_method_id IS NOT NULL AND NEW.payment_method_id <> expected_id THEN
                    RAISE EXCEPTION USING ERRCODE = '23514',
                        MESSAGE = 'payment.method.reference_mismatch';
                END IF;
                NEW.payment_method_id := expected_id;
                RETURN NEW;
            END;
            $$;

            CREATE FUNCTION payment.bind_attempt_method_reference()
            RETURNS trigger LANGUAGE plpgsql AS $$
            DECLARE
                expected_id uuid;
                parent_provider text;
            BEGIN
                IF TG_OP = 'UPDATE' THEN
                    IF NEW.payment_id IS DISTINCT FROM OLD.payment_id
                       OR NEW.provider_code IS DISTINCT FROM OLD.provider_code
                       OR NEW.payment_method_id IS DISTINCT FROM OLD.payment_method_id THEN
                        RAISE EXCEPTION USING ERRCODE = '23514',
                            MESSAGE = 'payment.method.attempt_identity_immutable';
                    END IF;
                    RETURN NEW;
                END IF;
                SELECT payment_method_id, provider_code INTO expected_id, parent_provider
                FROM payment.payments WHERE payment_id = NEW.payment_id;
                IF expected_id IS NULL THEN
                    RAISE EXCEPTION USING ERRCODE = '23503', MESSAGE = 'payment.attempt.parent_missing';
                END IF;
                IF lower(btrim(NEW.provider_code)) IS DISTINCT FROM lower(btrim(parent_provider))
                   OR (NEW.payment_method_id IS NOT NULL AND NEW.payment_method_id <> expected_id) THEN
                    RAISE EXCEPTION USING ERRCODE = '23514',
                        MESSAGE = 'payment.method.attempt_identity_mismatch';
                END IF;
                NEW.payment_method_id := expected_id;
                RETURN NEW;
            END;
            $$;

            CREATE TRIGGER bind_payment_method_reference
                BEFORE INSERT OR UPDATE OF provider_code, payment_method_id ON payment.payments
                FOR EACH ROW EXECUTE FUNCTION payment.bind_method_reference();
            CREATE TRIGGER bind_hold_method_reference
                BEFORE INSERT OR UPDATE OF provider_code, payment_method_id ON payment.payment_method_hold_overrides
                FOR EACH ROW EXECUTE FUNCTION payment.bind_method_reference();
            CREATE TRIGGER bind_attempt_method_reference
                BEFORE INSERT OR UPDATE OF payment_id, provider_code, payment_method_id ON payment.attempts
                FOR EACH ROW EXECUTE FUNCTION payment.bind_attempt_method_reference();
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            DROP TRIGGER bind_attempt_method_reference ON payment.attempts;
            DROP TRIGGER bind_hold_method_reference ON payment.payment_method_hold_overrides;
            DROP TRIGGER bind_payment_method_reference ON payment.payments;
            DROP FUNCTION payment.bind_attempt_method_reference();
            DROP FUNCTION payment.bind_method_reference();
            ALTER TABLE payment.attempts DROP COLUMN payment_method_id;
            ALTER TABLE payment.payment_method_hold_overrides DROP COLUMN payment_method_id;
            ALTER TABLE payment.payments DROP COLUMN payment_method_id;
            DROP FUNCTION payment.resolve_method_reference(text);
            """);
    }
}
