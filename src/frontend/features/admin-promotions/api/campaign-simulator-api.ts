import { CampaignCustomerApiError, campaignCustomerTreePath, type CampaignCustomerOwner } from "./campaign-customer-selection-api.ts";
import type { CampaignContractSnapshot } from "./campaign-contract-api.ts";

export type SimulatorGiftSelection = { campaignId: string; revisionId: string; termsFingerprint: string; benefitId: string; rowId: string; effectiveCommitmentId: string; compositionFingerprint?: string | null };
export type SimulatorCartInput = { cartId: string; expectedCartVersion: number; shippingSelectionRevision: number | null; payment: { currency: string; methodId: string } | null; protectedCouponReference: string | null; giftSelections: SimulatorGiftSelection[] };
export type SimulatorScenarioInput = { scenarioId: string; evaluatedAt: string };
export type SimulatorMode = "actual-cart" | "hypothetical";
type SimulatorInput = { mode: "actual-cart"; cart: SimulatorCartInput } | { mode: "hypothetical"; scenario: SimulatorScenarioInput };
type Award = { benefitId: string; discountMinor: string };
type Line = { lineId: string; sellerId: string; referenceOfferId: string | null; bundleId: string | null; bundleRevision: number | null; quantity: number; quantityPrecision: number; originalMinor: string; remainingMinor: string; awards: Award[] };
type Shipping = { groupId: string; sellerId: string; paidLineIds: string[]; originalMinor: string; remainingMinor: string; awards: Award[] };
type Gift = { benefitId: string; rowId: string; referenceOfferId: string; bundleId?: string | null; bundleRevision?: number | null; quantity: number; quantityPrecision: number };
type Deferred = { benefitId: string; creditMinor: string | null; loyaltyPoints: string | null };
type Choice = { cartId: string; cartVersion: number; currency: string; options: { selection: SimulatorGiftSelection; rowKind: string; offerId?: string | null; bundleId?: string | null; bundleRevision?: number | null }[] };
export type SimulatorEconomics = { currency: string; currencyScale: number; merchandiseOriginalMinor: string; merchandiseNetMinor: string; shippingOriginalMinor: string; shippingNetMinor: string; lines: Line[]; shippingGroups: Shipping[]; gifts: Gift[]; deferredAwards: Deferred[] };
export type SimulatorStatus = "evaluated" | "not-selected" | "no-eligible" | "choice-required" | "incomplete-facts" | "policy-blocked" | "resource-limit" | "reprice-required" | "scenario-unavailable";
export type SimulatorShadow = { status: "compared" | "not-comparable"; reason: string; differences: number; fundingParityProved: false };
export type SimulatorResult = { mode: SimulatorMode; status: SimulatorStatus; campaignId: string; revisionId: string; campaignRevision: number; termsFingerprint: string; economics?: SimulatorEconomics | null; giftChoices?: Choice[] | null; shadow?: SimulatorShadow | null; scenarioId?: string | null; scenarioEvaluatedAt?: string | null; referenceNames?: Record<string, string> };

const statuses: readonly SimulatorStatus[] = ["evaluated", "not-selected", "no-eligible", "choice-required", "incomplete-facts", "policy-blocked", "resource-limit", "reprice-required", "scenario-unavailable"];
const guid = (v: unknown): v is string => typeof v === "string" && /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(v) && v !== "00000000-0000-0000-0000-000000000000";
const hash = (v: unknown): v is string => typeof v === "string" && /^[0-9a-f]{64}$/.test(v);
const positive = (v: unknown): v is number => typeof v === "number" && Number.isSafeInteger(v) && v > 0;
const currency = (v: unknown): v is string => typeof v === "string" && /^[A-Z]{3}$/.test(v);
const minor = (v: unknown): v is string => typeof v === "string" && /^(0|[1-9][0-9]{0,18})$/.test(v);
const quantity = (v: unknown): v is number => typeof v === "number" && Number.isFinite(v) && v > 0;
const precision = (v: unknown): v is number => typeof v === "number" && Number.isInteger(v) && v >= 0 && v <= 6;
const invalid = (): never => { throw new CampaignCustomerApiError(0, "admin.invalid-response"); };
const record = (v: unknown): Record<string, unknown> => v && typeof v === "object" && !Array.isArray(v) ? v as Record<string, unknown> : invalid();
const rows = (v: unknown): unknown[] => Array.isArray(v) ? v : invalid();

function selection(v: unknown, snapshot: CampaignContractSnapshot): SimulatorGiftSelection {
  const s = record(v);
  if (s.campaignId !== snapshot.campaignId || s.revisionId !== snapshot.revisionId || s.termsFingerprint !== snapshot.termsFingerprint
      || !guid(s.benefitId) || !guid(s.rowId) || !guid(s.effectiveCommitmentId)
      || (s.compositionFingerprint != null && !hash(s.compositionFingerprint))) return invalid();
  return s as SimulatorGiftSelection;
}
function awards(v: unknown) {
  rows(v).forEach(x => { const a = record(x); if (!guid(a.benefitId) || !minor(a.discountMinor)) invalid(); });
}
function economics(v: unknown, snapshot: CampaignContractSnapshot): SimulatorEconomics {
  const e = record(v);
  if (!currency(e.currency) || e.currency !== snapshot.currency || !precision(e.currencyScale) || e.currencyScale > 4
      || !minor(e.merchandiseOriginalMinor) || !minor(e.merchandiseNetMinor) || !minor(e.shippingOriginalMinor) || !minor(e.shippingNetMinor)) return invalid();
  for (const row of rows(e.lines)) {
    const l = record(row);
    if (!guid(l.lineId) || !guid(l.sellerId) || !quantity(l.quantity) || !precision(l.quantityPrecision) || !minor(l.originalMinor) || !minor(l.remainingMinor)
        || !(guid(l.referenceOfferId) && l.bundleId == null && l.bundleRevision == null
          || l.referenceOfferId == null && guid(l.bundleId) && positive(l.bundleRevision))) return invalid();
    awards(l.awards);
  }
  for (const row of rows(e.shippingGroups)) {
    const g = record(row);
    if (!guid(g.groupId) || !guid(g.sellerId) || !minor(g.originalMinor) || !minor(g.remainingMinor) || !rows(g.paidLineIds).every(guid)) return invalid();
    awards(g.awards);
  }
  for (const row of rows(e.gifts)) {
    const g = record(row);
    if ("selection" in g || "effectiveCommitmentId" in g || !guid(g.benefitId) || !guid(g.rowId) || !guid(g.referenceOfferId) || !quantity(g.quantity) || !precision(g.quantityPrecision)
        || !(g.bundleId == null && g.bundleRevision == null || guid(g.bundleId) && positive(g.bundleRevision))) return invalid();
  }
  for (const row of rows(e.deferredAwards)) {
    const d = record(row);
    if (!guid(d.benefitId) || (d.creditMinor == null) === (d.loyaltyPoints == null)
        || d.creditMinor != null && !minor(d.creditMinor) || d.loyaltyPoints != null && !minor(d.loyaltyPoints)) return invalid();
  }
  return e as SimulatorEconomics;
}

export function validSimulatorCart(input: SimulatorCartInput): boolean {
  return guid(input.cartId) && positive(input.expectedCartVersion) && input.expectedCartVersion <= 2147483647
    && (input.shippingSelectionRevision === null || positive(input.shippingSelectionRevision))
    && (input.payment === null || currency(input.payment.currency) && guid(input.payment.methodId))
    && (input.protectedCouponReference === null || guid(input.protectedCouponReference));
}

// The owner scenario time is an explicit UTC instant; preserve its microseconds instead
// of rounding it to JavaScript Date precision (which would select another owner capture).
export function canonicalScenarioTime(value: unknown): string | null {
  if (typeof value !== "string") return null;
  const match = /^(\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2})(?:\.(\d{1,7}))?(?:Z|\+00:00)$/.exec(value);
  if (!match || match[2]?.length === 7 && match[2][6] !== "0") return null;
  const base = match[1]!;
  const date = new Date(base + "Z");
  if (!Number.isFinite(date.getTime()) || date.getUTCFullYear() <= 0 || date.toISOString().slice(0, 19) !== base) return null;
  const fraction = (match[2] ?? "").slice(0, 6).padEnd(6, "0");
  return base + "." + fraction + "Z";
}
export function validSimulatorScenario(input: SimulatorScenarioInput): boolean {
  return guid(input.scenarioId) && canonicalScenarioTime(input.evaluatedAt) !== null;
}
// Authoritative lifecycle comes from the exact opened contract, not the
// presentation status (which intentionally combines several lifecycle states).
export function canSimulateActualCampaign(snapshot: CampaignContractSnapshot): boolean {
  return snapshot.lifecycle === "published" || snapshot.lifecycle === "active";
}
export function simulateCampaignCart(owner: CampaignCustomerOwner, request: (path: string, init: RequestInit) => Promise<Response>,
  snapshot: CampaignContractSnapshot, cart: SimulatorCartInput): Promise<SimulatorResult> {
  return simulateCampaign(owner, request, snapshot, { mode: "actual-cart", cart });
}
export function simulateCampaignScenario(owner: CampaignCustomerOwner, request: (path: string, init: RequestInit) => Promise<Response>,
  snapshot: CampaignContractSnapshot, scenario: SimulatorScenarioInput): Promise<SimulatorResult> {
  return simulateCampaign(owner, request, snapshot, { mode: "hypothetical", scenario });
}
async function simulateCampaign(owner: CampaignCustomerOwner, request: (path: string, init: RequestInit) => Promise<Response>,
  snapshot: CampaignContractSnapshot, input: SimulatorInput): Promise<SimulatorResult> {
  if (owner.kind === "seller" || !guid(snapshot.campaignId) || !guid(snapshot.revisionId) || !hash(snapshot.termsFingerprint)
      || !positive(snapshot.campaignRevision)) throw new RangeError("invalid-simulator-input");
  if (input.mode === "actual-cart") {
    if (!canSimulateActualCampaign(snapshot) || !validSimulatorCart(input.cart)) throw new RangeError("invalid-simulator-input");
    for (const choice of input.cart.giftSelections) selection(choice, snapshot);
  } else if (!validSimulatorScenario(input.scenario)) throw new RangeError("invalid-simulator-input");
  const path = campaignCustomerTreePath({ campaignId: snapshot.campaignId, owner }).replace(/\/customer-targeting$/, "/simulate");
  let response: Response;
  try {
    response = await request(path, { method: "POST", headers: { Accept: "application/json", "Content-Type": "application/json" },
      body: JSON.stringify({ revisionId: snapshot.revisionId, campaignRevision: snapshot.campaignRevision,
        termsFingerprint: snapshot.termsFingerprint, ...input }) });
  } catch { throw new CampaignCustomerApiError(0, "host-unreachable"); }
  if (!response.ok) throw new CampaignCustomerApiError(response.status, "admin.http." + response.status);
  const data = record(await response.json().catch(() => null));
  if (data.mode !== input.mode || data.campaignId !== snapshot.campaignId || data.revisionId !== snapshot.revisionId
      || data.campaignRevision !== snapshot.campaignRevision || data.termsFingerprint !== snapshot.termsFingerprint
      || !statuses.includes(data.status as SimulatorStatus) || "identity" in data || "proposalId" in data) return invalid();
  if (input.mode === "hypothetical") {
    if (data.scenarioId !== input.scenario.scenarioId.toLowerCase()
        || canonicalScenarioTime(data.scenarioEvaluatedAt) !== canonicalScenarioTime(input.scenario.evaluatedAt)
        || data.shadow != null || data.giftChoices != null || data.status === "choice-required" || data.status === "not-selected") return invalid();
  } else if (data.scenarioId != null || data.scenarioEvaluatedAt != null) return invalid();
  if (data.status === "evaluated") {
    economics(data.economics, snapshot);
    if (input.mode === "actual-cart") {
    const shadow = record(data.shadow);
    if (shadow.fundingParityProved !== false || typeof shadow.differences !== "number" || !Number.isInteger(shadow.differences)
        || shadow.differences < 0 || shadow.differences > 31
        || !(shadow.status === "compared" && shadow.reason === "None"
          || shadow.status === "not-comparable" && shadow.differences === 0
            && ["MissingVerifiedFacts", "BaselineMismatch", "InvalidCapture", "ResourceLimit"].includes(String(shadow.reason)))) return invalid();
    }
  } else if (data.economics != null || data.shadow != null) return invalid();
  if (data.status === "choice-required") {
    if (input.mode !== "actual-cart" || !rows(data.giftChoices).length) return invalid();
    const cart = input.cart;
    for (const row of rows(data.giftChoices)) {
      const c = record(row);
      if (c.cartId !== cart.cartId.toLowerCase() || c.cartVersion !== cart.expectedCartVersion || c.currency !== snapshot.currency
          || rows(c.options).length < 1 || rows(c.options).length > 20) return invalid();
      for (const option of rows(c.options)) {
        const o = record(option); selection(o.selection, snapshot);
        if (!(o.rowKind === "offer" && guid(o.offerId) && o.bundleId == null && o.bundleRevision == null
            || o.rowKind === "bundle" && o.offerId == null && guid(o.bundleId) && positive(o.bundleRevision))) return invalid();
      }
    }
  } else if (data.giftChoices != null) return invalid();
  return data as SimulatorResult;
}
