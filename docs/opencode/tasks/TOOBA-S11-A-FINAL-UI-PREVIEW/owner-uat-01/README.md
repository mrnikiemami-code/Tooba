# TOOBA-S11-A — Owner UAT correction 01
Status: SOURCE UPDATED / RUNTIME NOT RUN. Design-only, no new integration.

Owner feedback:
- The number of registered languages must not determine the number of displayed fields.
- A campaign currency and its monetary conditions must not contradict each other.
- Campaign ownership must be clear and distinct from funding.

Design decisions:
- The Basic tab contains a single campaign-name input and a registry-driven content-language dropdown, with completion count and a mark for completed translations. Switching content language does not change UI language. Editing never falls back to a different language's text. Legacy fixture aliases are supported only for their matching languages; all edits use registry identity. Read-only, heading and list use registry-driven display fallback. The existing optional description remains unchanged.
- The campaign is the single base currency. Explicit currency conditions are equality-only and read-only from Basic. Historical/cart amounts and dynamic sale-price/currency filters inherit the campaign currency. Existing conflicting conditions display a repair action; changing currency in a monetary comparison clears the incompatible thresholds, never converts or silently reinterprets them. Once currency-dependent conditions exist, changing the campaign currency is disabled until those conditions are removed. A draft can be incomplete, but review shows validation rather than treating the conflict as valid. No runtime FX, tax, API or database behavior is implemented.
- The platform administrator may choose platform or a sample seller. In seller context the current seller is fixed; in SingleStore the store is fixed. Owner means the party responsible for campaign management and publication, not automatically the party paying for the benefit. Seller-owned campaign preview benefits/funding/simulator use the seller edition. Actual authority and seller scope enforcement are deferred to integration.
- Existing historical evidence is preserved; the previous A48 script assumed simultaneous name inputs and is superseded for this specific UX by the new follow-up script.
- New pure model tests: preview-registry-name.test.ts and preview-currency-model.test.ts. Not run here (no local access); build and browser tests must be run in existing environment on port 3000. No PASS claimed for the new correction.
