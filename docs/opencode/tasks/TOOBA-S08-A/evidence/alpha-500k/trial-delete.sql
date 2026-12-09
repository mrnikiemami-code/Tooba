\set tenant 'store-alpha'
\set market 'T90921554dae744f'
\set seller '00000000-0000-0000-0000-000000000000'
\timing on
BEGIN;
WITH batch AS (
  SELECT id FROM customer_audience.audience_assignment_periods
  WHERE tenant_key = :'tenant' AND market = :'market' AND seller_key = :'seller'
  ORDER BY customer_user_id DESC, id DESC LIMIT 5000
)
DELETE FROM customer_audience.audience_assignment_periods p USING batch b WHERE p.id = b.id;
COMMIT;
WITH batch AS (
  SELECT tenant_key, market, seller_key, customer_user_id FROM customer_audience.audience_customer_states
  WHERE tenant_key = :'tenant' AND market = :'market' AND seller_key = :'seller'
  ORDER BY customer_user_id DESC LIMIT 5000
)
DELETE FROM customer_audience.audience_customer_states s USING batch b
WHERE s.tenant_key = b.tenant_key AND s.market = b.market AND s.seller_key = b.seller_key AND s.customer_user_id = b.customer_user_id;
SELECT 'periods', count(*) FROM customer_audience.audience_assignment_periods
  WHERE tenant_key = :'tenant' AND market = :'market' AND seller_key = :'seller';
SELECT 'states', count(*) FROM customer_audience.audience_customer_states
  WHERE tenant_key = :'tenant' AND market = :'market' AND seller_key = :'seller';
