\set progress off
\timing on
-- Exact-identity member drain for the failed 2026-12-09 marketplace run
-- (tenant NULL / market T0308532645a44dd / seller platform). Same WHERE as the fixture's own
-- DrainAsync (tenant, market, seller), with the row cap as a loop bound only; DELETE-by-id form.
DO $$
DECLARE n int; i int := 0;
BEGIN
  LOOP
    WITH batch AS (SELECT id FROM customer_audience.audience_assignment_periods
      WHERE tenant_key='' AND market='T0308532645a44dd' AND seller_key='00000000-0000-0000-0000-000000000000'
      ORDER BY customer_user_id DESC, id DESC LIMIT 5000)
    DELETE FROM customer_audience.audience_assignment_periods p USING batch b WHERE p.id = b.id;
    GET DIAGNOSTICS n = ROW_COUNT; i := i + 1;
    EXIT WHEN n < 5000 OR i > 200;
  END LOOP;
  RAISE NOTICE 'periods batches: %', i;
END $$;
DO $$
DECLARE n int; i int := 0;
BEGIN
  LOOP
    WITH batch AS (SELECT tenant_key, market, seller_key, customer_user_id FROM customer_audience.audience_customer_states
      WHERE tenant_key='' AND market='T0308532645a44dd' AND seller_key='00000000-0000-0000-0000-000000000000'
      ORDER BY customer_user_id DESC LIMIT 5000)
    DELETE FROM customer_audience.audience_customer_states s USING batch b
    WHERE s.tenant_key=b.tenant_key AND s.market=b.market AND s.seller_key=b.seller_key
      AND s.customer_user_id=b.customer_user_id;
    GET DIAGNOSTICS n = ROW_COUNT; i := i + 1;
    EXIT WHEN n < 5000 OR i > 200;
  END LOOP;
  RAISE NOTICE 'states batches: %', i;
END $$;
