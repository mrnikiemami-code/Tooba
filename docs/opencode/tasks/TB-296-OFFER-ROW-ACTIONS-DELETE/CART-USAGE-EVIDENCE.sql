-- Existing confirmed DEV PostgreSQL only, after the migration. No lasting test data.
BEGIN;
DO $proof$
DECLARE
    c uuid := gen_random_uuid();
    o uuid := gen_random_uuid();
    v uuid := gen_random_uuid();
    s uuid := gen_random_uuid();
    l uuid := gen_random_uuid();
    rolled_back_offer uuid := gen_random_uuid();
    observed_at timestamptz;
BEGIN
    INSERT INTO cart.carts (cart_id,status,access_kind,market,currency,channel,conversion_intent,version,created_at,updated_at)
    VALUES (c,'Active','Guest','IR','IRR','Direct','None',0,now(),now());
    INSERT INTO cart.cart_lines (line_id,cart_id,offer_id,catalog_variant_id,seller_party_id,quantity,quoted_tax_exclusive,quoted_at)
    VALUES (l,c,o,v,s,1,true,now());
    SELECT first_observed_at INTO STRICT observed_at FROM cart.offer_usage_facts WHERE offer_id=o;
    DELETE FROM cart.cart_lines WHERE line_id=l;
    IF NOT EXISTS (SELECT 1 FROM cart.offer_usage_facts WHERE offer_id=o AND first_observed_at=observed_at) THEN
        RAISE EXCEPTION 'Historical positive fact lost when line removed';
    END IF;
    INSERT INTO cart.cart_lines (line_id,cart_id,offer_id,catalog_variant_id,seller_party_id,quantity,quoted_tax_exclusive,quoted_at)
    VALUES (l,c,o,v,s,1,true,now());
    IF (SELECT count(*) FROM cart.offer_usage_facts WHERE offer_id=o) <> 1 THEN
        RAISE EXCEPTION 'Duplicate usage fact';
    END IF;
    BEGIN
        INSERT INTO cart.cart_lines (line_id,cart_id,offer_id,catalog_variant_id,seller_party_id,quantity,quoted_tax_exclusive,quoted_at)
        VALUES (gen_random_uuid(),c,rolled_back_offer,v,s,1,true,now());
        RAISE EXCEPTION 'intentional subtransaction rollback' USING ERRCODE = 'P0002';
    EXCEPTION WHEN SQLSTATE 'P0002' THEN
        NULL;
    END;
    IF EXISTS (SELECT 1 FROM cart.offer_usage_facts WHERE offer_id=rolled_back_offer) THEN
        RAISE EXCEPTION 'Usage fact escaped rolled-back line transaction';
    END IF;
    DELETE FROM cart.carts WHERE cart_id=c;
    IF EXISTS (SELECT 1 FROM cart.cart_lines WHERE cart_id=c) OR NOT EXISTS (SELECT 1 FROM cart.offer_usage_facts WHERE offer_id=o) THEN
        RAISE EXCEPTION 'Cart cascade cleanup failed to retain evidence';
    END IF;
    RAISE NOTICE 'CART-USAGE-EVIDENCE positive/remove/replay/rollback/cascade assertions passed';
END;
$proof$;
ROLLBACK;
