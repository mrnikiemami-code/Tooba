# S08-A reference authoring activation — architect corrective handover

Date: 2026-12-09. Existing branch: opencode/iso-agents-002.

Source corrections:
- fa4b0f96c247fd8268dd1017c7a9eb147f159401: explicit opt-in Development-only reference route composition. Existing owner endpoint handlers, validation, CQRS, scopes and authorization are reused.
- dd22ac6905b84e215120d3bd0153f4f83fd03298: expanded real PostgreSQL private Host tests for registry label IDs, owner reference isolation, independent management grants, unavailable authority and retirement revision.

No migrations, grants, bulk engine, selector components or prior evidence have been modified. Source corrections are not runtime PASS.

## Activation boundary

Production and default Development remain unmapped. Full CustomerAudience routes remain gated. Only the existing list, resolve, create, labels, retire and reactivate routes for platform, admin-seller and seller can be exposed by the Development reference opt-in. Membership reads, assignments and bulk routes are not activated by this switch. Economic schema-1 execution is unaffected.

For the existing Development Host only, the explicit configuration key is CustomerAudience:DevelopmentReferenceEndpoints:Enabled (environment variable CustomerAudience__DevelopmentReferenceEndpoints__Enabled=true). This is a deployment-time switch, not a user authorization bypass. Do not set it in committed production configuration. Do not enable on the running DEV Host until both existing database schemas/status and applicable permissions are verified and the operator authorizes that DEV change. Restart only the existing Host if required, keeping :5088 and Next :3000 unchanged. If Development or applicable authority is unavailable, report the exact blocker; do not fake actors or permissions, and do not create another Host or port.

## Remaining evidence only

- Fast-forward to the architect handover head. Build affected backend once. Run CustomerAudiencePrivateHttpTests with its existing explicit DEV opt-in and verified target settings; run both editions of the real owner test and both cases of the Development route inventory test. Check zero fixture residuals. The previous private tests had already passed at historical evidence; the expanded tests are NOT_RUN.
- Reconcile supplementary provider evidence by actual dependency/source identity; execute only mandatory still-unproven cases. Do not repeat the accepted 500K lifecycle or unrelated baseline guards without an affected dependency. Preserve the six opt-in Promotion skips and any NOT_RUN until explicitly reconciled.
- Verify the existing DEV actor's canonical permissions through the real AccessControl mechanism. Reference reads require customeraudience.view; create/rename/retire/reactivate also require customeraudience.manage. Do not seed convenient grants or bypass scope. Use existing active registry IDs and default language. Record the exact campaign and disposable owner reference IDs before any mutation/cleanup.
- On the existing real workspace, create disposable real references via the owner API using unique codes. Use at most 20 active references in one kind and more than 20 in the other kind, with actual owner totals, never a synthetic frontend response. Verify both pickers, search, page 20, select-all-filtered, real mixed inclusion/exclusion and save/reopen, registry labels, retire/stale revision rejection and cross-owner denial. If unrelated existing records prevent a small-list test, do not modify them; use an authorized isolated existing owner scope or report the blocker. No direct SQL creation. Preserve exact identity and independently verify safe cleanup of test-owned rows only; never delete unrelated data.
- Capture actual network payloads, screenshots, RTL and existing active languages, test results and reconciled matrix under a new evidence subdirectory. Existing successful runtime results and baseline debt stay unchanged. Never equate missing registry translations with a fully translated UI.
- Stop at architect review. Do not start S08-B or activate production routes. Commit and push all evidence before stopping.

The architect has no access to the local Host, DB or browser; build and execution are pending.
