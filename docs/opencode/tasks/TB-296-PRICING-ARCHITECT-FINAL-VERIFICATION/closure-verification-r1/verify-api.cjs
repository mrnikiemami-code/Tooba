// TB-296 final verification — admin/HTTP/SQL connected checks (test-only; no product writes).
const { execFileSync } = require("node:child_process");
const fs = require("node:fs");
const path = require("node:path");
const { randomUUID } = require("node:crypto");

const HOST = process.env.TB296_HOST || "http://127.0.0.1:5088";
const OFFER = process.env.TB296_OFFER;
const SELLER = process.env.TB296_SELLER;
const VARIANT = process.env.TB296_VARIANT;
const SKU = process.env.TB296_SKU;
const STANDARD = "01a16f43-6b4a-7000-8670-4c16e14c6345";
const HEAVY = "01a1785e-01f3-7000-b50d-d6372e756f89";
const POST = "01a16eeb-70b3-7000-87c2-564c82835496";
const TIPAX = "01a1cd43-b98d-7000-b2a9-a35ab39d8058";
const POST_HEAVY = "01a17d0d-e033-7000-af43-49a1daa28822";
const outDir = __dirname;

function psql(q) {
  return execFileSync("docker", ["exec", "postgres-db", "psql", "-U", "admin", "-d", "tooba_alpha", "-tA", "-v", "ON_ERROR_STOP=1", "-c", q], { encoding: "utf8", timeout: 30000 }).trim();
}
const q = (s) => "'" + String(s).replaceAll("'", "''") + "'";

let actor = null;
async function call(route, method = "GET", body, headers = {}) {
  const res = await fetch(HOST + route, {
    method,
    headers: { [ "X-Tooba-Dev-Actor-User-Id" ]: actor, "Accept-Language": "fa", ...(body ? { "Content-Type": "application/json" } : {}), ...headers },
    body: body === undefined ? undefined : JSON.stringify(body),
  });
  const text = await res.text();
  let json = null;
  try { json = text ? JSON.parse(text) : null; } catch { /* non-json */ }
  return { status: res.status, json, text };
}

const ledger = [];
function record(id, result, facts) { ledger.push({ testId: id, result, facts }); console.log(id, result, JSON.stringify(facts)); }
async function detail() {
  const r = await call(`/v1/admin/offers/${OFFER}`);
  if (r.status !== 200) throw new Error("detail failed " + r.status);
  return r.json;
}
async function putShipping(body) {
  return call(`/v1/admin/offers/${OFFER}/fulfillment`, "PUT", body);
}
function linkRows() {
  return psql(`select coalesce(json_agg(method_id order by method_id),'[]'::json) from offer.offer_shipping_methods where offer_id=${q(OFFER)}`);
}
function historyCount() {
  return Number(psql(`select count(*) from offer.offer_history where offer_id=${q(OFFER)}`));
}

(async () => {
  const dev = await fetch(HOST + "/v1/admin/dev-context").then((r) => r.json());
  actor = dev.actorUserId;

  // Pre-state must be the freshly created Draft with no shipping assignment.
  let d = await detail();
  const baseline = JSON.parse(psql(`select json_build_object('links',(select count(*) from offer.offer_shipping_methods where offer_id<>${q(OFFER)}),'nullModes',(select count(*) from offer.offers where offer_id<>${q(OFFER)} and shipping_selection_mode is null),'total',(select count(*) from offer.offers where offer_id<>${q(OFFER)}))`));
  if (d.fulfillmentResponsibility != null || d.fulfillmentShippingMode !== "Automatic") throw new Error("fixture pre-state unexpected");

  // Assign owner/type via the legacy (absent mode) contract.
  let r = await putShipping({ responsibility: "Platform", shippingTypeId: STANDARD, expectedVersion: d.offerRevision });
  if (r.status !== 200) throw new Error("legacy assign failed " + r.status + " " + r.text);
  d = await detail();

  // SHIP-01: only published active owner/type methods.
  const list = await call(`/v1/admin/offers/${OFFER}/shipping-methods?language=fa`);
  const methods = list.json?.methods ?? [];
  const ids = methods.map((m) => m.methodId);
  const dbPublished = JSON.parse(psql(`select coalesce(json_agg(distinct s.draft_id::text),'[]'::json) from shipping.selected_captured_revisions p join shipping.authoring_revision_snapshots s on s.snapshot_id=p.selected_snapshot_id where p.owner_tenant_id='store-alpha' and (s.payload->>'ShippingTypeId')='${STANDARD}'`));
  const labels = methods.map((m) => m.label);
  const activeMethodCodes = dbPublished.length > 0 && ids.every((id) => dbPublished.includes(id)) && !ids.includes(POST_HEAVY);
  record("SHIP-01", activeMethodCodes && methods.length === 2 && labels.every(Boolean) ? "PASS" : "FAIL",
    { status: list.status, ids, labels, dbPublished, excludedHeavyDraft: !ids.includes(POST_HEAVY) });

  // SHIP-03: unassigned/empty type is a true empty answer, not an error.
  const unassigned = await call(`/v1/admin/offers/shipping-methods?responsibility=Platform&shippingTypeId=${STANDARD}&sellerPartyId=${SELLER || ""}&language=fa`);
  record("SHIP-03", unassigned.status === 200 && Array.isArray(unassigned.json?.methods) && unassigned.json.methods.length === methods.length ? "PASS" : "FAIL",
    { status: unassigned.status, count: unassigned.json?.methods?.length, spoofedSellerIgnoredForPlatform: (unassigned.json?.methods ?? []).map((m) => m.methodId).sort().join(",") === [...ids].sort().join(",") });

  // SHIP-04 / SHIP-05 / SHIP-12: Specific set, add/remove, identical replay, exact DB.
  let rev = d.offerRevision;
  r = await putShipping({ responsibility: "Platform", shippingTypeId: STANDARD, shippingMode: "Specific", shippingMethodIds: [POST], expectedVersion: rev });
  const firstOk = r.status === 200; d = await detail();
  const set1 = JSON.parse(linkRows());
  const replay = await putShipping({ responsibility: "Platform", shippingTypeId: STANDARD, shippingMode: "Specific", shippingMethodIds: [POST], expectedVersion: rev });
  const afterReplay = JSON.parse(linkRows());
  record("SHIP-04", firstOk && d.fulfillmentShippingMode === "Specific" && JSON.stringify(d.fulfillmentShippingMethodIds) === JSON.stringify([POST]) && set1.length === 1 ? "PASS" : "FAIL",
    { firstStatus: r.status, mode: d.fulfillmentShippingMode, ids: d.fulfillmentShippingMethodIds, dbLinks: set1 });

  rev = d.offerRevision;
  const add = await putShipping({ responsibility: "Platform", shippingTypeId: STANDARD, shippingMode: "Specific", shippingMethodIds: [POST, TIPAX], expectedVersion: rev });
  d = await detail();
  const set2 = JSON.parse(linkRows());
  rev = d.offerRevision;
  const remove = await putShipping({ responsibility: "Platform", shippingTypeId: STANDARD, shippingMode: "Specific", shippingMethodIds: [TIPAX], expectedVersion: rev });
  d = await detail();
  const set3 = JSON.parse(linkRows());
  rev = d.offerRevision;
  const auto = await putShipping({ responsibility: "Platform", shippingTypeId: STANDARD, shippingMode: "Automatic", expectedVersion: rev });
  d = await detail();
  const set4 = JSON.parse(linkRows());
  record("SHIP-05", [add, remove, auto].every((x) => x.status === 200) && set2.length === 2 && set3.length === 1 && set3[0] === TIPAX && set4.length === 0 && d.fulfillmentShippingMode === "Automatic" ? "PASS" : "FAIL",
    { addStatus: add.status, removeStatus: remove.status, autoStatus: auto.status, set2, set3, set4, mode: d.fulfillmentShippingMode });

  record("SHIP-12", replay.status === 409 && JSON.stringify(afterReplay) === JSON.stringify(set1) ? "PASS" : "FAIL",
    { replayStatus: replay.status, replayError: replay.json?.errorCode, afterReplay, set1 });

  // SHIP-06: invalid shapes never write.
  rev = d.offerRevision;
  const beforeHist = historyCount();
  const dup = await putShipping({ responsibility: "Platform", shippingTypeId: STANDARD, shippingMode: "Specific", shippingMethodIds: [POST, POST], expectedVersion: rev });
  const empty = await putShipping({ responsibility: "Platform", shippingTypeId: STANDARD, shippingMode: "Specific", shippingMethodIds: [], expectedVersion: rev });
  const unknown = await putShipping({ responsibility: "Platform", shippingTypeId: STANDARD, shippingMode: "Specific", shippingMethodIds: [randomUUID()], expectedVersion: rev });
  const malformed = await putShipping({ responsibility: "Platform", shippingTypeId: STANDARD, shippingMode: "Specific", shippingMethodIds: ["not-a-guid"], expectedVersion: rev });
  record("SHIP-06", dup.status === 400 && dup.json?.errorCode === "offer.shipping.method_duplicate"
    && empty.status === 400 && empty.json?.errorCode === "offer.shipping.methods_required"
    && unknown.status === 400 && unknown.json?.errorCode === "offer.shipping.method_unavailable"
    && malformed.status === 400 && historyCount() === beforeHist
    ? "PASS" : "FAIL",
    { dup: dup.json?.errorCode, empty: empty.json?.errorCode, unknown: unknown.json?.errorCode, malformedStatus: malformed.status, malformedCode: malformed.json?.errorCode, historyBefore: beforeHist, historyAfter: historyCount() });

  // SHIP-07: owner/type change requires explicit reconciliation.
  rev = d.offerRevision;
  let rr = await putShipping({ responsibility: "Platform", shippingTypeId: STANDARD, shippingMode: "Specific", shippingMethodIds: [POST], expectedVersion: rev });
  d = await detail(); rev = d.offerRevision;
  const legacyTypeChange = await putShipping({ responsibility: "Platform", shippingTypeId: HEAVY, expectedVersion: rev });
  d = await detail();
  const unchangedAfterReject = d.fulfillmentShippingTypeId === STANDARD && d.fulfillmentShippingMode === "Specific";
  rev = d.offerRevision;
  const wrongTypeMethod = await putShipping({ responsibility: "Platform", shippingTypeId: HEAVY, shippingMode: "Specific", shippingMethodIds: [POST], expectedVersion: rev });
  rev = d.offerRevision;
  const reconcileAuto = await putShipping({ responsibility: "Platform", shippingTypeId: HEAVY, shippingMode: "Automatic", expectedVersion: rev });
  record("SHIP-07", legacyTypeChange.status === 409 && legacyTypeChange.json?.errorCode === "offer.shipping.reconciliation_required"
    && unchangedAfterReject && wrongTypeMethod.status === 400 && wrongTypeMethod.json?.errorCode === "offer.shipping.method_unavailable"
    && reconcileAuto.status === 200 ? "PASS" : "FAIL",
    { legacyStatus: legacyTypeChange.status, legacyCode: legacyTypeChange.json?.errorCode, unchangedAfterReject, wrongTypeStatus: wrongTypeMethod.status, wrongTypeCode: wrongTypeMethod.json?.errorCode, reconcileStatus: reconcileAuto.status });

  // Restore to the fixture's original state: unassigned + Automatic.
  d = await detail();
  const clear = await putShipping({ responsibility: null, shippingTypeId: null, shippingMode: "Automatic", shippingMethodIds: [], expectedVersion: d.offerRevision });
  record("SHIP-25-restore", clear.status === 200 ? "PASS" : "FAIL", { status: clear.status, links: JSON.parse(linkRows()) });

  // SHIP-08: additive migration applied; pre-existing offers have no invented links.
  const migration = psql("select count(*) from offer.__ef_migrations_history where migration_id='20261128120000_AddOfferShippingMethods'");
  const preexistingLinks = psql(`select count(*) from offer.offer_shipping_methods where offer_id<>${q(OFFER)}`);
  const nullModes = psql(`select count(*) from offer.offers where offer_id<>${q(OFFER)} and shipping_selection_mode is null`);
  const total = psql(`select count(*) from offer.offers where offer_id<>${q(OFFER)}`);
  record("SHIP-08", migration === "1" && Number(preexistingLinks) === baseline.links && Number(nullModes) === baseline.nullModes && Number(total) === baseline.total ? "PASS" : "FAIL",
    { migrationApplied: migration === "1", preexistingLinks, nullModes, total, baseline });

  // SHIP-13: concurrent distinct intents at one revision -> exactly one winner.
  d = await detail(); rev = d.offerRevision;
  const bodyA = { responsibility: "Platform", shippingTypeId: STANDARD, shippingMode: "Specific", shippingMethodIds: [POST], expectedVersion: rev };
  const bodyB = { responsibility: "Platform", shippingTypeId: STANDARD, shippingMode: "Specific", shippingMethodIds: [TIPAX], expectedVersion: rev };
  const [ra, rb] = await Promise.all([putShipping(bodyA), putShipping(bodyB)]);
  const winnerSet = JSON.parse(linkRows());
  const codes = [ra.status, rb.status];
  record("SHIP-13", codes.filter((s) => s === 200).length === 1 && codes.filter((s) => s === 409).length === 1 && winnerSet.length === 1 ? "PASS" : "FAIL",
    { statuses: codes, winnerDbLinks: winnerSet });

  // restore again for cleanup
  d = await detail();
  await putShipping({ responsibility: null, shippingTypeId: null, shippingMode: "Automatic", shippingMethodIds: [], expectedVersion: d.offerRevision });

  // Exact fixture cleanup: only our newly created offer (identity guarded).
  const identity = JSON.parse(psql(`select json_build_object('offer',offer_id,'seller',seller_party_id,'sku',seller_sku) from offer.offers where offer_id=${q(OFFER)}`));
  if (identity.seller !== SELLER || identity.sku !== SKU) throw new Error("cleanup identity mismatch " + JSON.stringify(identity));
  psql("BEGIN;" +
    ` DELETE FROM offer.offer_shipping_methods WHERE offer_id=${q(OFFER)};` +
    ` DELETE FROM offer.offer_history WHERE offer_id=${q(OFFER)};` +
    ` DELETE FROM offer.outbox_messages WHERE payload::text LIKE ${q("%" + OFFER + "%")};` +
    ` DELETE FROM offer.offers WHERE offer_id=${q(OFFER)};` +
    " COMMIT;");
  const residual = psql(`select (select count(*) from offer.offers where offer_id=${q(OFFER)})||'|'||(select count(*) from offer.offer_shipping_methods where offer_id=${q(OFFER)})||'|'||(select count(*) from offer.offer_history where offer_id=${q(OFFER)})`);
  record("SHIP-25-cleanup", residual === "0|0|0" ? "PASS" : "FAIL", { residual, identity });

  fs.writeFileSync(path.join(outDir, "shipping-ledger-api.json"), JSON.stringify({ offer: OFFER, seller: SELLER, sku: SKU, ledger }, null, 2));
  console.log("LEDGER", path.join(outDir, "shipping-ledger-api.json"));
})().catch((e) => { console.error("FATAL", e); process.exitCode = 1; });
