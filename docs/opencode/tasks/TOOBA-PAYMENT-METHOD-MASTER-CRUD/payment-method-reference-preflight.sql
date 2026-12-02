-- READ ONLY. Execute on each existing verified DEV database before the new migration.
-- A nonzero unresolved or inconsistent count is STOP_FOR_ARCHITECT; do not synthesize mappings.
BEGIN READ ONLY;
SELECT current_database();
SELECT migration_id FROM payment.__ef_migrations_history ORDER BY migration_id;
WITH sources AS (
    SELECT 'payments' AS source, provider_code FROM payment.payments
    UNION ALL SELECT 'attempts', provider_code FROM payment.attempts
    UNION ALL SELECT 'hold_overrides', provider_code FROM payment.payment_method_hold_overrides
), candidates AS (
    SELECT source, provider_code, CASE lower(btrim(provider_code))
        WHEN 'fake' THEN 'gateway' WHEN 'fake-fail' THEN 'gateway'
        WHEN 'webhook' THEN 'gateway' WHEN 'fail-closed' THEN 'gateway'
        ELSE lower(btrim(provider_code)) END AS method_code
    FROM sources
)
SELECT source, provider_code, method_code, m.payment_method_id, count(*) AS row_count
FROM candidates c LEFT JOIN payment.payment_methods m ON m.code = c.method_code
GROUP BY source, provider_code, method_code, m.payment_method_id
ORDER BY source, provider_code;
SELECT count(*) AS attempt_identity_mismatches
FROM payment.attempts a LEFT JOIN payment.payments p ON p.payment_id = a.payment_id
WHERE p.payment_id IS NULL OR lower(btrim(a.provider_code)) IS DISTINCT FROM lower(btrim(p.provider_code));
SELECT code, payment_method_id, method_type, is_active
FROM payment.payment_methods WHERE code IN ('gateway','manual','wallet','fake','fake-fail','webhook','fail-closed')
ORDER BY code;
ROLLBACK;
