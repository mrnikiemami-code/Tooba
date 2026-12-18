"use client";

import { useMemo } from "react";
import { useRegistryLocale } from "../../../../lib/i18n/locale-context.tsx";
import { promotionPreviewMessagesFor } from "../../../../lib/i18n/promotion-preview-messages.ts";
import { previewBudgetAvailable, previewDefaultFinalLimits, type PreviewEdition } from "./preview-model-final-preview.ts";
import { previewGiftValuationInputs, previewParticipationConsequence, previewParticipationDeadlineIssues, type PreviewParticipationConsequence } from "./preview-model-participation.ts";
import { previewFundingAllowedModes, previewFundingContextOf, previewNewFundingPlanV2, previewValidateFundingPlan, type PreviewFundingMode } from "./preview-funding-model.ts";
import type { PreviewCampaign } from "./preview-model.ts";
import type { PreviewReward } from "./preview-model-rewards.ts";
import { candidateLabel } from "./preview-funding-labels.ts";
import { PlanEditor, BenefitFundingTable } from "./preview-funding-plans.tsx";
import { GiftValuationBlock } from "./preview-funding-gift-valuation.tsx";
import { ParticipationBlock } from "./preview-funding-participation.tsx";

export function PreviewFunding({
  campaign, edition, currency, currencyLabel = "", currencyDecimals = 0,
  onPatch, onRewardChange, participation, materialFingerprint,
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
}) {
  const registry = useRegistryLocale();
  const m = promotionPreviewMessagesFor(registry.locale.culture);
  const culture = registry.locale.culture;
  // Calendar authority is the active registry language, never a two-letter guess.
  const jalali = registry.locale.calendar === "jalali";
  const fmt = useMemo(() => new Intl.NumberFormat(culture), [culture]);

  const context = useMemo(
    () => previewFundingContextOf(edition, campaign.ownerSellerId ?? null),
    [edition, campaign.ownerSellerId],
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
  const giftRewards = benefits.filter((reward) => previewGiftValuationInputs(reward).length > 0);

  const consequence = participation ?? previewParticipationConsequence(campaign, edition);
  const fingerprint = materialFingerprint ?? "";
  const deadlineIssues = previewParticipationDeadlineIssues(campaign, edition);
  const sellerCandidates = consequence.candidates.filter((candidate) => candidate.roles.includes("selling"));
  const sellerOptions = context.ownerSellerId
    ? [{ id: context.ownerSellerId, label: m.fundingPartyDerived }]
    : sellerCandidates.map((candidate) => ({ id: candidate.sellerId, label: candidateLabel(candidate, {}, registry, m) }));

  const moneyText = (minor: number | null): string => {
    if (minor === null || !Number.isFinite(minor)) return m.fundingUnavailable;
    return currencyLabel ? `${fmt.format(minor)} ${currencyLabel}` : fmt.format(minor);
  };
  const percentText = (bps: number): string =>
    new Intl.NumberFormat(culture, { style: "percent", maximumFractionDigits: 2 }).format(bps / 10_000);
  const nextSerial = campaign.fundingRowSerial ?? 1;
  const materializePlan = (mode: PreviewFundingMode) => {
    const plan = previewNewFundingPlanV2(mode, context, nextSerial);
    onPatch({ fundingPlanV2: plan, fundingRowSerial: nextSerial + plan.allocations.length });
  };
  const setDeadline = (iso: string) => {
    onPatch({ participation: { ...(campaign.participation ?? {}), responseDeadline: iso } });
  };

  const campaignValidation = planV2 ? previewValidateFundingPlan(planV2, context) : null;
  const budgetRemaining = previewBudgetAvailable(limits);

  return (
    <section className="min-w-0 space-y-4" data-testid="promotion-preview-funding">
      {/* ——— 1) Campaign funding + compact read-only budget strip ——— */}
      <div className="min-w-0 space-y-2" data-testid="funding-campaign">
        <div>
          <h2 className="text-lg font-black text-foreground">{m.fundingCampaignTitle}</h2>
          <p className="mt-1 max-w-3xl text-xs text-muted">{m.sampleNote} · {m.fundingNoDebt}</p>
        </div>

        <div className="grid gap-1.5 text-[11px] sm:grid-cols-2 lg:grid-cols-4" data-testid="funding-budget">
          {[
            { key: "funding-budget-cap", label: m.fundingBudgetCap, value: limits.budgetMode === "unlimited" ? m.limitsUnlimited : moneyText(limits.budgetMinor) },
            { key: "funding-budget-reserved", label: m.fundingBudgetReserved, value: moneyText(limits.reservedMinor) },
            { key: "funding-budget-consumed", label: m.fundingBudgetConsumed, value: moneyText(limits.consumedMinor) },
            { key: "funding-budget-remaining", label: m.fundingBudgetRemaining, value: budgetRemaining === null ? m.limitsUnlimited : moneyText(budgetRemaining) },
          ].map((row) => (
            <div key={row.key} className="min-w-0 rounded-lg bg-secondary/30 p-2" data-testid={row.key}>
              <p className="text-muted">{row.label}</p>
              <p className="break-words font-bold text-foreground tabular-nums">{row.value}</p>
            </div>
          ))}
        </div>
        <p className="text-[11px] text-muted">{m.fundingBudgetStripTitle} · {m.fundingReadOnlyBudget}</p>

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
        {planV2 ? (
          <p className="text-[11px] text-muted">
            {m.fundingCostBasis} · {m.fundingCostAfterCaps}
          </p>
        ) : null}
      </div>

      {/* ——— 2) Per-benefit effective funding ——— */}
      <BenefitFundingTable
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
      />

      {/* ——— 3) Gift valuation (only when gifts exist) ——— */}
      {giftRewards.length > 0 ? (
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
      <ParticipationBlock
        campaign={campaign}
        consequence={consequence}
        deadlineIssues={deadlineIssues}
        fingerprint={fingerprint}
        messages={m}
        culture={culture}
        registry={registry}
        jalali={jalali}
        fmt={fmt}
        onDeadline={setDeadline}
        onPatch={onPatch}
      />
    </section>
  );
}
