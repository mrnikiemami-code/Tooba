-- Confirmed existing DEV only. Synthetic isolated offers; all changes roll back.
BEGIN;
DO $proof$
DECLARE
    owner_id uuid := gen_random_uuid();
    other_owner uuid := gen_random_uuid();
    variant_id uuid := gen_random_uuid();
    target_id uuid := gen_random_uuid();
    protected_id uuid := gen_random_uuid();
    actor_id uuid := gen_random_uuid();
    operation_id uuid := gen_random_uuid();
    rev timestamptz := clock_timestamp();
    result text;
BEGIN
    INSERT INTO offer.offers(offer_id,catalog_variant_id,seller_party_id,status,channel,created_at,updated_at)
    VALUES (target_id,variant_id,owner_id,'Draft','Direct',rev,rev),
           (protected_id,gen_random_uuid(),owner_id,'Active','Direct',rev,rev);
    result := offer.try_delete_unused_offer(target_id,owner_id,rev,operation_id,actor_id,rev);
    IF result <> 'unknown' OR NOT EXISTS (SELECT 1 FROM offer.offers WHERE offer_id=target_id)
        THEN RAISE EXCEPTION 'Unknown history did not fail closed'; END IF;
    -- Synthetic-only demonstration of the atomic storage contract, NOT evidence of
    -- participant coverage. Application code must not promote this epoch yet.
    UPDATE offer.reference_fences SET coverage_epoch=1 WHERE offer_id IN (target_id,protected_id);
    result := offer.try_delete_unused_offer(target_id,other_owner,rev,operation_id,actor_id,rev);
    IF result <> 'not_found' THEN RAISE EXCEPTION 'Cross-owner disclosure'; END IF;
    result := offer.try_delete_unused_offer(target_id,owner_id,rev-interval '1 second',operation_id,actor_id,rev);
    IF result <> 'conflict' THEN RAISE EXCEPTION 'Stale revision accepted'; END IF;
    UPDATE offer.reference_fences SET protected_at=rev WHERE offer_id=protected_id;
    result := offer.try_delete_unused_offer(protected_id,owner_id,rev,operation_id,actor_id,rev);
    IF result <> 'protected' OR NOT EXISTS (SELECT 1 FROM offer.offers WHERE offer_id=protected_id)
        THEN RAISE EXCEPTION 'Reference protection failed'; END IF;
    result := offer.try_delete_unused_offer(target_id,owner_id,rev,operation_id,actor_id,rev);
    IF result <> 'deleted' OR EXISTS (SELECT 1 FROM offer.offers WHERE offer_id=target_id)
        THEN RAISE EXCEPTION 'Physical delete not observed'; END IF;
    IF NOT EXISTS (SELECT 1 FROM offer.reference_fences WHERE offer_id=target_id
        AND deletion_operation_id=operation_id AND deletion_actor_user_id=actor_id AND deleted_at=rev AND deleted_revision=rev)
        THEN RAISE EXCEPTION 'Durable receipt missing'; END IF;
    result := offer.try_delete_unused_offer(target_id,owner_id,rev,operation_id,actor_id,rev);
    IF result <> 'replayed' THEN RAISE EXCEPTION 'Exact replay not recognized'; END IF;
    result := offer.try_delete_unused_offer(target_id,owner_id,rev,gen_random_uuid(),actor_id,rev);
    IF result <> 'conflict' THEN RAISE EXCEPTION 'Changed operation accepted'; END IF;
    BEGIN
        INSERT INTO offer.offers(offer_id,catalog_variant_id,seller_party_id,status,channel,created_at,updated_at)
        VALUES(target_id,variant_id,owner_id,'Draft','Direct',rev,rev);
        RAISE EXCEPTION 'Deleted identity resurrected';
    EXCEPTION WHEN unique_violation THEN NULL;
    END;
    RAISE NOTICE 'Offer fence local storage assertions passed (not cross-domain coverage proof)';
END;
$proof$;
ROLLBACK;
