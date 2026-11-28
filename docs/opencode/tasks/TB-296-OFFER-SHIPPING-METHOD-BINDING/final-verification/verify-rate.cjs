// TB-296 final verification — SHIP-20 rate/coverage denial for an allowlisted method. Read-only.
const fs = require("node:fs");
const path = require("node:path");
const HOST = "http://127.0.0.1:5088";
const COUNTRY = "e3451206-e503-51a8-91ad-afa9ab70e330";
const COVERED_AREA = "1f8050a8-c325-59fa-959f-82d76b5b2bc5"; // alborz, priced+covered
const UNCOVERED_AREA = "3cefa472-d0ac-5b2e-817b-ae7df7c33382"; // tehran, outside tipax coverage scope
let actor = null;
async function call(route, method = "GET", body) {
  const res = await fetch(HOST + route, {
    method,
    headers: { "X-Tooba-Dev-Actor-User-Id": actor, "Accept-Language": "fa", ...(body ? { "Content-Type": "application/json" } : {}) },
    body: body === undefined ? undefined : JSON.stringify(body),
  });
  const raw = await res.text();
  let json = null; try { json = raw ? JSON.parse(raw) : null; } catch { /* text */ }
  return { status: res.status, json, text: raw };
}
const quote = (area) => call("/v1/admin/shipping-services/tipax/operational-quote", "POST", {
  scope: { countryId: COUNTRY, administrativeAreaId: area },
  cartSubtotalExclusive: 100000, currencyCode: "IRR", optionCode: "express", weightGrams: 1000, itemCount: 1,
});
(async () => {
  actor = (await fetch(HOST + "/v1/admin/dev-context").then((r) => r.json())).actorUserId;
  const covered = await quote(COVERED_AREA);
  const uncovered = await quote(UNCOVERED_AREA);
  const coveredQuoted = covered.json?.isQuoted === true;
  const uncoveredQuoted = uncovered.json?.isQuoted === true;
  const result = covered.status === 200 && uncovered.status === 200 && coveredQuoted && !uncoveredQuoted ? "PASS" : "FAIL";
  console.log("SHIP-20", result, JSON.stringify({
    covered: { status: covered.status, isQuoted: covered.json?.isQuoted, outcome: covered.json?.outcome, reason: covered.json?.reasonCode },
    uncovered: { status: uncovered.status, isQuoted: uncovered.json?.isQuoted, outcome: uncovered.json?.outcome, reason: uncovered.json?.reasonCode },
    allowlistedMethod: "tipax:express",
  }));
  fs.writeFileSync(path.join(__dirname, "shipping-ledger-rate.json"), JSON.stringify({ result, covered: covered.json, uncovered: uncovered.json }, null, 2));
})().catch((e) => { console.error("FATAL", e); process.exitCode = 1; });
