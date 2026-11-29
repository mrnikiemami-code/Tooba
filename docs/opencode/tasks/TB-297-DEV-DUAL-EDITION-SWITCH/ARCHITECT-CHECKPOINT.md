# Architect recovery — TB-297 dual edition

Status SOURCE_PREPARED / OPERATIONAL_NOT_RUN. Owner explicitly replaced prior no-new-DB restriction only for permanent tooba_marketplace alongside tooba_alpha, on the same PostgreSQL, no additional Host. Shared backend and Next, 5088/3000. Current TB-296 closure remains open (D10 seller edit, D06 positive marketplace and supplemental evidence audited in ARCHITECT-CLOSURE-AUDIT.md).

Implementation commits d75cd603 (target isolation, commissioning and policy), ac98d608 (Windows launchers and acceptance), plus latest preparation hardening. Read TASK.md and scripts/dev/DUAL-EDITION.md. No database created or migrated by architect, no Windows/PowerShell/.NET execution available here; local OpenCode bridge discovery failed. Worker must verify source, existing runtime and actual DB, run the one coordinated acceptance S01-S12 and STOP_FOR_ARCHITECT. Do not create another Host, clone alpha, reset, weaken guards, or declare acceptance from source. Owner click files are scripts/dev/Start-SingleStore.cmd and Start-Marketplace.cmd after commissioning.

## Recovery after worker c8a9f62e
Operational BLOCKED: S01 PASS, S02 BLOCKED, S03–S11 NOT_RUN, S12 FAIL. Existing nonempty Marketplace found; alpha intact/current. Architect fixes source guard shape and misleading comment; adds explicit existing-DEV adoption gate with OID/system binding and backup before marker. No database touched by architect; review and commissioning remain mandatory. Read ARCHITECT-REMEDIATION.md for exact continuation, not a new full task. TB-296 remains open.

## Recovery after worker 297f651d
S01–S03 PASS: adopted Marketplace OID 180368, both DB heads current, Host 38/38, runner 7/7. Detached Marketplace start failed, direct Serve worked, rollback SingleStore succeeded. Source-only launcher correction: native stream redirection and per-run exit receipt, bounded lease cleanup and competing-start refusal. Keep prepared manifest, backups, marker and existing DLL/Next unchanged. See ARCHITECT-LAUNCHER-CLOSURE.md; no re-Prepare. Operational acceptance remains open; no downstream goal.

## Recovery after e3dce29c
S01–S06/S10/S11 PASS; S07/S08/S09/S12 PARTIAL. One-click both modes proven; strict-mode omitted tenantId corrected by worker. ShippingModule already separates key directories and application discriminators in prepared candidate 2f2f762f; no Host source correction needed for this. Marketplace ring ignore rule hardened; do not commit key XML. Remaining gaps are reference/fixture authoring and isolation evidence. See ARCHITECT-FIXTURE-CLOSURE.md and marketplace-fixtures.cjs. No Host/Next build, Prepare, migration or DB replacement; retain known prepared bytes. TB-296 still open until final acceptance.
