"use client";

import { useApprovedCatalog } from "./catalog-context.tsx";
import { useMemo } from "react";
import { useRegistryLocale } from "../../../lib/i18n/locale-context.tsx";
import { promotionPreviewMessagesFor, promotionPreviewText } from "../../../lib/i18n/promotion-preview-messages.ts";
import { previewBudgetAvailable, previewDefaultFinalLimits, type PreviewEdition } from "./preview-model-final-preview.ts";
import { previewGiftValuationInputs, previewParticipationConsequence, previewParticipationDeadlineIssues, type PreviewParticipationConsequence } from "./preview-model-participation.ts";
import { previewFundingAllowedModes, previewFundingContextOf, previewNewFundingPlanV2, previewValidateFundingPlan, type PreviewFundingMode } from "./preview-funding-model.ts";
import type { PreviewCampaign } from "./preview-model.ts";
import type { PreviewReward } from "./preview-model-rewards.ts";
import { useSellerDisplayNames } from "./preview-item-scope-resolution.ts";
import { candidateLabel } from "./preview-funding-labels.ts";
import { PlanEditor, BenefitFundingTable } from "./preview-funding-plans.tsx";
import { GiftValuationBlock } from "./preview-funding-gift-valuation.tsx";
import { ParticipationBlock } from "./preview-funding-participation.tsx";
import { usePromotionPartnerRuntime } from "./partner-runtime-context.tsx";

export function PreviewFunding({
  campaign, edition, currency, currencyLabel = "", currencyDecimals = 0,
  onPatch, onRewardChange, participation, materialFingerprint, rosterQuery, onRetryScope, onNavigateItems,
}: {
  campaign: PreviewCampaign;
  edition: PreviewEdition;
  currency: string;
  currencyLabel?: string;
  currencyDecimals?: number;
  onPatch: (patch: Partial<PreviewCampaign>) => void;
  onRewardChange?: (rewardId: string, updater: (reward: PreviewReward) => PreviewReward) => void;
  participation?: PreviewParticipationConsequence;
  materialFingerprint?: string;
  rosterQuery?: import("./preview-funding-participation.tsx").ParticipationRosterQuery;
  onRetryScope?: () => void;
  onNavigateItems?: () => void;
}) {
  const catalog = useApprovedCatalog();
  const registry = useRegistryLocale();
  const m = promotionPreviewMessagesFor(registry.locale.culture);
  const culture = registry.locale.culture;
  // Calendar authority is the active registry language, never a two-letter guess.
  const jalali = registry.locale.calendar === "jalali";
  const fmt = useMemo(() => new Intl.NumberFormat(culture), [culture]);

  const operationalPartners = usePromotionPartnerRuntime().kind === "operational";
  const context = useMemo(
    () => previewFundingContextOf(edition, campaign.ownerSellerId ?? null, false, operationalPartners),
    [edition, campaign.ownerSellerId, operationalPartners],
  );
  const planV2 = campaign.fundingPlanV2 ?? null;
  const overridesV2 = campaign.benefitFundingV2 ?? {};
  const limits = campaign.finalLimits ?? previewDefaultFinalLimits();
  const legacyMode = campaign.fundingPlan?.mode;
  const currentMode: PreviewFundingMode = planV2?.mode ?? legacyMode
    ?? (edition === "marketplace-seller" || campaign.ownerSellerId ? "seller" : "platform");
  const allowedModes = previewFundingAllowedModes(context);

  const benefits: PreviewReward[] = Array.isArray(campaign.rules)
    ? (campaign.rules ?? []).flatMap((rule) => rule.rewards)
    : campaign.rewards;
  const giftRewards = benefits.filter((reward) => previewGiftValuationInputs(reward, catalog).length > 0);

  const consequence = participation ?? previewParticipationConsequence(campaign, edition, undefined, undefined, catalog);
  const fingerprint = materialFingerprint ?? "";
  const deadlineIssues = previewParticipationDeadlineIssues(campaign, edition);
  const sellerCandidates = consequence.candidates.filter((candidate) => candidate.roles.includes("selling"));
  const sellerNames = useSellerDisplayNames(context.ownerSellerId ? [context.ownerSellerId] : sellerCandidates.map(candidate => candidate.sellerId), culture);
  const sellerOptions = context.ownerSellerId
    ? [{ id: context.ownerSellerId, label: sellerNames[context.ownerSellerId.toLowerCase()] ?? m.fundingPartyDerived }]
    : sellerCandidates.map((candidate) => ({ id: candidate.sellerId, label: candidateLabel(candidate, sellerNames, registry, m) }));

  const moneyText = (minor: number | null): string => {
    if (minor === null || !Number.isFinite(minor)) return m.fundingUnavailable;
    return currencyLabel ? `${fmt.format(minor)} ${currencyLabel}` : fmt.format(minor);
  };
  const percentText = (bps: number): string =>
    new Intl.NumberFormat(culture, { style: "percent", maximumFractionDigits: 2 }).format(bps / 10_000);
  const nextSerial = campaign.fundingRowSerial ?? 1;
  const materializePlan = (mode: PreviewFundingMode, preserve?: readonly import("./preview-funding-model.ts").PreviewFundingAllocationV2[]) => {
    const plan = previewNewFundingPlanV2(mode, context, nextSerial, preserve);
    onPatch({ fundingPlanV2: plan, fundingRowSerial: nextSerial + plan.allocations.length });
  };
  const setDeadline = (iso: string) => {
    onPatch({ participation: { ...(campaign.participation ?? {}), responseDeadline: iso } });
  };

  const campaignValidation = planV2 ? previewValidateFundingPlan(planV2, context) : null;
  const budgetRemaining = previewBudgetAvailable(limits);
  const budgetUnlimited = limits.budgetMode === "unlimited";

  return (
    <section className="min-w-0 space-y-4" data-testid="promotion-preview-funding">
      {/* ——— 1) Campaign funding + compact read-only budget strip ——— */}
      <div className="min-w-0 space-y-2" data-testid="funding-campaign">
        <div>
          <h2 className="text-lg font-black text-foreground">{m.fundingCampaignTitle}</h2>
        </div>

        {/* Budget belongs to Limits. Here: at most one compact read-only line, and only when a real
            finite budget is configured — never fictitious consumed/reserved cards for a new campaign. */}
        {campaign.finalLimits && !budgetUnlimited ? (
          <p className="text-[11px] text-muted" data-testid="funding-budget-line">
            {promotionPreviewText(m.fundingBudgetLine, { budget: moneyText(limits.budgetMinor), remaining: budgetRemaining === null ? m.limitsUnlimited : moneyText(budgetRemaining) })}
          </p>
        ) : null}

        <PlanEditor
          plan={planV2}
          mode={currentMode}
          modeSource={planV2 ? "authored" : "derived"}
          context={context}
          allowedModes={allowedModes}
          messages={m}
          culture={culture}
          sellerOptions={sellerOptions}
          serial={nextSerial}
          testId="funding-campaign"
          onCreate={materializePlan}
          onChange={(plan) => onPatch({ fundingPlanV2: plan })}
          onSerial={(serial) => onPatch({ fundingRowSerial: serial })}
          validation={campaignValidation}
          percentText={percentText}
        />
      </div>

      {/* ——— 2) Per-benefit effective funding ——— */}
      {benefits.length > 0 ? <BenefitFundingTable
        benefits={benefits}
        campaign={{ fundingPlanV2: planV2, benefitFundingV2: overridesV2 }}
        overrides={overridesV2}
        context={context}
        messages={m}
        percentText={percentText}
        campaignMode={currentMode}
        campaignPlan={planV2}
        sellerOptions={sellerOptions}
        serial={nextSerial}
        onPatch={onPatch}
      /> : null}

      {/* ——— 3) Gift valuation (only when gifts exist) ——— */}
      {giftRewards.length > 0 || (catalog.operational && (campaign.giftCommitments?.length ?? 0) > 0) ? (
        <GiftValuationBlock
          rewards={giftRewards}
          campaign={campaign}
          context={context}
          messages={m}
          culture={culture}
          currency={currency}
          currencyDecimals={currencyDecimals}
          moneyText={moneyText}
          onRewardChange={onRewardChange}
        />
      ) : null}

      {/* ——— 4) Seller participation ——— */}
      {(catalog.operational && edition === "marketplace-platform" && campaign.status !== "draft") || currentMode !== "partner" || (consequence.candidateTotal ?? consequence.candidates.length) > 0 || consequence.scopeFailed || consequence.scopeLoading || consequence.scopeUnconfigured ? <ParticipationBlock
        campaign={campaign}
        consequence={consequence}
        deadlineIssues={deadlineIssues}
        fingerprint={fingerprint}
        rosterQuery={rosterQuery}
        messages={m}
        culture={culture}
        registry={registry}
        jalali={jalali}
        fmt={fmt}
        onDeadline={setDeadline}
        onRetryScope={onRetryScope}
        onNavigateItems={onNavigateItems}
        partnerOnly={currentMode === "partner"}
      /> : null}
    </section>
  );
}
