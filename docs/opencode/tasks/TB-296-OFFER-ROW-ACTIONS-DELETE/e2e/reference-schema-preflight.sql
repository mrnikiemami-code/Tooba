-- Read-only schema inventory, on the existing DEV database only. No fixture/coverage modifications.
DO $gate$
DECLARE unexpected text;
DECLARE absent text;
BEGIN
    IF current_database() <> 'tooba_alpha' THEN
        RAISE EXCEPTION 'Expected tooba_alpha; no test may run against another DB';
    END IF;
    WITH expected(schema_name, table_name, column_name) AS (VALUES
        ('cart','cart_lines','offer_id'), ('cart','offer_usage_facts','offer_id'),
        ('order','order_lines','offer_id'),
        ('pricing','prices','offer_id'), ('pricing','offer_price_changes','offer_id'),
        ('inventory','stock_positions','offer_id'), ('inventory','offer_allocations','offer_id'),
        ('inventory','offer_inventory_changes','offer_id'),
        ('promotion','promotions','offer_id'), ('promotion','merchandising_campaign_offers','seller_offer_id'),
        ('tax','offer_classifications','offer_id'),
        ('offer','offers','offer_id'), ('offer','offer_history','offer_id'),
        ('offer','offer_shipping_methods','offer_id'), ('offer','reference_fences','offer_id')
    )
    SELECT string_agg(e.schema_name || '.' || e.table_name || '.' || e.column_name, ', ')
    INTO absent FROM expected e
    WHERE NOT EXISTS (SELECT 1 FROM information_schema.columns c
        WHERE (c.table_schema,c.table_name,c.column_name) = (e.schema_name,e.table_name,e.column_name));
    IF absent IS NOT NULL THEN RAISE EXCEPTION 'Missing expected reference fields: %', absent; END IF;
    WITH expected(schema_name, table_name, column_name) AS (VALUES
        ('cart','cart_lines','offer_id'), ('cart','offer_usage_facts','offer_id'),
        ('order','order_lines','offer_id'),
        ('pricing','prices','offer_id'), ('pricing','offer_price_changes','offer_id'),
        ('inventory','stock_positions','offer_id'), ('inventory','offer_allocations','offer_id'),
        ('inventory','offer_inventory_changes','offer_id'),
        ('promotion','promotions','offer_id'), ('promotion','merchandising_campaign_offers','seller_offer_id'),
        ('tax','offer_classifications','offer_id'),
        ('offer','offers','offer_id'), ('offer','offer_history','offer_id'),
        ('offer','offer_shipping_methods','offer_id'), ('offer','reference_fences','offer_id')
    )
    SELECT string_agg(c.table_schema || '.' || c.table_name || '.' || c.column_name, ', ')
    INTO unexpected FROM information_schema.columns c
    WHERE c.table_schema NOT IN ('pg_catalog','information_schema')
      AND c.column_name ~ '(^|_)offer_ids?$'
      AND NOT EXISTS (SELECT 1 FROM expected e
        WHERE (c.table_schema,c.table_name,c.column_name) = (e.schema_name,e.table_name,e.column_name));
    IF unexpected IS NOT NULL THEN RAISE EXCEPTION 'Unclassified Offer reference fields: %', unexpected; END IF;
    IF EXISTS (SELECT 1 FROM offer.reference_fences WHERE coverage_epoch > 2) THEN
        RAISE EXCEPTION 'Unexpected future deletion coverage epoch';
    END IF;
END;
$gate$;
SELECT current_database() AS database, coverage_epoch, count(*) AS identities
FROM offer.reference_fences GROUP BY coverage_epoch ORDER BY coverage_epoch;
