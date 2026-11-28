# Impeccable evaluation — Offer Shipping tab (audit only, no redesign)

## Critique (approved design, actual implementation)
- Approved preview choices retained: responsibility/type selects, two-option selection-mode segment, removable method chips with a searchable add-picker, empty/loading/error states, no extra Save.
- Risk found earlier: the shared card clips absolute popups; the architect fixed the primitive (`searchable-select.tsx`) to constrain the popup to available viewport space (commit `540425c64`). The shipping card also keeps `overflow: visible`.

## Explicit design choices
- Keep the existing Design System (`SearchableSelect`, card/field/token CSS, shared Save/MessageBox) and the module-local `shipping-tab.module.css` only for the approved segmented/chip/picker layout.
- Stale selected ids are retained with a warning chip; no silent removal or Automatic widening.
- Owner/type change resets to Automatic and clears the specific set in `shipping-tab-connected.tsx`.

## Implementation check (real Chromium, actual served Next 3000, candidate 92dcbe1b)
- 390×844: tab and controls present, `dir=rtl`; popup box `top 638.4`, `bottom 796.4` within viewport `844`; no horizontal overflow; Escape closes; search “tipax” yields one option; select and remove round-trip works without saving.
- Deliberate out-of-viewport probe is rejected by the same bound predicate (negative control PASS).
- 1440×900 `/en/`: root `dir=ltr`, `lang=en-US`, English mode copy; same tab reused.\n- SHIP-02: aborted `/shipping-methods` request shows the localized blocking error (not a false empty list), leaves the persisted mode unchanged, and the restored request loads the real list.

No redesign, no screenshots, no unrelated tab changes.
