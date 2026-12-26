import { useApprovedCatalog } from "./catalog-context.tsx";
import { useMemo } from "react";
import { previewNewGroup, previewCampaignFromTemplate, previewEmptyLimits } from "./preview-model.ts";
import type { PreviewCampaign } from "./preview-model-campaign.ts";
import type { PreviewEdition } from "./preview-model-final-preview.ts";
import { previewActiveRule } from "./preview-model-rules.ts";
import { previewEmptyItemScope } from "./preview-model-item-scope.ts";
import { previewParticipationConsequence, previewMaterialTermsFingerprint } from "./preview-model-participation.ts";
import { previewDefaultLimitsV2 } from "./preview-limits-model.ts";
import { buildParticipationRosterQuery, itemScopeSpecForRule, type ScopeResolutionMap } from "./preview-item-scope-resolution.ts";
import { operationalLane, usePromotionPartnerRuntime } from "./partner-runtime-context.tsx";

export function blankCampaign(id: string, nameFa: string, nameEn: string, patternId: string): PreviewCampaign {
  const ruleId = `${id}-r1`;
  const condition = previewNewGroup(`g-${id}`);
  const row = previewCampaignFromTemplate(id, { "lang-fa": nameFa, "lang-en": nameEn }, patternId, {
    condition,
    rewards: [],
    stacking: "stackable",
    priority: 100,
    exclusiveGroup: null,
    limits: previewEmptyLimits(),
    claimPolicy: "auto",
    couponCode: null,
  });
  return {
    ...row, currencyCode: "", validFrom: "", validTo: "",
    rules: [{ id: ruleId, name: "", condition, rewards: [], itemScope: previewEmptyItemScope() }],
    activeRuleId: ruleId,
    // New authoring unit starts from the explicit empty v2 config (a limited budget must be filled).
    limitsV2: previewDefaultLimitsV2(),
  };
}

export function usePreviewParticipationDerived(input: {
  draft: PreviewCampaign | null;
  edition: PreviewEdition;
  byRuleId: ScopeResolutionMap;
  scopeCurrency: string;
  culture: string;
  sellerPreviewId: string | null;
  enabled?: boolean;
}) {
  const { draft, edition, byRuleId, scopeCurrency, culture, sellerPreviewId, enabled = true } = input;
  const catalog = useApprovedCatalog();
  const runtime = usePromotionPartnerRuntime();
  const lane = operationalLane(runtime);
  const request = runtime.kind === "operational" ? runtime.request : catalog.operational ? null : undefined;
  const resolvedParticipation = useMemo(() => {
    if (!draft || !Array.isArray(draft.rules)) return undefined;
    const sellerIds: string[] = [];
    const scopeFingerprints: Record<string, string | null> = {};
    let pending = false;
    let failed = false;
    let unconfigured = false;
    let truncated = false;
    let candidateTotal = 0;
    for (const rule of draft.rules) {
      const state = byRuleId[rule.id];
      if (state?.status === "ready" && state.result.status === "valid") {
        sellerIds.push(...state.result.sellerIds);
        scopeFingerprints[rule.id] = state.result.fingerprint;
        if (state.result.sellerCount > state.result.sellerIds.length) {
          truncated = true;
          candidateTotal += state.result.sellerCount;
        } else {
          candidateTotal += state.result.sellerIds.length;
        }
      } else if (state?.status === "unconfigured") {
        // Not an error: the reviewer simply has not configured a relevant eligible scope yet.
        unconfigured = true;
      } else if (state?.status === "unavailable") {
        failed = true;
      } else {
        // loading (or a state not yet published for a configured rule)
        pending = true;
      }
    }
    const uniqueCount = new Set(sellerIds).size;
    const consequence = previewParticipationConsequence(draft, edition, {
      sellerIds, pending, failed, unconfigured, truncated,
      candidateTotal: truncated ? Math.max(candidateTotal, uniqueCount) : uniqueCount,
      scopeFingerprints,
    }, undefined, catalog);
    const fingerprint = previewMaterialTermsFingerprint(draft, scopeFingerprints);
    return { consequence, fingerprint };
  }, [draft, edition, byRuleId, catalog]);

  // The simulator evaluates the draft through the preview-only engine, whose participation
  // consequence and material fingerprint are the non-resolved preview model. The Funding tab keeps
  // the authoritative server-resolved negotiated participation.
  const simulatorParticipation = useMemo(() => {
    if (!draft || !Array.isArray(draft.rules) || catalog.operational) return undefined;
    return { consequence: previewParticipationConsequence(draft, edition, undefined, undefined, catalog), fingerprint: previewMaterialTermsFingerprint(draft) };
  }, [draft, edition, catalog]);

  // Authoritative roster reader for the viewer: bound to the active rule's authored scope so the
  // read-only seller directory pages the exact distinct eligible population (never the 20-cap preview).
  const participationRosterQuery = useMemo(() => {
    if (!enabled) return undefined;
    if (!draft || !Array.isArray(draft.rules) || draft.rules.length !== 1) return undefined;
    // The paged offer-based roster is authoritative only for its selling population. Do not
    // substitute it for a campaign-wide union when a separate gift dependency exists.
    if (resolvedParticipation?.consequence.candidates.some(candidate => candidate.roles.includes("gift-supplier"))) return undefined;
    const rule = previewActiveRule(draft);
    const scope = rule?.itemScope;
    if (!scope) return undefined;
    return buildParticipationRosterQuery(itemScopeSpecForRule({ itemScope: scope }), scopeCurrency, culture, sellerPreviewId, request, lane);
    // Serialized scope identity owns the reader; the currency/locale/seller identity tighten the key.
  }, [enabled, draft, resolvedParticipation, scopeCurrency, culture, sellerPreviewId, request, lane]);

  return { resolvedParticipation, simulatorParticipation, participationRosterQuery };
}
