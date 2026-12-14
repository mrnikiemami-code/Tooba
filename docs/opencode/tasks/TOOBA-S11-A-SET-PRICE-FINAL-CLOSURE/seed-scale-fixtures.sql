-- TOOBA-S11-A-SET-PRICE-SIMPLIFICATION-FINAL — deterministic dev-only scale fixtures.
-- Cleanup is guaranteed by cleanup-scale-fixtures.sql (prefix S11%).
\set ON_ERROR_STOP on

DELETE FROM offer.reference_fences WHERE offer_id IN (SELECT offer_id FROM offer.offers WHERE seller_sku LIKE 'S11%');
DELETE FROM pricing.prices WHERE offer_id IN (SELECT offer_id FROM offer.offers WHERE seller_sku LIKE 'S11%');
DELETE FROM offer.offers WHERE seller_sku LIKE 'S11%';

-- Ineligible / eligibility-control fixtures (seller_sku prefix S11INEL, eligible population = 2).
INSERT INTO offer.offers (offer_id, catalog_variant_id, seller_party_id, seller_sku, status, channel, created_at, updated_at) VALUES
 (md5('s11-inel-low')::uuid, md5('s11-inel-v1')::uuid, md5('s11-inel-seller')::uuid, 'S11INEL-low', 'Active', 'Marketplace', now(), now()),
 (md5('s11-inel-equal')::uuid, md5('s11-inel-v2')::uuid, md5('s11-inel-seller')::uuid, 'S11INEL-equal', 'Active', 'Marketplace', now(), now()),
 (md5('s11-inel-ok-a')::uuid, md5('s11-inel-v3')::uuid, md5('s11-inel-seller')::uuid, 'S11INEL-eligible-a', 'Active', 'Marketplace', now(), now()),
 (md5('s11-inel-ok-b')::uuid, md5('s11-inel-v4')::uuid, md5('s11-inel-seller')::uuid, 'S11INEL-eligible-b', 'Active', 'Marketplace', now(), now()),
 (md5('s11-inel-draft')::uuid, md5('s11-inel-v5')::uuid, md5('s11-inel-seller')::uuid, 'S11INEL-draft', 'Draft', 'Marketplace', now(), now()),
 (md5('s11-inel-suspended')::uuid, md5('s11-inel-v6')::uuid, md5('s11-inel-seller')::uuid, 'S11INEL-suspended', 'Suspended', 'Marketplace', now(), now()),
 (md5('s11-inel-usd')::uuid, md5('s11-inel-v7')::uuid, md5('s11-inel-seller')::uuid, 'S11INEL-usd', 'Active', 'Marketplace', now(), now()),
 (md5('s11-inel-future')::uuid, md5('s11-inel-v8')::uuid, md5('s11-inel-seller')::uuid, 'S11INEL-future', 'Active', 'Marketplace', now(), now()),
 (md5('s11-inel-expired')::uuid, md5('s11-inel-v9')::uuid, md5('s11-inel-seller')::uuid, 'S11INEL-expired', 'Active', 'Marketplace', now(), now()),
 (md5('s11-inel-noprice')::uuid, md5('s11-inel-v10')::uuid, md5('s11-inel-seller')::uuid, 'S11INEL-noprice', 'Active', 'Marketplace', now(), now()),
 (md5('s11-inel-othermarket')::uuid, md5('s11-inel-v11')::uuid, md5('s11-inel-seller')::uuid, 'S11INEL-othermarket', 'Active', 'Marketplace', now(), now()),
 (md5('s11-inel-retired')::uuid, md5('s11-inel-v12')::uuid, md5('s11-inel-seller')::uuid, 'S11INEL-retiredprice', 'Active', 'Marketplace', now(), now());

INSERT INTO pricing.prices (price_id, offer_id, market, channel, currency, amount, valid_from, valid_to, status, qualifier_kind, qualifier_key, created_at, updated_at) VALUES
 (md5('s11-inel-p1')::uuid, md5('s11-inel-low')::uuid, 'IR', 'Marketplace', 'IRR', 500000, now() - interval '1 day', NULL, 'Active', 'Base', NULL, now(), now()),
 (md5('s11-inel-p2')::uuid, md5('s11-inel-equal')::uuid, 'IR', 'Marketplace', 'IRR', 1000000, now() - interval '1 day', NULL, 'Active', 'Base', NULL, now(), now()),
 (md5('s11-inel-p3')::uuid, md5('s11-inel-ok-a')::uuid, 'IR', 'Marketplace', 'IRR', 1200000, now() - interval '1 day', NULL, 'Active', 'Base', NULL, now(), now()),
 (md5('s11-inel-p4')::uuid, md5('s11-inel-ok-b')::uuid, 'IR', 'Marketplace', 'IRR', 2000000, now() - interval '1 day', NULL, 'Active', 'Base', NULL, now(), now()),
 (md5('s11-inel-p5')::uuid, md5('s11-inel-draft')::uuid, 'IR', 'Marketplace', 'IRR', 2000000, now() - interval '1 day', NULL, 'Active', 'Base', NULL, now(), now()),
 (md5('s11-inel-p6')::uuid, md5('s11-inel-suspended')::uuid, 'IR', 'Marketplace', 'IRR', 2000000, now() - interval '1 day', NULL, 'Active', 'Base', NULL, now(), now()),
 (md5('s11-inel-p7')::uuid, md5('s11-inel-usd')::uuid, 'IR', 'Marketplace', 'USD', 2000000, now() - interval '1 day', NULL, 'Active', 'Base', NULL, now(), now()),
 (md5('s11-inel-p8')::uuid, md5('s11-inel-future')::uuid, 'IR', 'Marketplace', 'IRR', 2000000, now() + interval '1 day', NULL, 'Active', 'Base', NULL, now(), now()),
 (md5('s11-inel-p9')::uuid, md5('s11-inel-expired')::uuid, 'IR', 'Marketplace', 'IRR', 2000000, now() - interval '10 day', now() - interval '1 day', 'Active', 'Base', NULL, now(), now()),
 (md5('s11-inel-p11')::uuid, md5('s11-inel-othermarket')::uuid, 'IRX', 'Marketplace', 'IRR', 2000000, now() - interval '1 day', NULL, 'Active', 'Base', NULL, now(), now()),
 (md5('s11-inel-p12')::uuid, md5('s11-inel-retired')::uuid, 'IR', 'Marketplace', 'IRR', 2000000, now() - interval '1 day', NULL, 'Active', 'MerchandisingCampaign', NULL, now(), now());

-- 1,000 eligible offers for the seller-scope fixture owner (all same real seller scope id).
INSERT INTO offer.offers (offer_id, catalog_variant_id, seller_party_id, seller_sku, status, channel, created_at, updated_at)
SELECT md5('s11-offer-S11K-' || i)::uuid, md5('s11-k-variant-' || i)::uuid, md5('s11-seller-scope')::uuid,
       'S11K-' || lpad(i::text, 6, '0'), 'Active', 'Marketplace', now(), now()
FROM generate_series(1, 1000) i;
INSERT INTO pricing.prices (price_id, offer_id, market, channel, currency, amount, valid_from, valid_to, status, qualifier_kind, qualifier_key, created_at, updated_at)
SELECT md5('s11-price-S11K-' || i)::uuid, md5('s11-offer-S11K-' || i)::uuid, 'IR', 'Marketplace', 'IRR', 1500000,
       now() - interval '1 day', NULL, 'Active', 'Base', NULL, now(), now()
FROM generate_series(1, 1000) i;

-- 15,000 eligible offers.
INSERT INTO offer.offers (offer_id, catalog_variant_id, seller_party_id, seller_sku, status, channel, created_at, updated_at)
SELECT md5('s11-offer-S11M15-' || i)::uuid, md5('s11-variant-S11M15-' || i)::uuid, md5('s11-seller-' || (i % 250))::uuid,
       'S11M15-' || lpad(i::text, 7, '0'), 'Active', 'Marketplace', now(), now()
FROM generate_series(1, 15000) i;
INSERT INTO pricing.prices (price_id, offer_id, market, channel, currency, amount, valid_from, valid_to, status, qualifier_kind, qualifier_key, created_at, updated_at)
SELECT md5('s11-price-S11M15-' || i)::uuid, md5('s11-offer-S11M15-' || i)::uuid, 'IR', 'Marketplace', 'IRR', 2000000,
       now() - interval '1 day', NULL, 'Active', 'Base', NULL, now(), now()
FROM generate_series(1, 15000) i;

-- 500,000 eligible offers.
INSERT INTO offer.offers (offer_id, catalog_variant_id, seller_party_id, seller_sku, status, channel, created_at, updated_at)
SELECT md5('s11-offer-S11M500-' || i)::uuid, md5('s11-variant-S11M500-' || i)::uuid, md5('s11-seller-' || (i % 500))::uuid,
       'S11M500-' || lpad(i::text, 8, '0'), 'Active', 'Marketplace', now(), now()
FROM generate_series(1, 500000) i;
INSERT INTO pricing.prices (price_id, offer_id, market, channel, currency, amount, valid_from, valid_to, status, qualifier_kind, qualifier_key, created_at, updated_at)
SELECT md5('s11-price-S11M500-' || i)::uuid, md5('s11-offer-S11M500-' || i)::uuid, 'IR', 'Marketplace', 'IRR', 3000000,
       now() - interval '1 day', NULL, 'Active', 'Base', NULL, now(), now()
FROM generate_series(1, 500000) i;

ANALYZE offer.offers;
ANALYZE pricing.prices;
SELECT 'seeded' AS status, count(*) AS s11_offers FROM offer.offers WHERE seller_sku LIKE 'S11%';
