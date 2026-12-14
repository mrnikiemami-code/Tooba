-- TOOBA-S11-A-SET-PRICE-SIMPLIFICATION-FINAL — removes every S11% scale fixture and selection test row.
\set ON_ERROR_STOP on
DELETE FROM offer.reference_fences WHERE offer_id IN (SELECT offer_id FROM offer.offers WHERE seller_sku LIKE 'S11%');
DELETE FROM pricing.prices WHERE offer_id IN (SELECT offer_id FROM offer.offers WHERE seller_sku LIKE 'S11%');
DELETE FROM offer.offers WHERE seller_sku LIKE 'S11%';
TRUNCATE promotion.promotion_benefit_offer_selection_operations,
         promotion.promotion_benefit_offer_selection_session_members,
         promotion.promotion_benefit_offer_selection_sessions,
         promotion.promotion_benefit_offer_selection_members,
         promotion.promotion_benefit_offer_selection_sets;
SELECT
  (SELECT count(*) FROM offer.offers) AS offers_total,
  (SELECT count(*) FROM offer.offers WHERE seller_sku LIKE 'S11%') AS s11_offers,
  (SELECT count(*) FROM pricing.prices) AS prices_total,
  (SELECT count(*) FROM promotion.promotion_benefit_offer_selection_sets) AS selection_sets,
  (SELECT count(*) FROM promotion.promotion_benefit_offer_selection_members) AS selection_members,
  (SELECT count(*) FROM promotion.promotion_benefit_offer_selection_sessions) AS selection_sessions,
  (SELECT count(*) FROM promotion.promotion_benefit_offer_selection_operations) AS selection_operations;
