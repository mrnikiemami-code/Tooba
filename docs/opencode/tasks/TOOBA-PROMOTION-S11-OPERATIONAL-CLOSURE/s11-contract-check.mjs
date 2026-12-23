// Focused offline S11 contract checks (no DB mutation, no full test suite).
// Executed through the fenced runner:
//   node scripts/orchestration/tooba-orch.mjs test --gate S11-W1-CONTRACT-FREEZE --inputs ... -- node <this file>
import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";

const HERE = path.dirname(fileURLToPath(import.meta.url));
const SQL_FILE = path.join(HERE, "20261221010000_PromotionS11ContractFreeze.sql");
const JSON_FILE = path.join(HERE, "s11-contract.json");
const contract = JSON.parse(fs.readFileSync(JSON_FILE, "utf8"));
const sql = fs.readFileSync(SQL_FILE, "utf8");
const downMarker = "-- ============================== DOWN ==============================";
const downIndex = sql.indexOf(downMarker);
const up = downIndex >= 0 ? sql.slice(0, downIndex) : "";
const down = downIndex >= 0 ? sql.slice(downIndex) : "";
const REPO_ROOT = path.resolve(HERE, "..", "..", "..", "..");

function assert(cond, msg) {
  if (!cond) throw new Error(msg);
}
function eq(actual, expected, label) {
  const a = JSON.stringify(actual);
  const e = JSON.stringify(expected);
  if (a !== e) throw new Error(`${label}: expected ${e} got ${a}`);
}
function includesAll(text, needles, label) {
  for (const n of needles) {
    if (!text.includes(n)) throw new Error(`${label}: missing "${n}"`);
  }
}
function collectGateRefs(value, out = new Set()) {
  if (typeof value === "string") {
    if (value.startsWith("GATE-")) out.add(value);
  } else if (Array.isArray(value)) {
    for (const v of value) collectGateRefs(v, out);
  } else if (value && typeof value === "object") {
    for (const v of Object.values(value)) collectGateRefs(v, out);
  }
  return out;
}

const APPROVED_FAMILIES = [
  "percentage_off",
  "fixed_amount_off",
  "set_price",
  "gift_product",
  "gift_bundle",
  "gift_choice",
  "shipping_discount",
  "cashback",
  "loyalty_points",
];
const EXPECTED_GATES = [
  "GATE-CHOOSE-N",
  "GATE-MARGINAL-TIER",
  "GATE-COUPON-CODE-POLICY",
  "GATE-COUPON-ORDERING-EXCLUSIVITY",
  "GATE-COMPOSITION-CONFLICT",
  "GATE-SETPRICE-UNCONVENTIONAL-THRESHOLD",
  "GATE-GIFT-SUPPLY-VALUATION-CONTRACT",
  "GATE-CREDIT-REDEMPTION-RELEASE",
  "GATE-LOYALTY-PROGRAM-FUNDING",
  "GATE-SHIPPING-QUOTE-SCOPE",
  "GATE-BUNDLE-CATALOG-CONTRACT",
  "GATE-BUDGET-FUNDING-RESIDUAL-REFUND",
  "GATE-TAX-ORDERING",
  "GATE-REFUND-ALLOCATION",
  "GATE-PARTICIPATION-LIFECYCLE-EDGES",
  "GATE-PARTNER-MASTER-REGISTRY",
];
const LIFECYCLE_STATES = ["draft", "confirmed", "published", "active", "expired", "withdrawn", "superseded"];
const PERSISTENCE_TABLES = [
  "campaign_contract_revisions",
  "campaign_benefits",
  "campaign_benefit_gift_items",
  "campaign_benefit_set_price_targets",
  "campaign_benefit_combination_items",
  "campaign_benefit_shipping_methods",
  "campaign_benefit_tiers",
  "campaign_benefit_tier_components",
  "campaign_benefit_tier_gifts",
  "campaign_funding_plans",
  "campaign_funding_allocations",
  "campaign_gift_valuations",
  "campaign_limits",
  "campaign_benefit_caps",
  "campaign_tier_caps",
  "campaign_funder_limits",
  "campaign_contract_transitions",
];

const tests = [];
const test = (name, fn) => tests.push({ name, fn });

test("metadata identifies the S11 contract-freeze job and lease", () => {
  assert(contract.contractId === "TOOBA-S11-CONTRACT-FREEZE", "contractId");
  assert(/^1\.0\.0$/.test(contract.contractVersion), "contractVersion");
  assert(contract.status.includes("FROZEN"), "status must be frozen");
  assert(contract.branch === "opencode/iso-agents-002", "branch");
  assert(contract.frozenOn === "2026-12-21", "frozenOn");
  eq(contract.job, { id: "S11-W1-CONTRACT-FREEZE", leaseId: "L00030", leaseToken: 30, issue: "ENGA-35" }, "job");
  assert(Array.isArray(contract.authority) && contract.authority.length >= 10, "authority list");
});

test("money law is integer minor units, campaign currency, no implicit FX", () => {
  assert(contract.money.storage.includes("integer_minor_units"), "storage");
  assert(contract.money.currencySource.includes("campaign_contract_revisions.currency"), "currencySource");
  assert(contract.money.currencyPattern === "^[A-Z]{3}$", "currencyPattern");
  assert(contract.money.noImplicitFx === true, "noImplicitFx");
  assert(contract.money.noIrrTomanEquivalence === true, "noIrrTomanEquivalence");
  assert(contract.money.rounding.includes("largest_remainder"), "rounding");
  assert(contract.money.sharesUnit === "integer_basis_points", "sharesUnit");
  assert(contract.money.sharesExactSum === 10000, "sharesExactSum");
});

test("exactly nine approved benefit families are frozen", () => {
  assert(contract.benefitFamilies.approvedCount === 9, "approvedCount");
  eq(contract.benefitFamilies.enum, APPROVED_FAMILIES, "families enum");
  eq(Object.keys(contract.benefitFamilies.families).sort(), [...APPROVED_FAMILIES].sort(), "families keys");
});

test("every family declares typed parameters, receipt modes and invariants", () => {
  for (const name of APPROVED_FAMILIES) {
    const family = contract.benefitFamilies.families[name];
    assert(typeof family.approvedName === "string" && family.approvedName.length > 0, `${name}.approvedName`);
    assert(contract.benefitFamilies.forms.includes(family.form), `${name}.form`);
    assert(Array.isArray(family.typedParameters) && family.typedParameters.length > 0, `${name}.typedParameters`);
    for (const p of family.typedParameters) {
      assert(typeof p.name === "string" && p.name.length > 0, `${name} param name`);
      assert(typeof p.type === "string" && p.type.length > 0, `${name}.${p.name} type`);
      assert(typeof p.nullable === "boolean" || p.const !== undefined || p.requiredWhen, `${name}.${p.name} nullability/requirement`);
    }
    assert(Array.isArray(family.receiptModes) && family.receiptModes.length > 0, `${name}.receiptModes`);
    assert(Array.isArray(family.publishInvariants) && family.publishInvariants.length >= 2, `${name}.publishInvariants`);
  }
});

test("percentage_off is once-only, bps-ranged and uses the campaign Items scope", () => {
  const f = contract.benefitFamilies.families.percentage_off;
  const p = f.typedParameters.find((x) => x.name === "percentage_bps");
  assert(p && p.range === "0..10000", "percentage_bps range");
  const target = f.typedParameters.find((x) => x.name === "target");
  assert(target && target.values.includes("campaign_items_scope"), "target");
  eq(f.receiptModes, ["once"], "receiptModes");
  assert(f.publishInvariants.some((x) => x.includes("never multiplied")), "no repeat multiplication invariant");
});

test("fixed_amount_off freezes total, per-unit and repeating complete-composition modes", () => {
  const f = contract.benefitFamilies.families.fixed_amount_off;
  const mode = f.typedParameters.find((x) => x.name === "fixed_mode");
  eq(mode.values, ["total", "per_unit", "repeating_combination"], "fixed_mode");
  const combo = f.typedParameters.find((x) => x.name === "combination_items");
  assert(combo.cardinality.includes("1..50"), "combination cardinality 1..50");
  assert(f.publishInvariants.some((x) => x.includes("min_i floor(q_i / required_i)")), "repeat composition formula");
  assert(f.publishInvariants.some((x) => x.includes("only consumed units are discounted")), "consumed-unit allocation");
});

test("set_price keeps unit explicit-Offer targets and fixed all-of bundle first", () => {
  const f = contract.benefitFamilies.families.set_price;
  const variant = f.typedParameters.find((x) => x.name === "set_price_variant");
  eq(variant.values, ["unit", "bundle"], "set_price variants");
  const targets = f.typedParameters.find((x) => x.name === "price_targets");
  assert(targets.cardinality.includes("1..60"), "set price 60 identity cap");
  assert(f.publishInvariants.some((x) => x.includes("strictly below authoritative current price")), "no price increase");
  assert(f.publishInvariants.some((x) => x.includes("Catalog") && x.includes("never redefines")), "Catalog ownership");
  const chooseN = f.typedParameters.find((x) => x.name === "choose_n_count");
  assert(chooseN.gateId === "GATE-CHOOSE-N", "choose-n gate");
});

test("gift_product is the unified all-gifts benefit with no price fields", () => {
  const f = contract.benefitFamilies.families.gift_product;
  const items = f.typedParameters.find((x) => x.name === "gift_items");
  assert(items.cardinality.includes("1..20"), "max 20 combined rows");
  assert(JSON.stringify(items.item).includes("offer|bundle"), "typed offer/bundle identity");
  assert(items.item.offer_id === "uuid", "required reference Offer on gift row");
  assert(f.typedParameters.every((x) => !/price|valuation/i.test(x.name)), "no price/valuation field in gift benefit");
  assert(f.publishInvariants.some((x) => x.includes("gift-only")), "gift-only allowed with no sale price");
  assert(f.publishInvariants.some((x) => x.includes("valid authorized reference Offer")), "reference Offer gate");
  assert(f.publishInvariants.some((x) => x.includes("removed/invalid")), "same-product removal");
});

test("gift_bundle is preserved legacy-only and shares the typed bundle row shape", () => {
  const f = contract.benefitFamilies.families.gift_bundle;
  const items = f.typedParameters.find((x) => x.name === "gift_items");
  assert(items.item.row_kind === "bundle", "bundle-only legacy row kind");
  assert(items.item.offer_id === "uuid", "bundle gift row requires reference Offer");
  assert(f.publishInvariants.some((x) => x.includes("Legacy") && x.includes("readable")), "legacy readable");
  assert(f.publishInvariants.some((x) => x.toLowerCase().includes("no new independent gift-bundle creation")), "no new standalone card");
});

test("gift_choice is exactly one available Offer or complete Bundle, no repeat", () => {
  const f = contract.benefitFamilies.families.gift_choice;
  const choices = f.typedParameters.find((x) => x.name === "choices");
  assert(choices.cardinality.includes("1..20"), "choice max 20");
  const count = f.typedParameters.find((x) => x.name === "choose_count");
  assert(count.const === 1, "fixed choose_count=1");
  eq(f.receiptModes, ["once"], "choice once only");
  assert(f.publishInvariants.some((x) => x.includes("one complete instance")), "complete bundle choice");
  assert(f.publishInvariants.some((x) => x.includes("never substituted")), "no auto substitution");
});

test("shipping_discount is fee-only, once-only with bounded method scope", () => {
  const f = contract.benefitFamilies.families.shipping_discount;
  const kind = f.typedParameters.find((x) => x.name === "shipping_discount_kind");
  eq(kind.values, ["free", "percentage", "fixed"], "shipping kinds");
  const scope = f.typedParameters.find((x) => x.name === "shipping_method_scope");
  eq(scope.values, ["all_authorized", "selected"], "shipping scope");
  const methods = f.typedParameters.find((x) => x.name === "selected_method_codes");
  assert(methods.cardinality === "1..200", "bounded method selection");
  eq(f.receiptModes, ["once"], "shipping once only");
  assert(f.publishInvariants.some((x) => x.includes("Target is shipping fee only")), "fee-only target");
  assert(f.publishInvariants.some((x) => x.includes("GATE-SHIPPING-QUOTE-SCOPE")), "mixed-seller quote gate");
});

test("cashback v2 is deferred net-merchandise credit, once-only, never payable reduction", () => {
  const f = contract.benefitFamilies.families.cashback;
  const version = f.typedParameters.find((x) => x.name === "credit_version");
  assert(version.const === 2, "credit_version 2");
  const kind = f.typedParameters.find((x) => x.name === "credit_kind");
  eq(kind.values, ["percentage", "fixed"], "credit kinds");
  const expiry = f.typedParameters.find((x) => x.name === "credit_expiry_kind");
  eq(expiry.values, ["never", "days"], "expiry kinds");
  eq(f.receiptModes, ["once"], "v2 credit once only");
  assert(f.publishInvariants.some((x) => x.includes("never reduces current payable")), "deferred not payable");
  assert(f.publishInvariants.some((x) => x.includes("final net eligible paid merchandise")), "net basis");
  assert(f.publishInvariants.some((x) => x.includes("GATE-CREDIT-REDEMPTION-RELEASE")), "credit gate");
});

test("loyalty_points v2 is platform-scoped, non-monetary, integer and once per order", () => {
  const f = contract.benefitFamilies.families.loyalty_points;
  assert(f.typedParameters.find((x) => x.name === "loyalty_version").const === 2, "loyalty_version 2");
  const mode = f.typedParameters.find((x) => x.name === "loyalty_award_mode");
  eq(mode.values, ["fixed", "per_spend_increment"], "loyalty modes");
  eq(f.receiptModes, ["once"], "loyalty once per order");
  assert(f.publishInvariants.some((x) => x.includes("Platform-shared loyalty program only")), "platform only");
  assert(f.publishInvariants.some((x) => x.includes("never money")), "non-monetary");
  assert(f.publishInvariants.some((x) => x.includes("floor(net eligible paid merchandise / increment_minor)")), "increment formula");
  assert(f.publishInvariants.some((x) => x.includes("GATE-LOYALTY-PROGRAM-FUNDING")), "loyalty gate");
});

test("tiered form is a composite receipt form, not a tenth family", () => {
  const t = contract.benefitFamilies.tieredForm;
  assert(t.family === null, "tiered family null");
  eq(t.allowedComponents, ["percentage", "fixed", "gift"], "tier components");
});

test("economic bundle composition fixes fixed all-of first and gates choose-N", () => {
  const b = contract.economicBundleComposition;
  assert(b.ownerModule === "Catalog", "owner Catalog");
  assert(b.promotionRedefinitionForbidden === true, "no Promotion redefinition");
  assert(b.modes.fixed_all_of.status === "ACTIVE_FIRST", "fixed all-of first");
  assert(b.modes.choose_n.status === "BLOCKED", "choose-n blocked");
  assert(b.modes.choose_n.gateId === "GATE-CHOOSE-N", "choose-n gate id");
  assert(b.modes.choose_n.publishAllowed === false, "choose-n publish forbidden");
  assert(b.modes.choose_n.reason.length > 40, "exact choose-n reason");
  assert(b.firstDeliveryScope.composition === "fixed_all_of", "first delivery fixed");
  assert(b.firstDeliveryScope.nesting.includes("no nested"), "no nesting");
  assert(b.requiredOwnerContracts.length >= 5, "owner contracts listed");
  assert(b.sourceBlocker.includes("GATE-BUNDLE-CATALOG-CONTRACT"), "bundle contract blocker");
});

test("tiers freeze quantity/spend, final/cumulative active and marginal as explicit gap", () => {
  const t = contract.tiers;
  eq(t.basis, ["quantity", "spend"], "basis");
  assert(t.modes.final.status === "APPROVED_ACTIVE", "final active");
  assert(t.modes.cumulative.status === "APPROVED_ACTIVE", "cumulative active");
  assert(t.modes.marginal.status === "GAP_BLOCKED", "marginal gap");
  assert(t.modes.marginal.gateId === "GATE-MARGINAL-TIER", "marginal gate");
  assert(t.modes.marginal.exposedForNewAuthoring === false, "marginal not exposed");
  assert(t.range.inclusive === true && t.range.bothBoundsExplicit === true, "inclusive explicit bounds");
  assert(t.range.overlapAllowed === false && t.range.unboundedRangeAllowed === false, "overlap/unbounded forbidden");
  assert(t.quantityPrecision.storedOnBenefit === "campaign_benefits.quantity_precision", "precision stored");
  assert(t.quantityPrecision.unknownFailsClosed === true, "unknown precision fails closed");
  assert(t.components.percentage.maxPerTier === 1 && t.components.fixed.maxPerTier === 1, "max one pct/fixed per tier");
  assert(t.components.gifts.multiplePerTier === true, "multiple gifts per tier");
  assert(t.calculation.cumulative.includes("covered portion"), "cumulative covered portion");
  assert(t.legacyCompatibility.explicitRepairRequired === true, "legacy repair");
});

test("funding freezes modes, exact shares, parties, inheritance and reference Offer authority", () => {
  const f = contract.funding;
  eq(f.modes, ["platform", "seller", "partner", "shared"], "funding modes");
  assert(f.shares.unit === "basis_points", "bps");
  assert(f.shares.range === "0..10000", "bps range");
  assert(f.shares.noNormalization === true && f.shares.noClamping === true, "no normalization/clamping");
  assert(f.shares.sharedMode.includes("at least two positive shares"), "shared positive parties");
  assert(f.shares.sharedMode.includes("exact sum 10000"), "exact total");
  assert(f.parties.partner.registry.includes("Party"), "partner registry in Party");
  assert(f.parties.partner.perCampaignAgreement === false, "no per-campaign agreement");
  assert(f.parties.partner.duplicateIdentityForbidden === true, "duplicate identity forbidden");
  eq(f.inheritance.resolutionOrder, ["explicit_supported_tier_or_component_funding", "benefit_override", "campaign_default"], "inheritance order");
  const r = f.giftReferenceOffer;
  assert(r.rule.includes("effective positive funding share"), "positive share reference Offer authority");
  assert(r.rule.includes("otherwise the authorized supplier"), "supplier else reference Offer authority");
  assert(r.binding.includes("valid authorized reference Offer"), "gift row binds valid reference Offer");
  assert(r.binding.includes("invalid or unauthorized reference Offers cannot attach"), "invalid Offer fails closed");
  assert(r.commitmentFinalization.includes("draft→confirmed"), "commitment at draft to confirmed");
  assert(r.commitmentFinalization.includes("customer charge 0"), "customer pays zero");
  assert(r.commitmentFinalization.includes("largest-remainder"), "partner shares allocation");
  assert(r.commitmentFinalization.includes("immutable insert-only"), "commitment immutability");
  assert(r.unknownOrAmbiguous.includes("fail closed"), "unknown fail closed");
  assert(r.staleInvalidation.includes("never alter prior recorded commitments"), "price change does not alter prior commitment");
  assert(f.costBasis.gift.includes("reference Offer current base price"), "gift cost basis from reference Offer");
  assert(f.sellerAttribution.mixedSeller.includes("actual selling party"), "mixed seller attribution");
  assert(f.sellerAttribution.mixedSeller.includes("reconciles exactly"), "reconciliation");
});

test("limits single source freezes budget, four general limits, benefit/tier/funder caps", () => {
  const l = contract.limits;
  assert(l.version === 2, "limits version 2");
  for (const s of l.singleSource) assert(typeof s === "string" && s.length > 0, "singleSource item");
  eq(l.budget.modes, ["limited", "unlimited"], "budget modes");
  assert(l.budget.limitedCapMinor.includes("0 is explicit zero capacity"), "zero capacity");
  assert(l.budget.unlimitedCapMinor === null, "unlimited null");
  eq(l.general.perCustomerPeriod.values, ["campaign", "day", "week", "month"], "period values");
  assert(l.general.perCustomerPeriod.default === "campaign", "default period");
  assert(l.general.maxMonetaryPerOrderMinor.includes.includes("shipping discounts"), "money cap includes shipping");
  assert(l.general.maxMonetaryPerOrderMinor.excludes.includes("loyalty points"), "money cap excludes points");
  assert(l.benefitCaps.requiredFor.includes("every benefit"), "cap every benefit");
  eq(l.benefitCaps.units, ["money", "count", "points"], "cap units");
  assert(l.tierCaps.aggregateMoneyPerTier.includes("multiple monetary outcomes"), "tier aggregate rule");
  assert(l.tierCaps.mixedUnitsNeverSummed === true, "mixed units never summed");
  assert(l.funderLimits.keyForms.includes("seller:* (default per seller)"), "seller default key");
  assert(l.funderLimits.sellerDefault.includes("independently to each affected seller"), "independent seller cap");
  assert(l.exhaustionBehavior.partialAward === false, "no partial award");
  assert(l.exhaustionBehavior.divisibleMonetary.includes("no share redistribution"), "no redistribution");
});

test("coupon freeze persists normalized code and blocks unresolved policy gates", () => {
  const c = contract.coupon;
  eq(c.surface.claim_policy.values, ["auto", "code"], "claim policy values");
  const code = c.surface.coupon_code;
  assert(code.maxLength === 64, "code max length");
  includesAll(JSON.stringify(code.normalization).toLowerCase(), ["trim", "whitespace", "uppercase"], "normalization");
  assert(code.requiredWhen === "claim_policy=code", "code required when code policy");
  eq(c.ownerGates, ["GATE-COUPON-CODE-POLICY", "GATE-COUPON-ORDERING-EXCLUSIVITY"], "coupon gates");
  assert(c.publishRule.includes("blocked"), "coupon publish blocked");
});

test("lifecycle freezes immutable revisions, confirmation vs publication vs activation", () => {
  const l = contract.lifecycle;
  eq(l.revisionStates, LIFECYCLE_STATES, "revision states");
  eq(Object.keys(l.transitions).sort(), [...LIFECYCLE_STATES].sort(), "transition keys");
  for (const [from, tos] of Object.entries(l.transitions)) {
    for (const to of tos) assert(LIFECYCLE_STATES.includes(to), `${from} -> ${to}`);
  }
  eq(l.transitions.draft, ["confirmed", "withdrawn"], "draft transitions");
  eq(l.transitions.confirmed, ["published", "superseded", "withdrawn"], "confirmed transitions");
  eq(l.transitions["published"], ["active", "expired", "withdrawn", "superseded"], "published transitions");
  eq(l.transitions.active, ["expired", "withdrawn", "superseded"], "active transitions");
  for (const terminal of ["expired", "withdrawn", "superseded"]) eq(l.transitions[terminal], [], `${terminal} terminal`);
  assert(l.immutability.nonDraft.includes("immutable"), "non-draft immutable");
  assert(l.immutability.delete.includes("Only draft"), "only draft deletable");
  assert(l.immutability.fingerprint.includes("SHA-256"), "fingerprint SHA-256");
  assert(l.immutability.appendOnlyTransitions === true, "append-only transitions");
  assert(l.confirmationVsActivation.confirmation.includes("confirmation is not activation"), "confirmation not activation");
  assert(l.confirmationVsActivation.activation.includes("zero accepted relevant sellers blocks activation"), "zero accepted blocks");
  assert(l.confirmationVsActivation.activation.includes("standalone store has no marketplace participation requests"), "standalone no requests");
  assert(l.publishValidation.length >= 9, "publish validation count");
  assert(l.publishValidation.some((x) => x.includes("zero accepted eligible sellers blocks activation")), "publish zero accepted");
  assert(l.executionGate.includes("schema-1"), "schema-1 guard retained");
});

test("owner gates are all BLOCKED with exact reasons and cover required decisions", () => {
  const gates = contract.ownerGates;
  assert(Array.isArray(gates) && gates.length >= 16, "gate count");
  const ids = new Set();
  for (const g of gates) {
    assert(g.id && !ids.has(g.id), `duplicate/empty gate id ${g.id}`);
    ids.add(g.id);
    assert(g.status === "BLOCKED", `${g.id} must be BLOCKED`);
    assert(typeof g.reason === "string" && g.reason.length >= 40, `${g.id} exact reason too short`);
    assert(typeof g.source === "string" && g.source.length > 0, `${g.id} source`);
    assert(typeof g.effect === "string" && g.effect.length > 0, `${g.id} effect`);
    assert(["owner_policy", "owner_module_contract", "owner_policy_and_contract"].includes(g.category), `${g.id} category`);
  }
  for (const id of EXPECTED_GATES) assert(ids.has(id), `missing gate ${id}`);
  for (const ref of collectGateRefs(contract)) assert(ids.has(ref), `referenced gate ${ref} not found in ownerGates`);
});

test("persistence metadata names one additive migration and honest DB application status", () => {
  const p = contract.persistence;
  assert(/^\d{14}_[A-Za-z0-9]+$/.test(p.migrationId), "migration id format");
  assert(p.migrationId === "20261221010000_PromotionS11ContractFreeze", "frozen migration id");
  assert(p.schema === "promotion", "schema");
  assert(p.additiveOnly === true, "additive only");
  eq(p.existingTablesAltered, [], "no existing tables altered");
  eq(p.tables, PERSISTENCE_TABLES, "table list");
  assert(new Set(p.tables).size === p.tables.length, "unique tables");
  assert(p.functions.length === 3, "three guard functions");
  assert(p.triggers.length >= 2, "lifecycle triggers");
  assert(p.childGuardTables.length === p.tables.length - 2, "child guard tables match non-revision/transition tables");
  for (const t of p.childGuardTables) assert(p.tables.includes(t), `child guard table ${t} in tables`);
  assert(p.applicationToDevDb.status === "BLOCKED_NOT_APPLIED", "DB application status");
  assert(p.applicationToDevDb.exactReason.length >= 80, "exact blocked reason");
  assert(p.applicationToDevDb.exactReason.includes("Lease L00030"), "lease reason");
  assert(p.applicationToDevDb.exactReason.includes("tooba_alpha"), "dev target reason");
  assert(p.followUpMigrations.includes("20261223043000_PromotionGiftReferenceOfferCommitment"), "reference Offer commitment migration listed");
  assert(p.followUpMigrations.includes("20261223043349_PromotionGiftCommitmentIndexes"), "reference Offer commitment index migration listed");
  assert(p.expectedProviderPath.startsWith("src/backend/Modules/Promotion/"), "provider path");
  assert(fs.existsSync(path.join(HERE, p.referenceSqlFile)), "reference SQL exists");
});

test("SQL header, UP section and table creation are additive-only", () => {
  assert(downIndex > 0, "DOWN marker present");
  assert(up.includes(`-- Migration: ${contract.persistence.migrationId}`), "SQL migration header matches id");
  let created = 0;
  for (const table of PERSISTENCE_TABLES) {
    const re = new RegExp(`CREATE TABLE promotion\\.${table} \\(`);
    assert(re.test(up), `missing CREATE TABLE promotion.${table}`);
    created += 1;
  }
  const allCreates = [...up.matchAll(/CREATE TABLE promotion\.([a-z0-9_]+) \(/g)].map((m) => m[1]);
  eq(new Set(allCreates).size, created, "no extra tables created");
  assert(allCreates.length === PERSISTENCE_TABLES.length, "exact create table count");
  assert(!/\bALTER TABLE\b/i.test(up), "UP must not ALTER existing tables");
  assert(!/\bDROP\b/i.test(up), "UP must not DROP");
  assert(!/\bDELETE\s+FROM\b/i.test(up), "UP must not delete rows");
  assert(!/\bINSERT\s+INTO\b/i.test(up), "UP must not backfill rows");
  assert(!/\bTRUNCATE\b/i.test(up), "UP must not truncate");
  assert(!/\bUPDATE\s+promotion\./i.test(up), "UP must not update rows");
  assert(!/\bCREATE\s+(?:UNIQUE\s+)?INDEX\b[^;]*\bON\s+promotion\.(commercial_campaigns|promotions|campaign_participation_requests)\b/i.test(up), "no index on existing tables");
});

test("SQL DOWN reverses only the new objects", () => {
  const droppedTables = [...down.matchAll(/DROP TABLE IF EXISTS promotion\.([a-z0-9_]+);/g)].map((m) => m[1]);
  eq([...droppedTables].sort(), [...PERSISTENCE_TABLES].sort(), "down table drops");
  for (const fn of contract.persistence.functions) {
    assert(down.includes(`DROP FUNCTION IF EXISTS promotion.${fn}();`), `down drops ${fn}`);
  }
  assert(!/\bALTER TABLE\b/i.test(down), "down must not alter existing tables");
  const existing = ["commercial_campaigns", "promotions", "campaign_participation_requests", "promotion_conditions"];
  for (const t of existing) assert(!new RegExp(`DROP TABLE IF EXISTS promotion\\.${t};`).test(down), `down must not drop existing ${t}`);
});

test("SQL defines all guard functions, triggers and immutability rules", () => {
  for (const fn of contract.persistence.functions) {
    assert(up.includes(`CREATE OR REPLACE FUNCTION promotion.${fn}()`), `missing function ${fn}`);
  }
  assert(up.includes("trg_campaign_contract_revisions_guard"), "revision trigger");
  assert(up.includes("trg_campaign_contract_transitions_append_only"), "transition trigger");
  for (const table of contract.persistence.childGuardTables) {
    const trigger = `trg_contract_guard_${table}`;
    assert(up.includes(`CREATE TRIGGER ${trigger}`), `missing child trigger ${trigger}`);
    assert(new RegExp(`CREATE TRIGGER ${trigger}[\\s\\S]*?ON promotion\\.${table}`).test(up), `child trigger target ${table}`);
  }
  includesAll(up, ["immutable after draft", "material terms are immutable after draft", "append-only", "lifecycle transition"], "SQL guard semantics");
  includesAll(up, ["OLD.lifecycle = 'draft' AND NEW.lifecycle IN ('confirmed','withdrawn')", "OLD.lifecycle = 'confirmed' AND NEW.lifecycle IN ('published','superseded','withdrawn')", "OLD.lifecycle = 'active' AND NEW.lifecycle IN ('expired','withdrawn','superseded')"], "SQL transition matrix");
});

test("SQL typed columns and checks cover frozen contract enums and ranges", () => {
  includesAll(up, APPROVED_FAMILIES, "nine families in SQL");
  includesAll(up, LIFECYCLE_STATES, "lifecycle states in SQL");
  includesAll(up, ["'platform','seller','partner','shared'"], "funding modes in SQL");
  includesAll(up, ["'auto','code'"], "claim policy values in SQL");
  includesAll(up, ["'final','cumulative'"], "tier modes in SQL");
  includesAll(up, ["'fixed_all_of','choose_n'"], "bundle composition modes in SQL");
  includesAll(up, ["'offer','bundle'"], "gift row kinds in SQL");
  includesAll(up, ["tier_mode", "quantity_precision", "percentage_bps", "fixed_mode", "choose_n_count", "bundle_revision", "shipping_discount_kind", "shipping_method_scope", "credit_expiry_kind", "loyalty_award_mode", "share_bps", "claim_policy", "coupon_code", "cap_amount", "authority"], "key typed SQL columns");
  assert(up.includes("share_bps BETWEEN 0 AND 10000"), "share bps range");
  assert(up.includes("quantity_precision BETWEEN 0 AND 9"), "quantity precision range");
  assert(up.includes("budget_cap_minor >= 0"), "budget cap range");
  assert(up.includes("cap_amount >= 0"), "cap amount range");
  assert(up.includes("claim_policy = 'code'"), "coupon code conditional");
  assert(up.includes("bundle_composition_mode = 'choose_n'"), "choose-n parameter check");
  assert(up.includes("lifecycle = 'draft'"), "single draft revision index");
});

test("every CREATE TABLE block has balanced parentheses and terminates with a semicolon", () => {
  const starts = [...up.matchAll(/CREATE TABLE promotion\.[a-z0-9_]+ \(/g)];
  assert(starts.length === PERSISTENCE_TABLES.length, "create table starts");
  for (const m of starts) {
    const start = m.index;
    const end = up.indexOf(";", start);
    assert(end > start, "statement end");
    const block = up.slice(start, end);
    let depth = 0;
    let inSingle = false;
    for (let i = 0; i < block.length; i++) {
      const ch = block[i];
      if (ch === "'") {
        if (inSingle && block[i + 1] === "'") { i++; continue; }
        inSingle = !inSingle;
        continue;
      }
      if (inSingle) continue;
      if (ch === "(") depth++;
      else if (ch === ")") depth--;
      assert(depth >= 0, `negative paren depth in ${block.slice(0, 60)}`);
    }
    eq(depth, 0, `balanced parens for ${m[0].slice(0, 60)}`);
  }
});

test("migration id is new and later than every existing Promotion migration", () => {
  const migrationsDir = path.join(REPO_ROOT, "src", "backend", "Modules", "Promotion", "Tooba.Promotion.Infrastructure", "Persistence", "Migrations");
  assert(fs.existsSync(migrationsDir), "migrations dir exists");
  const authorizedPostFreeze = [
    "20261222030000_PromotionParticipationExclusion.cs",
    "20261223043000_PromotionGiftReferenceOfferCommitment.cs",
    "20261223043349_PromotionGiftCommitmentIndexes.cs",
  ];
  const files = fs.readdirSync(migrationsDir).filter((n) => n.endsWith(".cs") && !n.endsWith(".Designer.cs"));
  const ids = files.map((n) => (n.match(/^(\d{14})_/) || [])[1]).filter(Boolean).sort();
  assert(ids.length > 0, "existing migration ids found");
  assert(new Set(ids).size === ids.length, "migration ids must be unique");
  const ours = contract.persistence.migrationId.slice(0, 14);
  assert(!ids.includes(ours), "migration id must be unique");
  const freezeFiles = files.filter((n) => n.includes("PromotionS11ContractFreeze"));
  assert(freezeFiles.length === 1, `exactly one S11 contract freeze migration must exist, found ${freezeFiles.length}`);
  const freezeId = (freezeFiles[0].match(/^(\d{14})_/) || [])[1];
  assert(freezeId && freezeId <= ours, `freeze migration ${freezeId} must not be later than contract id ${ours}`);
  const postFreeze = files.filter((n) => (n.match(/^(\d{14})_/) || [])[1] > ours);
  assert(postFreeze.every((n) => authorizedPostFreeze.includes(n)), `unexpected migration later than contract freeze: ${postFreeze.join(", ")}`);
  const maxPreFreeze = ids.filter((id) => id <= ours).at(-1);
  assert(ours > maxPreFreeze, `migration id ${ours} must be later than existing ${maxPreFreeze}`);
  assert(!fs.existsSync(path.join(REPO_ROOT, contract.persistence.expectedProviderPath)), "provider migration file must not already exist; it belongs to the Worker B lane");
});

test("no contract artifact claims unapproved execution or unapplied DB migration as done", () => {
  const p = contract.persistence;
  assert(p.applicationToDevDb.status === "BLOCKED_NOT_APPLIED", "must not claim migration applied");
  assert(p.applicationToDevDb.exactReason.includes("outside lease"), "lease scope reason");
  assert(contract.lifecycle.executionGate.includes("no production economic execution"), "no production execution claim");
  assert(contract.lifecycle.publishValidation.some((x) => x.includes("blocked owner/owner-contract gates")), "blocked gates in publish validation");
  assert(contract.verification.noDbMutation === true && contract.verification.noFullSuite === true, "focused offline check only");
});

let passed = 0;
let failed = 0;
for (let i = 0; i < tests.length; i++) {
  const t = tests[i];
  try {
    t.fn();
    passed += 1;
    console.log(`ok ${i + 1} - ${t.name}`);
  } catch (err) {
    failed += 1;
    console.log(`not ok ${i + 1} - ${t.name}`);
    console.log(`  ${String(err && err.message ? err.message : err).replace(/\n/g, "\n  ")}`);
  }
}
console.log(`# pass ${passed}`);
console.log(`# fail ${failed}`);
console.log("# skipped 0");
process.exit(failed ? 1 : 0);
