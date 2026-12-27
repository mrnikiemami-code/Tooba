-- psql -X -v edition=SingleStore -v deployment=stores -v tenant=store-a -v enroll=false -f scripts/database/check-owner.sql
-- Explicit enrollment is a provisioning operation. Routine verification never creates or reassigns ownership.
\set ON_ERROR_STOP on
BEGIN;
\if :enroll
SELECT pg_catalog.pg_advisory_xact_lock(17320715, 1);
CREATE SCHEMA IF NOT EXISTS tooba_ownership;
REVOKE CREATE ON SCHEMA tooba_ownership FROM PUBLIC;
CREATE TABLE IF NOT EXISTS tooba_ownership.database_owner (
    singleton boolean PRIMARY KEY CHECK (singleton),
    edition text NOT NULL,
    deployment text NOT NULL CHECK (btrim(deployment) <> ''),
    tenant text NOT NULL,
    CHECK ((edition = 'Marketplace' AND tenant = '') OR
           (edition = 'SingleStore' AND btrim(tenant) <> ''))
);
REVOKE ALL ON tooba_ownership.database_owner FROM PUBLIC;
INSERT INTO tooba_ownership.database_owner(singleton, edition, deployment, tenant)
VALUES (true, :'edition', :'deployment', :'tenant')
ON CONFLICT (singleton) DO NOTHING;
\endif
SELECT EXISTS (
    SELECT 1 FROM tooba_ownership.database_owner
    WHERE singleton AND edition = :'edition'
      AND deployment = :'deployment' AND tenant = :'tenant'
) AS owner_matches \gset
\if :owner_matches
COMMIT;
\else
DO $$ BEGIN RAISE EXCEPTION 'Database owner mismatch'; END $$;
\endif
