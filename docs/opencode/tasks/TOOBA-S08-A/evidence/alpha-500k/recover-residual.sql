\set progress off
\timing on
-- Exact-identity metadata for the failed 2026-12-09 run (TRX owner store-alpha/T90921554dae744f/actor 48ea1a95-...).
-- Member rows (periods/states) were already removed by the DrainAsync trial using the fixture's own exact WHERE.
BEGIN;
DELETE FROM customer_audience.audience_bulk_rows r USING customer_audience.audience_bulk_operations o
  WHERE r.operation_id = o.operation_id
    AND o.tenant_key='store-alpha' AND o.market='T90921554dae744f'
    AND o.seller_key='00000000-0000-0000-0000-000000000000'
    AND o.actor='48ea1a95-8a30-4c9a-9b46-a0b8bd2a7a06';
-- NOTE: AudienceBulkStagedCustomer and AudienceBulkRow share customer_audience.audience_bulk_rows;
-- the DELETE above (scoped by exact operation keys) covers staged rows too.
DELETE FROM customer_audience.audience_bulk_operations o
  WHERE o.tenant_key='store-alpha' AND o.market='T90921554dae744f'
    AND o.seller_key='00000000-0000-0000-0000-000000000000'
    AND o.actor='48ea1a95-8a30-4c9a-9b46-a0b8bd2a7a06';
DELETE FROM customer_audience.audience_master_labels l USING customer_audience.audience_masters m
  WHERE l.master_id = m.id
    AND m.tenant_key='store-alpha' AND m.market='T90921554dae744f'
    AND m.seller_key='00000000-0000-0000-0000-000000000000';
DELETE FROM customer_audience.audience_masters m
  WHERE m.tenant_key='store-alpha' AND m.market='T90921554dae744f'
    AND m.seller_key='00000000-0000-0000-0000-000000000000';
COMMIT;
SELECT 'periods', count(*) FROM customer_audience.audience_assignment_periods
UNION ALL SELECT 'states', count(*) FROM customer_audience.audience_customer_states
UNION ALL SELECT 'master_labels', count(*) FROM customer_audience.audience_master_labels
UNION ALL SELECT 'masters', count(*) FROM customer_audience.audience_masters
UNION ALL SELECT 'bulk_rows', count(*) FROM customer_audience.audience_bulk_rows
UNION ALL SELECT 'bulk_ops', count(*) FROM customer_audience.audience_bulk_operations;
