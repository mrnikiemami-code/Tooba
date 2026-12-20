"use client";

/**
 * OWNER-LIMITS-FORM-FINAL — consolidated benefit/tier cap table (design preview only).
 * Every authored family appears once with its natural cap unit. Existing authoritative authoring
 * fields (capMinor, creditCapMinor, specialPriceQtyCap, repeatCap) are written in place; families with
 * no existing field use the explicit v2 benefit cap. Tier money caps are the v2 tier caps only, and a
 * tier aggregate row appears only when the tier has more than one monetary outcome.
 */

import type { PromotionLimitsFormMessages } from "../../../../lib/i18n/promotion-limits-form-messages.ts";
import { promotionLimitsFormText } from "../../../../lib/i18n/promotion-limits-form-messages.ts";
import type { PromotionPreviewMessages } from "../../../../lib/i18n/promotion-preview-messages.ts";
import type { PreviewCampaign } from "./preview-model-campaign.ts";
import type { PreviewReward, PreviewRewardKind } from "./preview-model-rewards.ts";
import type { PreviewTierRow } from "./preview-model-tiers.ts";
import { previewTierV2Basis, previewTierV2Components, previewTierIsV2 } from "./preview-tier-v2.ts";
import {
  LimitMoneyInput,
  LimitsCountInput,
  limitsAuthoredGiftCap,
  limitsAuthoredUnitCap,
  limitsBenefitLabel,
  limitsBenefits,
  limitsGiftCapEditable,
  limitsKindUsesGiftCap,
  limitsKindUsesMoneyCap,
  limitsKindUsesPointsCap,
  limitsKindUsesUnitCap,
  limitsUnitCapLabel,
} from "./preview-limits-inputs.tsx";
import {
  previewExistingMoneyCap,
  previewSetBenefitCap,
  previewSetTierAggregate,
  previewSetTierBenefitCap,
  previewTierAggregateOf,
  previewTierBenefitCapOf,
  previewTierBenefitKey,
  type PreviewLimitsV2,
} from "./preview-limits-model.ts";

type ApplyReward = (rewardId: string, updater: (reward: PreviewReward) => PreviewReward) => void;

function unitLabelOf(kind: PreviewRewardKind, m: PromotionLimitsFormMessages): string {
  if (limitsKindUsesGiftCap(kind)) return m.unitCount;
  if (limitsKindUsesPointsCap(kind)) return m.unitPoints;
  if (limitsKindUsesUnitCap(kind)) return limitsUnitCapLabel(kind, m);
  return m.unitMoney;
}

/** In-place money-cap edit for families whose authoritative field already exists. */
function withMoneyCap(reward: PreviewReward, amount: number | null): PreviewReward {
  switch (reward.kind) {
    case "line-percentage":
    case "cart-percentage":
    case "line-fixed":
      return { ...reward, capMinor: amount };
    case "deferred-credit":
      return { ...reward, design: { ...reward.design, creditCapMinor: amount } };
    default:
      return reward;
  }
}

function withUnitCap(reward: PreviewReward, amount: number | null): PreviewReward {
  if (reward.kind !== "line-target-price" && reward.kind !== "bundle-price") return reward;
  return { ...reward, design: { ...reward.design, specialPriceQtyCap: amount } };
}

function withGiftCap(reward: PreviewReward, amount: number | null): PreviewReward {
  if (reward.kind !== "gift-line") return reward;
  return { ...reward, design: { ...reward.design, repeatCap: amount } };
}

const isTiered = (reward: PreviewReward): reward is Extract<PreviewReward, { kind: "quantity-tier" | "spend-tier" }> =>
  reward.kind === "quantity-tier" || reward.kind === "spend-tier";

type Row =
  | { key: string; kind: "reward"; reward: PreviewReward }
  | { key: string; kind: "tier"; reward: PreviewReward; tier: PreviewTierRow; tierIndex: number; benefitKey: string | null; benefitLabel: string | null; aggregate: boolean };

/** One consolidated, ordered enumeration: each reward followed by its v2 tier rows in defined order. */
function buildRows(campaign: PreviewCampaign, pm: PromotionPreviewMessages): Row[] {
  const rows: Row[] = [];
  for (const { reward } of limitsBenefits(campaign)) {
    rows.push({ key: `reward:${reward.id}`, kind: "reward", reward });
    if (!isTiered(reward) || !previewTierIsV2(reward)) continue;
    reward.tiers.forEach((tier, index) => {
      const components = previewTierV2Components(tier);
      const monetary = [
        components.percentage ? { benefit: components.percentage, label: components.percentage.percentageBps != null ? `${pm.familyPercentage} · ${components.percentage.percentageBps / 100}%` : pm.familyPercentage } : null,
        components.fixed ? { benefit: components.fixed, label: components.fixed.amountMinor != null ? `${pm.familyFixed} · ${components.fixed.amountMinor}` : pm.familyFixed } : null,
      ].filter((entry): entry is { benefit: NonNullable<typeof components.percentage>; label: string } => entry !== null);
      if (monetary.length === 0) {
        rows.push({ key: `tier:${reward.id}:${tier.id}`, kind: "tier", reward, tier, tierIndex: index, benefitKey: null, benefitLabel: null, aggregate: false });
        return;
      }
      for (const entry of monetary) {
        rows.push({ key: `tier:${reward.id}:${tier.id}:${entry.label}`, kind: "tier", reward, tier, tierIndex: index, benefitKey: previewTierBenefitKey(tier.id, entry.benefit), benefitLabel: entry.label, aggregate: false });
      }
      if (monetary.length > 1) {
        rows.push({ key: `tier-agg:${reward.id}:${tier.id}`, kind: "tier", reward, tier, tierIndex: index, benefitKey: null, benefitLabel: null, aggregate: true });
      }
    });
  }
  return rows;
}

function tierRangeLabel(tier: PreviewTierRow, basis: "quantity" | "amount", m: PromotionLimitsFormMessages, fmt: Intl.NumberFormat, scale: number, currencyLabel: string): string {
  if (basis === "quantity") {
    return promotionLimitsFormText(m.tierRange, { from: fmt.format(tier.minQuantity ?? 0), to: `${fmt.format(tier.maxQuantity ?? 0)} ${m.tierQuantityUnit}` });
  }
  const from = (tier.minSubtotalMinor ?? 0) / scale;
  const to = (tier.maxSubtotalMinor ?? 0) / scale;
  return promotionLimitsFormText(m.tierRange, { from: fmt.format(from), to: fmt.format(to) + (currencyLabel ? ` ${currencyLabel}` : "") });
}

function RewardCapCell({
  reward, limits, decimals, currencyLabel, invalidCaps, onInvalidCapChange, onPatchReward, onLimits, m, fmt,
}: {
  reward: PreviewReward;
  limits: PreviewLimitsV2;
  decimals: number;
  currencyLabel: string;
  invalidCaps: Record<string, string>;
  onInvalidCapChange: (key: string, text: string | null) => void;
  onPatchReward: ApplyReward;
  onLimits: (limits: PreviewLimitsV2) => void;
  m: PromotionLimitsFormMessages;
  fmt: Intl.NumberFormat;
}) {
  const id = `limit-benefit-${reward.id}`;
  if (limitsKindUsesUnitCap(reward.kind)) {
    return <LimitsCountInput id={id} label={m.capColumn} value={limitsAuthoredUnitCap(reward)} testId={`${id}-cap`}
      placeholder={m.noLimit} invalidText={invalidCaps[reward.id] ?? null} errorText={m.countInvalid}
      onInvalidTextChange={(text) => onInvalidCapChange(reward.id, text)} onChange={(value) => onPatchReward(reward.id, (current) => withUnitCap(current, value))} />;
  }
  if (limitsKindUsesGiftCap(reward.kind)) {
    if (!limitsGiftCapEditable(reward)) {
      const value = limitsAuthoredGiftCap(reward);
      return <p className="py-2 text-xs text-muted">{value === null ? m.benefitNoCap : `${fmt.format(value)} ${m.unitCount}`}</p>;
    }
    return <LimitsCountInput id={id} label={m.capColumn} value={limitsAuthoredGiftCap(reward)} testId={`${id}-cap`}
      placeholder={m.noLimit} invalidText={invalidCaps[reward.id] ?? null} errorText={m.countInvalid}
      onInvalidTextChange={(text) => onInvalidCapChange(reward.id, text)} onChange={(value) => onPatchReward(reward.id, (current) => withGiftCap(current, value))} />;
  }
  if (limitsKindUsesPointsCap(reward.kind)) {
    const current = limits.benefitCaps[reward.id]?.amount ?? null;
    return <LimitsCountInput id={id} label={m.capColumn} value={current} testId={`${id}-cap`}
      placeholder={m.noLimit} invalidText={invalidCaps[reward.id] ?? null} errorText={m.countInvalid}
      onInvalidTextChange={(text) => onInvalidCapChange(reward.id, text)} onChange={(value) => onLimits(previewSetBenefitCap(limits, reward.id, "points", value))} />;
  }
  if (limitsKindUsesMoneyCap(reward.kind)) {
    const existing = previewExistingMoneyCap(reward);
    const value = existing !== undefined ? existing : limits.benefitCaps[reward.id]?.amount ?? null;
    return <LimitMoneyInput id={id} label={m.capColumn} value={value} testId={`${id}-cap`} decimals={decimals} suffix={currencyLabel}
      placeholder={m.noLimit} invalidText={invalidCaps[reward.id] ?? null} onInvalidTextChange={(text) => onInvalidCapChange(reward.id, text)}
      onChange={(amount) => existing !== undefined
        ? onPatchReward(reward.id, (current) => withMoneyCap(current, amount))
        : onLimits(previewSetBenefitCap(limits, reward.id, "money", amount))} />;
  }
  return <p className="py-2 text-xs text-muted" title={m.benefitReadonlyHint}>{m.benefitNoCap}</p>;
}

export function PreviewLimitsBenefits({
  campaign, limits, currencyLabel, decimals, invalidCaps, onInvalidCapChange, onPatchReward, onLimits, m, pm, fmt,
}: {
  campaign: PreviewCampaign;
  limits: PreviewLimitsV2;
  currencyLabel: string;
  decimals: number;
  invalidCaps: Record<string, string>;
  onInvalidCapChange: (key: string, text: string | null) => void;
  onPatchReward: ApplyReward;
  onLimits: (limits: PreviewLimitsV2) => void;
  m: PromotionLimitsFormMessages;
  pm: PromotionPreviewMessages;
  fmt: Intl.NumberFormat;
}) {
  const rows = buildRows(campaign, pm);
  if (!rows.some((row) => row.kind === "reward")) {
    return <p className="py-2 text-xs text-muted" data-testid="promotion-preview-limits-benefits-empty">{m.benefitNone}</p>;
  }
  const scale = 10 ** decimals;
  return (
    <div className="overflow-x-auto">
      <table className="w-full min-w-0 table-fixed border-collapse text-sm" data-testid="promotion-preview-limits-benefits">
        <colgroup><col className="w-auto" /><col className="w-28" /><col className="w-56" /></colgroup>
        <thead>
          <tr className="border-b border-border text-xs text-muted">
            <th className="py-1.5 text-start font-medium">{m.benefitColumn}</th>
            <th className="py-1.5 text-start font-medium">{m.unitColumn}</th>
            <th className="py-1.5 text-start font-medium">{m.capColumn}</th>
          </tr>
        </thead>
        <tbody>
          {rows.map((row) => {
            if (row.kind === "reward") {
              return (
                <tr key={row.key} className="border-b border-border/60 align-top" data-testid={`promotion-preview-limits-row-${row.reward.id}`}>
                  <td className="py-2 pe-2 align-middle text-foreground">{limitsBenefitLabel(row.reward, pm, fmt)}</td>
                  <td className="py-2 pe-2 align-middle text-xs text-muted">{unitLabelOf(row.reward.kind, m)}</td>
                  <td className="py-2 align-middle">
                    <RewardCapCell reward={row.reward} limits={limits} decimals={decimals} currencyLabel={currencyLabel}
                      invalidCaps={invalidCaps} onInvalidCapChange={onInvalidCapChange} onPatchReward={onPatchReward}
                      onLimits={onLimits} m={m} fmt={fmt} />
                  </td>
                </tr>
              );
            }
            const tierBasis = previewTierV2Basis(row.reward);
            const title = `${promotionLimitsFormText(m.tierLabel, { n: fmt.format(row.tierIndex + 1) })} · ${tierRangeLabel(row.tier, tierBasis, m, fmt, scale, currencyLabel)}`;
            const fieldId = `limit-tier-${row.reward.id}-${row.tier.id}-${row.aggregate ? "agg" : row.benefitKey ?? "ben"}`;
            const invalidKey = `${row.reward.id}:${row.tier.id}:${row.aggregate ? "agg" : row.benefitKey ?? ""}`;
            const value = row.aggregate
              ? previewTierAggregateOf(limits, row.reward.id, row.tier.id)
              : row.benefitKey ? previewTierBenefitCapOf(limits, row.reward.id, row.tier.id, row.benefitKey) : null;
            return (
              <tr key={row.key} className="border-b border-border/40 bg-secondary/20 align-top" data-testid={`promotion-preview-limits-tier-${row.reward.id}-${row.tier.id}`}>
                <td className="py-2 pe-2 ps-5 align-middle text-xs text-foreground">
                  {title}{row.benefitLabel ? <span className="text-muted"> · {row.benefitLabel}</span> : null}
                </td>
                <td className="py-2 pe-2 align-middle text-xs text-muted">{row.benefitKey === null && !row.aggregate ? m.tierNone : m.unitMoney}</td>
                <td className="py-2 align-middle">
                  {row.benefitKey === null && !row.aggregate ? <p className="py-2 text-xs text-muted">{m.tierNone}</p> : (
                    <LimitMoneyInput
                      id={fieldId} label={row.aggregate ? m.tierAggregate : m.tierBenefitCap} value={value} testId={fieldId}
                      decimals={decimals} suffix={currencyLabel} placeholder={m.noLimit}
                      invalidText={invalidCaps[invalidKey] ?? null} onInvalidTextChange={(text) => onInvalidCapChange(invalidKey, text)}
                      onChange={(amount) => onLimits(row.aggregate
                        ? previewSetTierAggregate(limits, row.reward.id, row.tier.id, amount)
                        : previewSetTierBenefitCap(limits, row.reward.id, row.tier.id, row.benefitKey!, amount))} />
                  )}
                </td>
              </tr>
            );
          })}
        </tbody>
      </table>
    </div>
  );
}

