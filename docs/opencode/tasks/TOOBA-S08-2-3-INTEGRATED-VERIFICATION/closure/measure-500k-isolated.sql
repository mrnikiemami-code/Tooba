-- Isolated synthetic 500k measurement scratch DB, created and dropped in this run.
-- It is NOT an existing DEV target and is not used by any provider test.
CREATE TABLE s08_states (customer_user_id uuid primary key, tenant_key varchar(128) not null, market varchar(16) not null, seller_key uuid not null, revision bigint not null);
INSERT INTO s08_states SELECT ('00000000-0000-7000-8000-' || lpad(to_hex(g), 12, '0'))::uuid, 'fixture', 'TMP', '00000000-0000-0000-0000-000000000001', 0 FROM generate_series(1, 500000) AS g;
BEGIN; UPDATE s08_states SET revision = revision + 1; COMMIT;
