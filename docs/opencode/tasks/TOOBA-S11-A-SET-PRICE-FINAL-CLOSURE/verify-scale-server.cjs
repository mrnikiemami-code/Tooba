// TOOBA-S11-A-SET-PRICE-SIMPLIFICATION-FINAL — real server selection acceptance (1K / 15K / 500K) with DB verification.
const fs = require("fs");
const crypto = require("crypto");
const { execFileSync } = require("child_process");
const { devActor, client, query } = require("./selection-http.cjs");

const out = "D:/Users/user/source/repos/SarvNewVer-opencode-iso-002/docs/opencode/tasks/TOOBA-S11-A-SET-PRICE-FINAL-CLOSURE";
const checks = [];
const metrics = { scale: {}, payloads: {}, db: {} };
const ok = (id, pass, detail) => { checks.push({ id, pass, detail }); console.log((pass ? "PASS " : "FAIL ") + id + " — " + String(typeof detail === "string" ? detail : JSON.stringify(detail)).slice(0, 220)); };
const md5uuid = (text) => {
  const hex = crypto.createHash("md5").update(text).digest("hex");
  return `${hex.slice(0, 8)}-${hex.slice(8, 12)}-${hex.slice(12, 16)}-${hex.slice(16, 20)}-${hex.slice(20)}`;
};
const sql = (statement) => execFileSync("docker", ["exec", "postgres-db", "psql", "-U", "admin", "-d", "tooba_alpha", "-t", "-A", "-c", statement], { encoding: "utf8" }).trim();
const op = () => crypto.randomUUID();
const q = (over = {}) => query(over);

(async () => {
  const actor = await devActor();
  const api = client(actor);
  const sellerScopeId = md5uuid("s11-seller-scope");
  const sellerApi = client(actor, "/v1/admin/promotion-benefit-offer-selections/seller/" + sellerScopeId);
  const createdSets = [];
  const setsBefore = Number(sql("SELECT count(*) FROM promotion.promotion_benefit_offer_selection_sets"));

  // ————— G04/G05/G06 — server-side eligibility before pagination —————
  {
    const begin = await api.begin(op(), null, null, "IRR", 1000000);
    const s = begin.json;
    const inel = await api.candidates(s.sessionId, s.revision, q({ searchTerms: ["s11inel"] }));
    const ids = (inel.json.offerIds || []).slice().sort();
    const expect = [md5uuid("s11-inel-ok-a"), md5uuid("s11-inel-ok-b")].sort();
    ok("G04-eligibility-before-pagination", inel.status === 200 && inel.json.totalCount === 2 && JSON.stringify(ids) === JSON.stringify(expect),
      `total=${inel.json && inel.json.totalCount}; ids=${ids.join(",")}`);
    const k1 = await api.candidates(s.sessionId, s.revision, q({ searchTerms: ["S11K-"], page: 1 }));
    const k50 = await api.candidates(s.sessionId, s.revision, q({ searchTerms: ["S11K-"], page: 50 }));
    const beyond = await api.candidates(s.sessionId, s.revision, q({ searchTerms: ["S11K-"], page: 51 }));
    const exact = await api.candidates(s.sessionId, s.revision, q({ searchTerms: ["s11k-000001"] }));
    ok("G05-count-pagination", k1.json.totalCount === 1000 && k1.json.offerIds.length === 20 && k50.json.offerIds.length === 20
      && k1.json.offerIds[0] !== k50.json.offerIds[0] && beyond.json.offerIds.length === 0 && exact.json.totalCount === 1,
      `total=${k1.json.totalCount}; p1=${k1.json.offerIds.length}; p50=${k50.json.offerIds.length}; p51=${beyond.json.offerIds.length}; exact=${exact.json.totalCount}`);
    ok("G06-filtering-total-eligible", inel.json.totalCount === 2 && k1.json.totalCount === 1000, `inel=2 of 12 fixtures; K=1000`);
    const cancel = await api.cancel(s.sessionId, s.revision);
    ok("G13-cancel-new-session", cancel.status === 204 || cancel.status === 200, `status=${cancel.status}`);
  }

  // ————— G07 — 1,000 selected offers saved and reopened —————
  let set1k;
  {
    const begin = await api.begin(op(), null, null, "IRR", 1000000);
    const s = begin.json;
    const preview = await api.preview(s.sessionId, s.revision, q({ searchTerms: ["S11K-"] }));
    const wrong = await api.selectAll(s.sessionId, s.revision, op(), q({ searchTerms: ["S11K-"] }), preview.json.matchingCount - 1, preview.json.fingerprint);
    const staleFp = await api.selectAll(s.sessionId, s.revision, op(), q({ searchTerms: ["S11K-"] }), preview.json.matchingCount, "0".repeat(64));
    const sel = await api.selectAll(s.sessionId, s.revision, op(), q({ searchTerms: ["S11K-"] }), preview.json.matchingCount, preview.json.fingerprint);
    const conf = await api.confirm(s.sessionId, sel.json.revision);
    set1k = conf.json;
    createdSets.push(conf.json.selectionSetId);
    const reopened = await api.getSet(conf.json.selectionSetId);
    const dbCount = Number(sql(`SELECT count(*) FROM promotion.promotion_benefit_offer_selection_members m JOIN offer.offers o ON o.offer_id=m.offer_id WHERE m.selection_set_id='${conf.json.selectionSetId}' AND o.seller_sku LIKE 'S11K-%'`));
    const dbOther = Number(sql(`SELECT count(*) FROM promotion.promotion_benefit_offer_selection_members m JOIN offer.offers o ON o.offer_id=m.offer_id WHERE m.selection_set_id='${conf.json.selectionSetId}' AND o.seller_sku NOT LIKE 'S11K-%'`));
    ok("G07-1000", preview.json.matchingCount === 1000 && sel.json.memberCount === 1000 && conf.json.state === "confirmed"
      && reopened.json.memberCount === 1000 && dbCount === 1000 && dbOther === 0 && wrong.status === 409 && staleFp.status === 409,
      `preview=${preview.json.matchingCount}; selected=${sel.json.memberCount}; committed=${reopened.json.memberCount}; db=${dbCount}; dbOther=${dbOther}; wrong=${wrong.status}; staleFp=${staleFp.status}`);
    metrics.scale.k1 = { previewMs: preview.ms, selectAllMs: sel.ms, confirmMs: conf.ms, getSetMs: reopened.ms };
    metrics.db.k1Set = { dbCount, dbOther };
  }

  // ————— G11/G13 — explicit delta max, idempotency, revision conflicts, edit/reopen/cancel —————
  {
    const kIds = sql(`SELECT m.offer_id FROM promotion.promotion_benefit_offer_selection_members m JOIN offer.offers o ON o.offer_id=m.offer_id WHERE m.selection_set_id='${set1k.selectionSetId}' AND o.seller_sku LIKE 'S11K-%' ORDER BY o.seller_sku LIMIT 205`).split("\n");
    const edit = await api.begin(op(), set1k.selectionSetId, 1, "IRR", 1000000);
    const e = edit.json;
    const tooMany = await api.delta(e.sessionId, e.revision, op(), kIds.slice(0, 201), []);
    const validDelta = await api.delta(e.sessionId, e.revision, op(), [], kIds.slice(0, 5));
    const replay = await api.delta(e.sessionId, validDelta.json.revision, crypto.randomUUID(), [], []); // empty rejected
    const wrongRevision = await api.delta(e.sessionId, e.revision, op(), [], kIds.slice(5, 6));
    const sameOpReplayId = crypto.randomUUID();
    const firstDelta = await api.delta(e.sessionId, validDelta.json.revision, sameOpReplayId, kIds.slice(5, 10), []);
    const retry = await api.delta(e.sessionId, validDelta.json.revision, sameOpReplayId, kIds.slice(5, 10), []);
    const conflictOp = await api.delta(e.sessionId, firstDelta.json.revision, sameOpReplayId, kIds.slice(10, 11), []);
    ok("G11-delta-limit", tooMany.status === 400 && tooMany.errorCode === "promotion.benefit_selection.invalid", `201 ids -> ${tooMany.status} ${tooMany.errorCode}`);
    ok("G13-idempotent-retry", firstDelta.status === 200 && retry.status === 200 && retry.json.memberCount === firstDelta.json.memberCount && retry.json.revision === firstDelta.json.revision,
      `first=${firstDelta.json && firstDelta.json.memberCount}@${firstDelta.json && firstDelta.json.revision}; retry=${retry.json && retry.json.memberCount}@${retry.json && retry.json.revision}`);
    ok("G13-revision-and-op-conflicts", wrongRevision.status === 409 && conflictOp.status === 400 && replay.status === 400,
      `wrongRevision=${wrongRevision.status}; opReuse=${conflictOp.status}; emptyDelta=${replay.status}`);
    const cancel = await api.cancel(e.sessionId, firstDelta.json.revision);
    const setAfter = await api.getSet(set1k.selectionSetId);
    ok("G13-cancel-preserves-set", cancel.status < 300 && setAfter.json.memberCount === 1000 && setAfter.json.revision === 1,
      `cancel=${cancel.status}; set=${setAfter.json.memberCount}@${setAfter.json.revision}`);
    const edit2 = await api.begin(op(), set1k.selectionSetId, 1, "IRR", 1000000);
    const cf = await api.confirm(edit2.json.sessionId, edit2.json.revision);
    const cfRetry = await api.confirm(edit2.json.sessionId, edit2.json.revision);
    ok("G13-confirm-idempotent", cf.status === 200 && cfRetry.status === 200 && cfRetry.json.state === "confirmed" && cfRetry.json.memberCount === 1000,
      `confirm=${cf.status}; retry=${cfRetry.status}/${cfRetry.json && cfRetry.json.state}`);
    set1k = { selectionSetId: set1k.selectionSetId, committedSetRevision: cf.json.committedSetRevision };
    metrics.scale.k1Edit = { deltaMs: firstDelta.ms };
  }

  // ————— G08 — 15,000 selected offers saved and reopened —————
  let set15k;
  {
    const begin = await api.begin(op(), null, null, "IRR", 1000000);
    const s = begin.json;
    const page1 = await api.candidates(s.sessionId, s.revision, q({ searchTerms: ["S11M15-"], page: 1 }));
    const preview = await api.preview(s.sessionId, s.revision, q({ searchTerms: ["S11M15-"] }));
    const sel = await api.selectAll(s.sessionId, s.revision, op(), q({ searchTerms: ["S11M15-"] }), preview.json.matchingCount, preview.json.fingerprint);
    const conf = await api.confirm(s.sessionId, sel.json.revision);
    set15k = conf.json;
    createdSets.push(conf.json.selectionSetId);
    const reopened = await api.getSet(conf.json.selectionSetId);
    const dbCount = Number(sql(`SELECT count(*) FROM promotion.promotion_benefit_offer_selection_members m JOIN offer.offers o ON o.offer_id=m.offer_id WHERE m.selection_set_id='${conf.json.selectionSetId}' AND o.seller_sku LIKE 'S11M15-%'`));
    ok("G08-15000", page1.json.totalCount === 15000 && page1.json.offerIds.length === 20 && preview.json.matchingCount === 15000
      && sel.json.memberCount === 15000 && conf.json.state === "confirmed" && reopened.json.memberCount === 15000 && dbCount === 15000,
      `total=${page1.json.totalCount}; preview=${preview.json.matchingCount}; committed=${reopened.json.memberCount}; db=${dbCount}`);
    metrics.scale.k15 = { candidatesMs: page1.ms, previewMs: preview.ms, selectAllMs: sel.ms, confirmMs: conf.ms, getSetMs: reopened.ms };
    metrics.payloads.k15 = { candidatesBytes: page1.bytes, previewBytes: preview.bytes, selectAllBytes: sel.bytes, confirmBytes: conf.bytes };
  }

  // ————— G09 — 500,000 selected offers committed and counted —————
  {
    const begin = await api.begin(op(), null, null, "IRR", 1000000);
    const s = begin.json;
    const start500 = Date.now();
    const page1 = await api.candidates(s.sessionId, s.revision, q({ searchTerms: ["S11M500-"], page: 1 }));
    const preview = await api.preview(s.sessionId, s.revision, q({ searchTerms: ["S11M500-"] }));
    const sel = await api.selectAll(s.sessionId, s.revision, op(), q({ searchTerms: ["S11M500-"] }), preview.json.matchingCount, preview.json.fingerprint);
    const selectedPage = await api.selected(s.sessionId, sel.json.revision, q({ page: 1 }));
    const conf = await api.confirm(s.sessionId, sel.json.revision);
    const set = conf.json;
    createdSets.push(set.selectionSetId);
    const reopened = await api.getSet(set.selectionSetId);
    const dbCount = Number(sql(`SELECT count(*) FROM promotion.promotion_benefit_offer_selection_members WHERE selection_set_id='${set.selectionSetId}'`));
    const dbRead = Number(sql(`SELECT count(*) FROM promotion.promotion_benefit_offer_selection_members m JOIN offer.offers o ON o.offer_id=m.offer_id WHERE m.selection_set_id='${set.selectionSetId}' AND o.seller_sku LIKE 'S11M500-%'`));
    const totalMs = Date.now() - start500;
    ok("G09-500000", page1.json.totalCount === 500000 && page1.json.offerIds.length === 20 && preview.json.matchingCount === 500000
      && sel.json.memberCount === 500000 && selectedPage.status === 200 && selectedPage.json.totalCount === 500000 && selectedPage.json.offerIds.length === 20
      && conf.json.state === "confirmed" && reopened.json.memberCount === 500000
      && dbCount === 500000 && dbRead === 500000,
      `total=${page1.json.totalCount}; preview=${preview.json.matchingCount}; committed=${reopened.json.memberCount}; db=${dbCount}; dbPrefix=${dbRead}; totalMs=${totalMs}`);
    metrics.scale.k500 = { candidatesMs: page1.ms, previewMs: preview.ms, selectAllMs: sel.ms, selectedPageMs: selectedPage.ms, confirmMs: conf.ms, getSetMs: reopened.ms, totalMs };
    metrics.payloads.k500 = { candidatesBytes: page1.bytes, candidatesIds: page1.json.offerIds.length, previewBytes: preview.bytes,
      selectedPageBytes: selectedPage.bytes, selectedIds: selectedPage.json.offerIds.length,
      selectAllBytes: sel.bytes, confirmBytes: conf.bytes, getSetBytes: reopened.bytes };
    metrics.db.k500Set = { dbCount, dbRead };
  }

  // ————— G14 — price change revalidates existing selection; explicit resolution —————
  {
    const revalHigh = await api.revalidate(set1k.selectionSetId, set1k.committedSetRevision, 1600000);
    const afterHigh = await api.getSet(set1k.selectionSetId);
    ok("G14-revalidate-blocks", revalHigh.status === 200 && revalHigh.json.valid === false && revalHigh.json.invalidCount === 1000
      && revalHigh.json.reasons.priceAboveOrEqual === 1000 && afterHigh.json.memberCount === 1000 && afterHigh.json.revision === set1k.committedSetRevision,
      `valid=${revalHigh.json && revalHigh.json.valid}; invalid=${revalHigh.json && revalHigh.json.invalidCount}; set=${afterHigh.json.memberCount}@${afterHigh.json.revision}`);
    const lowered = await api.revalidate(set1k.selectionSetId, set1k.committedSetRevision, 1400000);
    // Partial invalidation: 25 fixture prices drop to 1,300,000 (below 1,400,000 special).
    sql(`UPDATE pricing.prices SET amount = 1300000 WHERE offer_id IN (SELECT offer_id FROM offer.offers WHERE seller_sku BETWEEN 'S11K-000001' AND 'S11K-000025')`);
    const partial = await api.revalidate(set1k.selectionSetId, lowered.json.set.revision, 1400000);
    const unchanged = await api.getSet(set1k.selectionSetId);
    const resolved = await api.removeInvalid(set1k.selectionSetId, lowered.json.set.revision, 1400000, op());
    const afterResolve = await api.getSet(set1k.selectionSetId);
    sql(`UPDATE pricing.prices SET amount = 1500000 WHERE offer_id IN (SELECT offer_id FROM offer.offers WHERE seller_sku LIKE 'S11K-%')`);
    ok("G14-explicit-resolution", lowered.json.valid === true && partial.json.valid === false && partial.json.invalidCount === 25
      && unchanged.json.memberCount === 1000 && unchanged.json.revision === lowered.json.set.revision
      && resolved.status === 200 && resolved.json.memberCount === 975 && resolved.json.revision === unchanged.json.revision + 1
      && resolved.json.specialPriceMinor === 1400000,
      `lowered=${lowered.json.valid}@${lowered.json.set.revision}; partialInvalid=${partial.json.invalidCount}; removedTo=${resolved.json.memberCount}@${resolved.json.revision}`);
    const staleRev = await api.revalidate(set1k.selectionSetId, lowered.json.set.revision, 1500000);
    ok("G14-set-revision-conflict", staleRev.status === 409, `staleRevision=${staleRev.status}`);
    set1k.committedSetRevision = afterResolve.json.revision;
  }

  // ————— G15 — concurrent invalidation fails safely —————
  {
    const begin = await api.begin(op(), set15k.selectionSetId, set15k.committedSetRevision, "IRR", 1000000);
    const s = begin.json;
    const sel = await api.selectAll(s.sessionId, s.revision, op(), q({ searchTerms: ["S11M15-"] }), 15000, (await api.preview(s.sessionId, s.revision, q({ searchTerms: ["S11M15-"] }))).json.fingerprint);
    const threeIds = sql(`SELECT offer_id FROM offer.offers WHERE seller_sku IN ('S11M15-0000001','S11M15-0000002','S11M15-0000003')`).split("\n");
    sql(`UPDATE pricing.prices SET amount = 900000 WHERE offer_id IN ('${threeIds.join("','")}')`);
    const staleConfirm = await api.confirm(s.sessionId, sel.json.revision);
    const setAfter = await api.getSet(set15k.selectionSetId);
    const sessionAfter = await api.session(s.sessionId);
    sql(`UPDATE pricing.prices SET amount = 2000000 WHERE offer_id IN ('${threeIds.join("','")}')`);
    // Explicit resolution within the edit session: remove the three invalid members, then confirm.
    const fixed = await api.delta(s.sessionId, sel.json.revision, op(), [], threeIds);
    const confirm2 = await api.confirm(s.sessionId, fixed.json.revision);
    const setFinal = await api.getSet(set15k.selectionSetId);
    ok("G15-concurrent-invalidation", staleConfirm.status === 409 && staleConfirm.errorCode === "promotion.benefit_selection.selection_stale"
      && setAfter.json.memberCount === 15000 && setAfter.json.revision === set15k.committedSetRevision && sessionAfter.json.state === "editing"
      && confirm2.status === 200 && setFinal.json.memberCount === 14997 && setFinal.json.revision === set15k.committedSetRevision + 1,
      `staleConfirm=${staleConfirm.status}/${staleConfirm.errorCode}; setBefore=${setAfter.json.memberCount}@${setAfter.json.revision}; final=${setFinal.json.memberCount}@${setFinal.json.revision}`);
    set15k.committedSetRevision = setFinal.json.revision;
  }

  // ————— G21 — real owner-scope isolation (admin-seller route with a real fixture seller id) —————
  {
    const begin = await sellerApi.begin(op(), null, null, "IRR", 1000000);
    const s = begin.json;
    ok("G21-scope-owner", begin.status === 200 && s.ownerSellerId === sellerScopeId, `owner=${s.ownerSellerId}`);
    const own = await sellerApi.candidates(s.sessionId, s.revision, q({ searchTerms: ["S11K-"] }));
    const foreign = await sellerApi.candidates(s.sessionId, s.revision, q({ searchTerms: ["S11M15-"] }));
    const foreignId = md5uuid("s11-offer-S11M15-1");
    const ownId = md5uuid("s11-offer-S11K-1");
    const denyAdd = await sellerApi.delta(s.sessionId, s.revision, op(), [foreignId], []);
    const allowAdd = await sellerApi.delta(s.sessionId, s.revision, op(), [ownId], []);
    const conf = await sellerApi.confirm(s.sessionId, allowAdd.json.revision);
    if (conf.status === 200) createdSets.push(conf.json.selectionSetId);
    const platformGet = await api.getSet(conf.json.selectionSetId);
    const platformSession = await api.session(s.sessionId);
    const otherSeller = client(actor, "/v1/admin/promotion-benefit-offer-selections/seller/" + md5uuid("s11-other-seller"));
    const otherGet = await otherSeller.getSet(conf.json.selectionSetId);
    ok("G21-scope-isolation", own.json.totalCount === 1000 && foreign.json.totalCount === 0 && denyAdd.status === 400
      && denyAdd.errorCode === "promotion.benefit_selection.offer_ineligible" && allowAdd.status === 200 && allowAdd.json.memberCount === 1
      && platformGet.status === 404 && platformSession.status === 404 && otherGet.status === 404,
      `own=${own.json.totalCount}; foreign=${foreign.json.totalCount}; deny=${denyAdd.status}/${denyAdd.errorCode}; crossGet=${platformGet.status}; crossSession=${platformSession.status}; otherSeller=${otherGet.status}`);
  }

  metrics.setsCreatedBeforeCleanup = Number(sql("SELECT count(*) FROM promotion.promotion_benefit_offer_selection_sets")) - setsBefore;
  fs.writeFileSync(out + "/scale-server-evidence.json", JSON.stringify({ checks, metrics }, null, 2));
  console.log(JSON.stringify({ total: checks.length, failed: checks.filter((c) => !c.pass) }, null, 2));
})().catch((error) => {
  fs.writeFileSync(out + "/scale-server-evidence.json", JSON.stringify({ checks, error: String(error && error.stack || error) }, null, 2));
  console.error(error);
  process.exit(1);
});
