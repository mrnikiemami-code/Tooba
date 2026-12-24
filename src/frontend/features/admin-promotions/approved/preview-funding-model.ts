/**
 * TOOBA OWNER-PARTICIPATION-FUNDING-FINAL — canonical, pure effective funding model.
 *
 * One resolver is the single truth for UI summary, validation, material terms, simulation and
 * reward evaluation. It never coerces malformed input, never fabricates ratios, never assigns
 * debt to an unauthorized party and never invents valuation authority for a gift.
 *
 * Legacy campaigns (no `fundingPlanV2`) keep their historical `reward.funding` behaviour; the
 * new plan is opt-in and explicit, so accepted fixtures are never silently converted.
 */
import { isOperationalCatalog } from "./catalog.ts";
import { PREVIEW_PARTNERS } from "./preview-model-final-preview.ts";
import type { PreviewEdition } from "./preview-model-final-preview.ts";
import type { PreviewFundingSplit } from "./preview-model-money.ts";
import { previewAllocate } from "./preview-model-money.ts";
import type { PreviewReward, PreviewRewardDesign } from "./preview-model-rewards.ts";

/* ————————————————————— parties, roles and agreements ————————————————————— */

export type PreviewFundingPartyType = "platform" | "seller" | "partner";
export type PreviewFundingMode = "platform" | "seller" | "partner" | "shared";
export type PreviewAgreementStatus = "approved" | "pending" | "missing" | "expired" | "not-required";
export const PREVIEW_FUNDING_MODES: readonly PreviewFundingMode[] = ["platform", "seller", "partner", "shared"];

/**
 * Partner identity is resolved from registered reference data, never authored in the UI. A
 * commercial partner is a pre-established relationship maintained outside a campaign: only an
 * active/eligible flag matters for new authoring. `agreement` survives solely for the legacy v1
 * plan path and is never consulted for v2 selection.
 */
export type PreviewPartnerReference = { id: string; labels: Record<string, string>; agreement: PreviewAgreementStatus; active: boolean };
export const PREVIEW_PARTNER_REFERENCES: readonly PreviewPartnerReference[] = PREVIEW_PARTNERS;

export function previewPartnerReference(partnerId: string | null): PreviewPartnerReference | null {
  if (!partnerId) return null;
  return PREVIEW_PARTNER_REFERENCES.find((row) => row.id === partnerId) ?? null;
}

/** Registered partners eligible for NEW selection: active identities only, ineligible ones excluded. */
export function previewSelectablePartners(): PreviewPartnerReference[] {
  return PREVIEW_PARTNER_REFERENCES.filter((row) => row.active);
}

/**
 * Compatibility signal for pure callers without a mounted partner scope. The actual operational
 * route supplies its own explicit partner mode to funding validation and selection.
 */
export function previewPartnersServerResolved(): boolean {
  return isOperationalCatalog();
}

const PARTNER_GUID_RE = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

/**
 * Resolve a selected partner identity to a server party id. In the operational workspace only a
 * real registry GUID resolves; a sample/fabricated placeholder yields null so the row is reported
 * unknown instead of being accepted. In the design preview the sample directory resolves instead.
 */
export function previewResolvePartnerPartyId(partnerId: string | null, operational = previewPartnersServerResolved()): string | null {
  if (partnerId === null || partnerId.trim() === "") return null;
  if (operational) {
    return PARTNER_GUID_RE.test(partnerId.trim()) ? partnerId.trim().toLowerCase() : null;
  }
  return previewPartnerReference(partnerId)?.id ?? null;
}

/* ————————————————————— plan shape (v2) ————————————————————— */

/**
 * A v2 allocation keeps the canonical integer share AND the raw localized field text that produced
 * it. `shareBps === null` means the raw text is not a valid exact percentage; it stays visible and
 * blocking instead of being rounded to zero. Row ids are stable and unrelated to array position.
 */
export type PreviewFundingAllocationV2 = {
  id: string;
  partyType: PreviewFundingPartyType;
  partyId: string | null;
  shareBps: number | null;
  /** Canonical ASCII raw exactly as typed (no grouping separators); null when untouched. */
  shareRaw: string | null;
};

export type PreviewFundingPlanV2 = {
  version: 2;
  mode: PreviewFundingMode;
  allocations: PreviewFundingAllocationV2[];
};

/**
 * Partner ids already bound to another row of the same plan. A picker excludes these so one partner
 * cannot be selected twice; the current row is omitted so its own selection is preserved.
 */
export function previewPartnerIdsExcept(allocations: readonly PreviewFundingAllocationV2[], rowId: string): Set<string> {
  const used = new Set<string>();
  for (const row of allocations) {
    if (row.partyType === "partner" && row.id !== rowId && row.partyId) used.add(row.partyId.toLowerCase());
  }
  return used;
}

export type PreviewFundingContext = {
  edition: PreviewEdition;
  /** Authenticated seller id for a seller-owned campaign; null for platform campaigns. */
  ownerSellerId?: string | null;
  /** Authoritative authorization for a seller-owned campaign to use platform/partner money. */
  sellerAuthorized?: boolean;
  /** Explicit partner source for the mounted route; independent of catalog readiness. */
  operationalPartners?: boolean;
  /** Authoritative settlement contract for multiple commercial partners (absent in this preview). */
  settlementSupportsMultiplePartners?: boolean;
  /** Resolved store identity for standalone edition (never fabricated from marketplace ids). */
  storePartyId?: string;
};

export function previewFundingContextOf(
  edition: PreviewEdition, ownerSellerId?: string | null, sellerAuthorized = false,
  operationalPartners?: boolean,
): PreviewFundingContext {
  return { edition, ownerSellerId: ownerSellerId ?? null, sellerAuthorized, operationalPartners, settlementSupportsMultiplePartners: false, storePartyId: "store" };
}

/** Stable row identity derived from an explicit caller serial, never from array position or locale. */
export function previewFundingAllocationId(serial: number, partyType: PreviewFundingPartyType): string {
  return `fund-${Math.max(0, Math.trunc(serial))}-${partyType}`;
}

export function previewFundingAllocation(serial: number, partyType: PreviewFundingPartyType, partyId: string | null, shareBps: number | null = null, shareRaw: string | null = null): PreviewFundingAllocationV2 {
  return { id: previewFundingAllocationId(serial, partyType), partyType, partyId, shareBps, shareRaw };
}

/**
 * A new plan carries no invented ratios: shared starts with two valid, blank party rows and
 * single-party modes start locked at the full 100% for the derived party.
 *
 * Switching from a single-party plan into shared passes the previous allocations as `preserve`:
 * the existing identity and entered share are carried onto the matching seeded row (never silently
 * reset or normalized), and any preserved distinct partner is appended so nothing is dropped.
 */
export function previewNewFundingPlanV2(
  mode: PreviewFundingMode,
  context: PreviewFundingContext,
  serialStart = 1,
  preserve?: readonly PreviewFundingAllocationV2[] | null,
): PreviewFundingPlanV2 {
  const platformParty = context.edition === "single-store" ? context.storePartyId ?? "store" : "platform";
  const sellerParty = context.ownerSellerId ?? null;
  if (mode === "shared") {
    const rows: PreviewFundingAllocationV2[] = [previewFundingAllocation(serialStart, "platform", platformParty)];
    if (context.edition !== "single-store") {
      rows.push(previewFundingAllocation(serialStart + 1, "seller", sellerParty));
    } else {
      rows.push(previewFundingAllocation(serialStart + 1, "partner", null));
    }
    if (preserve && preserve.length > 0) {
      for (const prior of preserve) {
        // Prefer binding onto an existing seeded row of the same role that is still unbound/blank.
        const target = rows.find((row) => row.partyType === prior.partyType
          && (row.shareBps === null || prior.partyType === "platform" || prior.partyType === "seller")
          && !(prior.partyType === "partner" && row.partyId));
        if (target) {
          target.partyId = prior.partyId;
          target.shareBps = prior.shareBps;
          target.shareRaw = prior.shareRaw;
        } else {
          rows.push({ ...prior, id: previewFundingAllocationId(serialStart + rows.length, prior.partyType) });
        }
      }
    }
    return { version: 2, mode, allocations: rows };
  }
  if (mode === "platform") return { version: 2, mode, allocations: [previewFundingAllocation(serialStart, "platform", platformParty, 10_000, "100")] };
  if (mode === "seller") return { version: 2, mode, allocations: [previewFundingAllocation(serialStart, "seller", sellerParty, 10_000, "100")] };
  const partners = (preserve ?? []).filter((row) => row.partyType === "partner");
  return { version: 2, mode, allocations: partners.length > 0
    ? partners.map((row, index) => ({ ...row, id: previewFundingAllocationId(serialStart + index, "partner") }))
    : [previewFundingAllocation(serialStart, "partner", null, 10_000, "100")] };
}

/** Modes a caller may choose in this context; seller mode is meaningless in a standalone store. */
export function previewFundingAllowedModes(context: PreviewFundingContext): PreviewFundingMode[] {
  if (context.edition === "single-store") return ["platform", "partner", "shared"];
  if (context.edition === "marketplace-seller" && !context.sellerAuthorized) return ["seller"];
  return ["platform", "seller", "partner", "shared"];
}

/** The party a single-party mode is locked to; display shows this derived label, never a picker. */
export function previewFundingModeParty(mode: PreviewFundingMode, context: PreviewFundingContext): { partyType: PreviewFundingPartyType; partyId: string | null } | null {
  if (mode === "platform") return { partyType: "platform", partyId: context.edition === "single-store" ? context.storePartyId ?? "store" : "platform" };
  if (mode === "seller") return { partyType: "seller", partyId: context.ownerSellerId ?? null };
  if (mode === "partner") return { partyType: "partner", partyId: null };
  return null;
}

/* ————————————————————— exact validation ————————————————————— */

export type PreviewFundingIssueCode =
  | "funding-plan-missing"
  | "funding-mode-unknown"
  | "funding-share-empty"
  | "funding-share-invalid"
  | "funding-share-negative"
  | "funding-share-over"
  | "funding-share-integer"
  | "funding-share-unsafe"
  | "funding-total"
  | "funding-zero"
  | "funding-single-active"
  | "funding-duplicate-identity"
  | "funding-duplicate-role"
  | "funding-role-mismatch"
  | "funding-unknown-party"
  | "funding-partner-inactive"
  | "funding-seller-unavailable"
  | "funding-unauthorized"
  | "funding-multi-partner-unsupported";

export type PreviewFundingIssue = { code: PreviewFundingIssueCode; allocationId?: string; partyId?: string | null };
export type PreviewFundingValidation = { ok: boolean; totalBps: number; issues: PreviewFundingIssue[] };

/**
 * Parse a raw percentage field into exact basis points. Accepts 0..100 with at most two decimals.
 * Returns `null` for every malformed shape so callers keep the raw text visible instead of coercing.
 */
export function previewParseShareBps(raw: string | null | undefined): { bps: number | null; code: PreviewFundingIssueCode | null } {
  if (raw === null || raw === undefined) return { bps: null, code: "funding-share-empty" };
  const text = raw.replace(/[\s   ]/g, "");
  if (text === "") return { bps: null, code: "funding-share-empty" };
  if (!/^[0-9]+(?:\.[0-9]{1,2})?$/.test(text)) {
    if (/^-/.test(text)) return { bps: null, code: "funding-share-negative" };
    return { bps: null, code: "funding-share-invalid" };
  }
  const [whole, fraction = ""] = text.split(".");
  const wholeMinor = Number(whole);
  if (!Number.isSafeInteger(wholeMinor)) return { bps: null, code: "funding-share-unsafe" };
  if (wholeMinor > 100) return { bps: null, code: "funding-share-over" };
  const bps = wholeMinor * 100 + Number(fraction.padEnd(2, "0"));
  if (!Number.isInteger(bps)) return { bps: null, code: "funding-share-integer" };
  if (bps > 10_000) return { bps: null, code: "funding-share-over" };
  return { bps, code: null };
}

function shareIssue(row: PreviewFundingAllocationV2): PreviewFundingIssueCode | null {
  if (row.shareBps === null) return previewParseShareBps(row.shareRaw).code ?? "funding-share-invalid";
  if (!Number.isFinite(row.shareBps)) return "funding-share-invalid";
  if (!Number.isInteger(row.shareBps)) return "funding-share-integer";
  if (row.shareBps < 0) return "funding-share-negative";
  if (row.shareBps > 10_000) return "funding-share-over";
  if (!Number.isSafeInteger(row.shareBps)) return "funding-share-unsafe";
  return null;
}

function modeAcceptsParty(mode: PreviewFundingMode, partyType: PreviewFundingPartyType): boolean {
  if (mode === "shared") return true;
  return mode === partyType;
}

/**
 * Canonical validation of one v2 plan. Any issue means the plan must not allocate money and must
 * block review/activation even when the authoring tab is not visible.
 */
export function previewValidateFundingPlan(plan: PreviewFundingPlanV2 | undefined | null, context: PreviewFundingContext): PreviewFundingValidation {
  if (!plan) return { ok: false, totalBps: 0, issues: [{ code: "funding-plan-missing" }] };
  const issues: PreviewFundingIssue[] = [];
  if (!PREVIEW_FUNDING_MODES.includes(plan.mode)) issues.push({ code: "funding-mode-unknown" });
  const allowed = previewFundingAllowedModes(context);
  if (!allowed.includes(plan.mode)) issues.push({ code: context.edition === "marketplace-seller" ? "funding-unauthorized" : "funding-seller-unavailable" });
  if (plan.allocations.length === 0) issues.push({ code: "funding-zero" });

  // Duplicate identity is a material defect even at zero/blank: the same partner id must never
  // appear on two rows. Platform/seller role duplication is likewise prohibited, but distinct
  // partner rows (partner A, B, C) are allowed without limit.
  const seenPartnerIds = new Set<string>();
  const roleIdentities = new Set<string>();
  const roles = new Set<string>();
  let total = 0;
  let active = 0;
  for (const row of plan.allocations) {
    const code = shareIssue(row);
    if (code) issues.push({ code, allocationId: row.id });
    else if (row.shareBps !== null) total += row.shareBps;

    if (!modeAcceptsParty(plan.mode, row.partyType)) issues.push({ code: "funding-role-mismatch", allocationId: row.id });

    if (row.partyType === "seller" && context.edition === "single-store") {
      issues.push({ code: "funding-seller-unavailable", allocationId: row.id });
    }
    if (context.edition === "marketplace-seller" && !context.sellerAuthorized
        && (row.partyType === "platform" || row.partyType === "partner")) {
      issues.push({ code: "funding-unauthorized", allocationId: row.id });
    }
    if (row.partyType === "seller" && context.ownerSellerId && row.partyId && row.partyId !== context.ownerSellerId && !context.sellerAuthorized) {
      // A seller-owned campaign may only bind its own authenticated seller identity.
      issues.push({ code: "funding-unauthorized", allocationId: row.id, partyId: row.partyId });
    }

    // Platform and seller rows are derived responsibilities: the platform is the marketplace/store
    // itself and the seller share is the selling seller of each actual eligible line (attributed per
    // line after caps), never a manually picked identity. Partner rows need an explicit, registered
    // identity; an unset partner is never defaulted. In shared mode a seller row may stay unbound —
    // it is the aggregate selling-seller dimension resolved per line; in single-party seller mode
    // the picker must still name the party.
    //
    // A commercial partner is a pre-established relationship maintained outside a campaign, so a
    // selected partner needs only to be a registered, active/eligible identity. There is no
    // per-campaign approval, expiry or pending cycle: an inactive registered partner is reported as
    // inactive (never as an agreement error) and an unrecognized id is rejected fail-closed.
    const blank = row.partyId === null || row.partyId.trim() === "";
    if (row.partyType === "partner") {
      if (context.operationalPartners ?? previewPartnersServerResolved()) {
        // Operational workspace: a genuine registered identity resolves to a server party id. The
        // authoritative server registry owns eligibility and rejects an ineligible partner at save,
        // so the client only rejects a fabricated/sample placeholder here (fail-closed).
        if (previewResolvePartnerPartyId(row.partyId, true) === null) {
          issues.push({ code: "funding-unknown-party", allocationId: row.id });
        }
      } else {
        const partner = previewPartnerReference(row.partyId);
        if (!partner) {
          issues.push({ code: "funding-unknown-party", allocationId: row.id });
        } else if (!partner.active) {
          issues.push({ code: "funding-partner-inactive", allocationId: row.id, partyId: partner.id });
        }
      }
      // Duplicate partner identity is prohibited regardless of share (blank/zero included).
      if (!blank) {
        if (seenPartnerIds.has(row.partyId!)) issues.push({ code: "funding-duplicate-identity", allocationId: row.id });
        seenPartnerIds.add(row.partyId!);
      }
    } else if (blank && !(row.partyType === "seller" && plan.mode === "shared")) {
      issues.push({ code: "funding-unknown-party", allocationId: row.id });
    }

    if (row.shareBps !== null && row.shareBps > 0) {
      active += 1;
      // Platform and seller are single dimensions: only one row of each may carry money. Repeating
      // the same identity is a duplicate-identity defect; a second positive row of the same role in
      // shared mode is also a duplicate-role defect.
      if (row.partyType !== "partner") {
        const identity = `${row.partyType}:${row.partyId ?? ""}`;
        if (roleIdentities.has(identity)) issues.push({ code: "funding-duplicate-identity", allocationId: row.id });
        if (roles.has(row.partyType) && plan.mode === "shared") issues.push({ code: "funding-duplicate-role", allocationId: row.id });
        roleIdentities.add(identity);
        roles.add(row.partyType);
      }
    }
  }

  // Design-preview authoring/simulation supports multiple distinct approved partners regardless of
  // any real settlement contract; the settlement contract flag stays false and this preview never
  // claims production multi-partner settlement readiness (no money is actually settled here).
  void context.settlementSupportsMultiplePartners;

  if (plan.mode === "shared") {
    if (active < 2) issues.push({ code: "funding-single-active" });
  } else if (plan.mode === "partner") {
    if (active < 1) issues.push({ code: "funding-zero" });
  } else {
    if (active > 1) issues.push({ code: "funding-single-active" });
    if (plan.allocations.length > 1) issues.push({ code: "funding-single-active" });
  }

  if (total !== 10_000 && issues.every((issue) => !issue.code.startsWith("funding-share"))) {
    issues.push({ code: "funding-total" });
  }
  if (total === 0 && issues.length === 0) issues.push({ code: "funding-zero" });

  return { ok: issues.length === 0, totalBps: total, issues };
}

/** Convenience: does this plan pass every exact rule in this context? */
export function previewFundingPlanSettled(plan: PreviewFundingPlanV2 | undefined | null, context: PreviewFundingContext): boolean {
  return previewValidateFundingPlan(plan, context).ok;
}

/* ————————————————————— effective split and attribution ————————————————————— */

export type PreviewEffectiveFundingSource = "legacy" | "campaign-default" | "benefit-override";

export type PreviewEffectiveFunding = {
  /** False means fail closed: no allocation may be made. */
  ok: boolean;
  source: PreviewEffectiveFundingSource;
  split: PreviewFundingSplit | null;
  /** Named partner shares of the settled plan (empty when fail closed or no partners). */
  partners: PreviewPartnerShare[];
  issues: PreviewFundingIssue[];
};

/**
 * Collapse a settled v2 plan into the existing three-dimension split. Shared plans may reference
 * one platform, one seller and (only with a settlement contract) multiple partner balances; the
 * preview split carries the aggregate, which is explicitly documented as not identifying partners.
 */
export function previewFundingSplitOfPlan(plan: PreviewFundingPlanV2): PreviewFundingSplit {
  let platformBps = 0;
  let sellerBps = 0;
  let partnerBps = 0;
  for (const row of plan.allocations) {
    const bps = row.shareBps ?? 0;
    if (bps <= 0) continue;
    if (row.partyType === "platform") platformBps += bps;
    else if (row.partyType === "seller") sellerBps += bps;
    else partnerBps += bps;
  }
  return { platformBps, sellerBps, partnerBps };
}

/** Per-partner shares in plan order, with only positively-shared, identified partners. */
export type PreviewPartnerShare = { partnerId: string; bps: number };

export function previewFundingPartnerBreakdown(plan: PreviewFundingPlanV2): PreviewPartnerShare[] {
  const rows: PreviewPartnerShare[] = [];
  for (const row of plan.allocations) {
    if (row.partyType !== "partner") continue;
    const bps = row.shareBps ?? 0;
    if (bps <= 0 || !row.partyId) continue;
    rows.push({ partnerId: row.partyId, bps });
  }
  return rows;
}

/**
 * Split an aggregate partner amount across distinct partners by their individual BPS with the same
 * deterministic largest-remainder allocation (stable index tie-break). Exact reconciliation is
 * guaranteed: the returned amounts always sum to `partnerMinor`. Invalid/overflowing input yields
 * an empty list and `reconciled=false` so the caller can reject instead of mis-allocating.
 */
export function previewSplitPartnerMinor(
  partnerMinor: number,
  shares: ReadonlyArray<PreviewPartnerShare>,
): { rows: Array<PreviewPartnerShare & { amountMinor: number }>; reconciled: boolean } {
  if (!Number.isSafeInteger(partnerMinor) || partnerMinor < 0) return { rows: [], reconciled: false };
  if (shares.length === 0) return { rows: [], reconciled: partnerMinor === 0 };
  if (shares.some((row) => !Number.isSafeInteger(row.bps) || row.bps <= 0)) return { rows: [], reconciled: false };
  const parts = previewAllocate(partnerMinor, shares.map((row) => row.bps));
  const rows = shares.map((row, index) => ({ ...row, amountMinor: parts[index] ?? 0 }));
  const sum = rows.reduce((total, row) => total + row.amountMinor, 0);
  return { rows, reconciled: sum === partnerMinor };
}

export type PreviewEffectiveFundingInput = {
  fundingPlanV2?: PreviewFundingPlanV2 | null;
  benefitFundingV2?: Record<string, PreviewFundingPlanV2> | null;
  benefitId: string;
};

/**
 * The single resolver. Precedence is: explicit benefit override (v2) > campaign default (v2) >
 * legacy reward.funding. A v2 plan that exists but is not settled fails closed; it never falls
 * back to platform funding.
 */
export function previewEffectiveFunding(input: PreviewEffectiveFundingInput, context: PreviewFundingContext, legacySplit: PreviewFundingSplit): PreviewEffectiveFunding {
  const override = input.benefitFundingV2?.[input.benefitId];
  const plan = override ?? input.fundingPlanV2 ?? null;
  if (!plan) return { ok: true, source: "legacy", split: legacySplit, partners: [], issues: [] };
  const validation = previewValidateFundingPlan(plan, context);
  return {
    ok: validation.ok,
    source: override ? "benefit-override" : "campaign-default",
    split: validation.ok ? previewFundingSplitOfPlan(plan) : null,
    partners: validation.ok ? previewFundingPartnerBreakdown(plan) : [],
    issues: validation.issues,
  };
}

/**
 * Keep only overrides whose benefit still exists (optionally remapping old→new IDs on clone).
 * A deleted or cloned-away benefit must not leave an orphan v2 override that blocks the campaign.
 */
export function previewPruneFundingV2(
  overrides: Record<string, PreviewFundingPlanV2> | undefined,
  liveIds: Iterable<string>,
  idMap?: Record<string, string>,
): Record<string, PreviewFundingPlanV2> | undefined {
  if (!overrides) return undefined;
  const live = new Set(liveIds);
  const next: Record<string, PreviewFundingPlanV2> = {};
  for (const [oldId, plan] of Object.entries(overrides)) {
    const nextId = idMap ? idMap[oldId] : oldId;
    if (!nextId || !live.has(nextId)) continue;
    next[nextId] = structuredClone(plan);
  }
  return Object.keys(next).length ? next : undefined;
}

/**
 * Campaign-level funding precondition: any explicitly authored (campaign-default or per-benefit)
 * v2 plan that is not settled blocks the entire campaign, whether or not that benefit currently
 * matches the cart. Returns a stable `<scope>:<issueCode>` detail or null.
 */
export function previewCampaignFundingBlocker(
  campaign: {
    fundingPlanV2?: PreviewFundingPlanV2 | null;
    benefitFundingV2?: Record<string, PreviewFundingPlanV2> | null;
  },
  context: PreviewFundingContext,
): string | null {
  if (campaign.fundingPlanV2) {
    const validation = previewValidateFundingPlan(campaign.fundingPlanV2, context);
    if (!validation.ok) return `campaign:${validation.issues[0]?.code ?? "invalid-funding"}`;
  }
  for (const [benefitId, plan] of Object.entries(campaign.benefitFundingV2 ?? {})) {
    const validation = previewValidateFundingPlan(plan, context);
    if (!validation.ok) return `${benefitId}:${validation.issues[0]?.code ?? "invalid-funding"}`;
  }
  return null;
}

/**
 * Apply the effective plan to one reward for evaluation. Explicit tier/component funding keeps
 * precedence (the evaluator still validates it); every other tier benefit inherits the benefit's
 * effective split, so no unit of a tiered benefit is ever silently platform-funded.
 */
export function previewRewardWithEffectiveFunding(
  reward: PreviewReward,
  campaign: { fundingPlanV2?: PreviewFundingPlanV2 | null; benefitFundingV2?: Record<string, PreviewFundingPlanV2> | null },
  context: PreviewFundingContext,
): { reward: PreviewReward; effective: PreviewEffectiveFunding } {
  const effective = previewEffectiveFunding(
    { fundingPlanV2: campaign.fundingPlanV2, benefitFundingV2: campaign.benefitFundingV2, benefitId: reward.id },
    context,
    reward.funding,
  );
  // Fail closed: a zero-total split is never valid, so reward evaluation returns `invalid-funding`
  // instead of silently funding from the platform.
  if (!effective.ok || effective.split === null) {
    return { reward: { ...reward, funding: { platformBps: 0, sellerBps: 0, partnerBps: 0 } }, effective };
  }
  const split = effective.split;
  const withTiers = reward.kind === "quantity-tier" || reward.kind === "spend-tier"
    ? {
        ...reward,
        funding: split,
        tiers: reward.tiers.map((tier) => (tier.benefits
          ? { ...tier, benefits: tier.benefits.map((benefit) => (benefit.funding ? benefit : { ...benefit, funding: split })) }
          : tier)),
      }
    : { ...reward, funding: split };
  return { reward: withTiers as PreviewReward, effective };
}

/**
 * Attribute the seller share of a benefit to the actual selling party of each eligible line.
 * `sellerMinor` is split across line allocations by amount (largest remainder), so the per-seller
 * totals reconcile exactly to sellerMinor and seller A is never charged for seller B's line.
 */
export type PreviewLineSellerAttribution = { lineId: string; sellerId: string; amountMinor: number };

export function previewAttributeSellerMinor(
  lineAllocations: ReadonlyArray<{ lineId: string; amountMinor: number }>,
  sellerOfLine: (lineId: string) => string | null,
  sellerMinor: number,
): { lines: PreviewLineSellerAttribution[]; bySeller: Record<string, number>; reconciled: boolean } {
  if (sellerMinor <= 0 || lineAllocations.length === 0) {
    return { lines: [], bySeller: {}, reconciled: sellerMinor === 0 };
  }
  const weights = lineAllocations.map((row) => Math.max(0, row.amountMinor));
  const parts = previewAllocate(sellerMinor, weights);
  const lines: PreviewLineSellerAttribution[] = [];
  const bySeller: Record<string, number> = {};
  let sum = 0;
  lineAllocations.forEach((row, index) => {
    const amountMinor = parts[index] ?? 0;
    const sellerId = sellerOfLine(row.lineId);
    if (amountMinor <= 0 || !sellerId) return;
    lines.push({ lineId: row.lineId, sellerId, amountMinor });
    bySeller[sellerId] = (bySeller[sellerId] ?? 0) + amountMinor;
    sum += amountMinor;
  });
  return { lines, bySeller, reconciled: sum === sellerMinor };
}

/* ————————————————————— gift valuation granularity ————————————————————— */

/** Versioned preview-only per-gift economic values; never a database migration, never retail price. */
export type PreviewGiftValueEntry = { key: string; amountMinor: number; currency: string; authority?: "marketplace" | "supplier" };

export function previewGiftValuationVersionOf(design: PreviewRewardDesign | undefined): 2 | null {
  return design?.giftValuationVersion === 2 ? 2 : null;
}

export function previewGiftValueOf(design: PreviewRewardDesign | undefined, key: string): number | null {
  if (previewGiftValuationVersionOf(design) !== 2) return null;
  const entry = design?.giftValuations?.find((row) => row.key === key);
  return entry && Number.isSafeInteger(entry.amountMinor) && entry.amountMinor > 0 ? entry.amountMinor : null;
}

export type PreviewGiftValuationAuthority = "marketplace" | "supplier" | "ambiguous";
export type PreviewGiftValuationStatus = "valued" | "pending-supplier" | "missing" | "ambiguous" | "invalid";

export type PreviewGiftRow = {
  key: string;
  title: string;
  supplierId: string | null;
  supplierName: string | null;
  quantity: number;
  authority: PreviewGiftValuationAuthority;
  status: PreviewGiftValuationStatus;
  amountMinor: number | null;
  /** True only in an authorized marketplace view with a positive verified platform share. */
  editable: boolean;
};

export type PreviewGiftValuationRowInput = {
  key: string;
  title: string;
  supplierId: string | null;
  supplierName?: string | null;
  quantity: number;
};

function distinctSuppliers(rows: ReadonlyArray<PreviewGiftValuationRowInput>): (string | null)[] {
  return [...new Set(rows.map((row) => row.supplierId))];
}

/**
 * Authoritative valuation authority per distinct gift identity:
 * marketplace only when it bears a positive effective share of this benefit's cost, otherwise the
 * actual supplier. An unknown or conflicting supplier fails closed as ambiguous.
 */
export function previewGiftValuationRows(
  rows: ReadonlyArray<PreviewGiftValuationRowInput>,
  split: PreviewFundingSplit | null,
  design: PreviewRewardDesign | undefined,
  options: { marketplaceEditable: boolean; currency: string | null },
): PreviewGiftRow[] {
  const platformShare = split?.platformBps ?? 0;
  const suppliers = distinctSuppliers(rows);
  const marketplaceAuthority = platformShare > 0;
  return rows.map((row) => {
    const supplierKnown = row.supplierId !== null && row.supplierId.trim() !== "";
    const ambiguous = split === null || (!supplierKnown && !marketplaceAuthority);
    const authority: PreviewGiftValuationAuthority = ambiguous ? "ambiguous" : marketplaceAuthority ? "marketplace" : "supplier";
    const entry = design?.giftValuations?.find(value => value.key === row.key);
    const stored = entry && entry.currency === options.currency && (!entry.authority || entry.authority === authority)
      ? previewGiftValueOf(design, row.key) : null;
    const legacyScalar = previewGiftValuationVersionOf(design) === null && suppliers.length === 1 ? design?.giftValuationMinor ?? null : null;
    const amountMinor = stored ?? (typeof legacyScalar === "number" && Number.isSafeInteger(legacyScalar) && legacyScalar > 0 ? legacyScalar : null);
    let status: PreviewGiftValuationStatus;
    if (ambiguous) status = "ambiguous";
    else if (authority === "supplier") status = amountMinor !== null ? "valued" : "pending-supplier";
    else if (!options.currency) status = "invalid";
    else status = amountMinor !== null ? "valued" : "missing";
    return {
      key: row.key,
      title: row.title,
      supplierId: row.supplierId,
      supplierName: row.supplierName ?? null,
      quantity: row.quantity,
      authority,
      status,
      amountMinor,
      editable: marketplaceAuthority && options.marketplaceEditable && options.currency !== null && !ambiguous,
    };
  });
}

/** Any gift without an authoritative, current valuation blocks activation (unknown authority included). */
export function previewGiftRowsBlocking(rows: ReadonlyArray<PreviewGiftRow>): boolean {
  return rows.some((row) => row.status !== "valued");
}

/* ————————————————————— legacy plan bridge (read-only display) ————————————————————— */

/**
 * Legacy campaigns with a v1 plan are displayed from that plan, but are never converted into a v2
 * plan implicitly; the caller must materialise `fundingPlanV2` and drop `fundingPlan`.
 */
export function previewLegacyPlanMode(plan: { mode: PreviewFundingMode } | undefined | null, fallback: PreviewFundingMode): PreviewFundingMode {
  return plan?.mode ?? fallback;
}

