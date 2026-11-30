# Playwright verification — R2 (canonical P01–P35)

Date: 2026-11-30. Route: `http://localhost:3010/admin/promotions/design-preview`.
Playwright 1.65.1, headless Chromium, `NODE_ENV` unset (see note at the end).

## Result

| Metric | Value |
| --- | --- |
| Checks | 23 |
| Passed | 23 |
| Failed | 0 |
| Console errors | 0 |
| Template ids found | 35 canonical (`P01`–`P35`), 0 withdrawn `P0-*` |

Re-runnable: `node playwright-preview-verify-r2.cjs` from any directory (it launches the cached
Playwright browsers directly). The result file next to it is the output of this run.

## What it proves

- All 8 screens render at 1280 and at 390 wide with no horizontal overflow.
- All 35 canonical templates are present, unique, and each has a start configuration.
- The template detail dialog opens once and closes.
- The simulator recomputes per cart fixture (3 carts, 3 changes).
- The interface switches FA/EN and the document `dir`/`lang` follow the DB language registry.
- Zero console errors across the whole run.

## What it does not prove

- It does not prove any engine behaviour. No engine exists yet; this is a design preview.
- It does not prove visual quality to the owner's bar. That is a human review.

## Environment trap found during this run

With `NODE_ENV=production` exported in the shell, `next dev` served a stale bundle that still contained
the withdrawn `P0-*` ids, and the middleware failed with
`EvalError: Code generation from strings disallowed`. The run above was executed with `NODE_ENV` unset.
Anyone re-running this must unset `NODE_ENV` first, or the evidence will describe the wrong build.

## Superseded evidence

`playwright-preview-result-r1-superseded.json` and `playwright-preview-verify-r1-superseded.cjs` are the
previous run. They passed 23/23 against a preview whose template ids were the withdrawn `P0-*` scheme.
They are kept for audit and **must not be cited as evidence for the canonical catalog**.
