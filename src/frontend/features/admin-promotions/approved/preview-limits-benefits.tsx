"use client";

/**
 * OWNER-LIMITS-FORM-FINAL — consolidated benefit/tier cap table (design preview only).
 * Every authored family appears once with its natural cap unit. Existing authoritative authoring
 * fields (capMinor, creditCapMinor, specialPriceQtyCap, repeatCap) are written in place; families with
 * no existing field use the explicit v2 benefit cap. Tier rows enumerate every v2 percentage/fixed/gift
 * component and legacy tier components; cap identity is the stable semantic tier-benefit key, never the
 * edited value or array position, so editing/reordering/reopening keeps the same cap attached.
 */

import { Button } from "../../../design-system";
import { previewTierQuantityToScaled } from "./preview-tier-v2.ts";
import type { PromotionLimitsFormMessages } from "../../../lib/i18n/promotion-limits-form-messages.ts";
import { promotionLimitsFormText } from "../../../lib/i18n/promotion-limits-form-messages.ts";
import type { PromotionPreviewMessages } from "../../../lib/i18n/promotion-preview-messages.ts";
import type { PreviewCampaign } from "./preview-model-campaign.ts";
import type { PreviewReward, PreviewRewardKind } from "./preview-model-rewards.ts";
import type { PreviewTierBenefit, PreviewTierRow } from "./preview-model-tiers.ts";
import { previewTierBenefits } from "./preview-model-tiers.ts";
import { previewTierV2Basis, previewTierV2Components, previewTierIsV2 } from "./preview-tier-v2.ts";
import {
  LimitMoneyInput,
  LimitsCountInput,
  LimitsQuantityInput,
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
  previewTierBenefitCapFor,
  previewTierBenefitKey,
  type PreviewLimitsV2,
  type PreviewTierCapSet,
} from "./preview-limits-model.ts";

type ApplyReward = (rewardId: string, updater: (reward: PreviewReward) => PreviewReward) => void;

function unitLabelOf(kind: PreviewRewardKind, m: PromotionLimitsFormMessages): string {
  if (limitsKindUsesGiftCap(kind)) return m.unitCount;
  if (limitsKindUsesPointsCap(kind)) return m.unitPoints;
  if (limitsKindUsesUnitCap(kind)) return `${limitsUnitCapLabel(kind, m)} / ${m.unitMoney}`;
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

function withUnitCap(reward: PreviewReward, amount: number | null, precision = 0): PreviewReward {
  if (reward.kind !== "line-target-price" && reward.kind !== "bundle-price") return reward;
  return { ...reward, design: { ...reward.design, specialPriceQtyCap: amount, ...(reward.kind === "line-target-price" ? { specialPriceQtyPrecision: precision } : {}) } };
}

function withGiftCap(reward: PreviewReward, amount: number | null): PreviewReward {
  if (reward.kind !== "gift-line") return reward;
  return { ...reward, design: { ...reward.design, repeatCap: amount } };
}

const isTiered = (reward: PreviewReward): reward is Extract<PreviewReward, { kind: "quantity-tier" | "spend-tier" }> =>
  reward.kind === "quantity-tier" || reward.kind === "spend-tier";

type Row =
  | { key: string; kind: "reward"; reward: PreviewReward }
  | {
      key: string;
      kind: "tier";
      reward: PreviewReward;
      tier: PreviewTierRow;
      tierIndex: number;
      component: PreviewTierBenefit | null;
      benefitKey: string | null;
      benefitLabel: string | null;
      aggregate: boolean;
      editable: boolean;
      unitKind: "money" | "count";
    };

const isGiftComponent = (benefit: PreviewTierBenefit): boolean => benefit.kind === "gift-pack" || benefit.kind === "gift-choice";

/** Stable semantic key for one tier component; disambiguates only exact duplicate components. */
function claimBenefitKey(tierId: string, benefit: PreviewTierBenefit, used: Set<string>): string {
  for (let index = 0; ; index += 1) {
    const key = previewTierBenefitKey(tierId, benefit, index);
    if (!used.has(key)) {
      used.add(key);
      return key;
    }
  }
}

function tierComponentLabel(benefit: PreviewTierBenefit, pm: PromotionPreviewMessages, fmt: Intl.NumberFormat, currencyLabel: string): string {
  if (benefit.kind === "percentage") {
    return benefit.percentageBps != null ? `${pm.familyPercentage} · ${fmt.format(benefit.percentageBps / 100)}%` : pm.familyPercentage;
  }
  if (benefit.kind === "fixed") {
    const amount = `${fmt.format(benefit.amountMinor ?? 0)}${currencyLabel ? ` ${currencyLabel}` : ""}`;
    return `${pm.familyFixed} · ${amount}`;
  }
  const title = benefit.giftMeta?.productTitle?.trim() || benefit.giftOfferId || pm.familyGiftProduct;
  return `${pm.familyGiftProduct} · ${title}`;
}

/** One consolidated, ordered enumeration: each reward followed by its tier rows (v2 and legacy). */
function buildRows(campaign: PreviewCampaign, pm: PromotionPreviewMessages, fmt: Intl.NumberFormat, currencyLabel: string): Row[] {
  const rows: Row[] = [];
  for (const { reward } of limitsBenefits(campaign)) {
    rows.push({ key: `reward:${reward.id}`, kind: "reward", reward });
    if (!isTiered(reward)) continue;
    const v2 = previewTierIsV2(reward);
    reward.tiers.forEach((tier, index) => {
      const used = new Set<string>();
      if (v2) {
        const components = previewTierV2Components(tier);
        const entries: Array<{ benefit: PreviewTierBenefit; unitKind: "money" | "count" }> = [
          ...(components.percentage ? [{ benefit: components.percentage, unitKind: "money" as const }] : []),
          ...(components.fixed ? [{ benefit: components.fixed, unitKind: "money" as const }] : []),
          ...components.gifts.map((gift) => ({ benefit: gift, unitKind: "count" as const })),
        ];
        if (entries.length === 0) {
          rows.push({ key: `tier:${reward.id}:${tier.id}:none`, kind: "tier", reward, tier, tierIndex: index, component: null, benefitKey: null, benefitLabel: null, aggregate: false, editable: false, unitKind: "money" });
          return;
        }
        const monetary = entries.filter((entry) => entry.unitKind === "money").length;
        for (const entry of entries) {
          const benefitKey = claimBenefitKey(tier.id, entry.benefit, used);
          rows.push({
            key: `tier:${reward.id}:${tier.id}:${benefitKey}`,
            kind: "tier", reward, tier, tierIndex: index,
            component: entry.benefit, benefitKey,
            benefitLabel: tierComponentLabel(entry.benefit, pm, fmt, currencyLabel),
            aggregate: false, editable: true, unitKind: entry.unitKind,
          });
        }
        if (monetary > 1) {
          rows.push({ key: `tier-agg:${reward.id}:${tier.id}`, kind: "tier", reward, tier, tierIndex: index, component: null, benefitKey: null, benefitLabel: null, aggregate: true, editable: true, unitKind: "money" });
        }
        return;
      }
      // Legacy tier: enumerate its effective components read-only so they are visible, never hidden.
      const legacy = previewTierBenefits(tier);
      if (legacy.length === 0) {
        rows.push({ key: `tier:${reward.id}:${tier.id}:none`, kind: "tier", reward, tier, tierIndex: index, component: null, benefitKey: null, benefitLabel: null, aggregate: false, editable: false, unitKind: "money" });
        return;
      }
      for (const benefit of legacy) {
        const benefitKey = claimBenefitKey(tier.id, benefit, used);
        rows.push({
          key: `tier:${reward.id}:${tier.id}:${benefitKey}`,
          kind: "tier", reward, tier, tierIndex: index,
          component: benefit, benefitKey,
          benefitLabel: tierComponentLabel(benefit, pm, fmt, currencyLabel),
          aggregate: false, editable: false, unitKind: isGiftComponent(benefit) ? "count" : "money",
        });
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

function fieldSlug(value: string): string {
  return value.replace(/[^a-zA-Z0-9_-]/g, "-");
}

function RewardCapCell({
  reward, limits, decimals, currencyLabel, quantityPrecision, invalidCaps, onInvalidCapChange, onPatchReward, onLimits, m, fmt,
}: {
  reward: PreviewReward;
  limits: PreviewLimitsV2;
  decimals: number;
  currencyLabel: string;
  quantityPrecision: number | null;
  invalidCaps: Record<string, string>;
  onInvalidCapChange: (key: string, text: string | null) => void;
  onPatchReward: ApplyReward;
  onLimits: (limits: PreviewLimitsV2) => void;
  m: PromotionLimitsFormMessages;
  fmt: Intl.NumberFormat;
}) {
  const id = `limit-benefit-${reward.id}`;
  if (limitsKindUsesUnitCap(reward.kind)) {
    const value = limitsAuthoredUnitCap(reward);
    const moneyKey = `${reward.id}:money`;
    const precision = quantityPrecision;
    const known = precision !== null && (value === null || previewTierQuantityToScaled(value, precision, true) !== null);
    return <div className="space-y-2">
      {reward.kind === "line-target-price" ? (
        <>
          {reward.design?.specialPriceLegacyCountCap !== undefined ? <p className="text-xs text-muted">
            {m.legacyCountCap}: {reward.design.specialPriceLegacyCountCap === null ? m.noLimit : fmt.format(reward.design.specialPriceLegacyCountCap)}
          </p> : null}
          {known && precision !== null ? <LimitsQuantityInput id={id} label={limitsUnitCapLabel(reward.kind, m)} value={value} testId={`${id}-cap`}
            precision={precision} placeholder={m.noLimit} invalidText={invalidCaps[reward.id] ?? null} errorText={m.countInvalid}
            onInvalidTextChange={(text) => onInvalidCapChange(reward.id, text)}
            onChange={next => onPatchReward(reward.id, current => withUnitCap(current, next, precision))} /> :
            <div className="space-y-1 text-xs" data-testid={`${id}-unavailable`}>
              <p>{limitsUnitCapLabel(reward.kind, m)}: {value === null ? m.noLimit : String(value)}</p>
              <p className="text-muted">{m.unitPrecisionUnavailable}</p>
              {value !== null || invalidCaps[reward.id] != null ? <Button type="button" tone="secondary"
                onClick={() => { onInvalidCapChange(reward.id, null); onPatchReward(reward.id, current => ({ ...current, design: { ...current.design, specialPriceQtyCap: undefined, specialPriceQtyPrecision: undefined } })); }}>{m.noLimit}</Button> : null}
            </div>}
        </>
      ) : <LimitsCountInput id={id} label={limitsUnitCapLabel(reward.kind, m)} value={value} testId={`${id}-cap`}
        placeholder={m.noLimit} invalidText={invalidCaps[reward.id] ?? null} errorText={m.countInvalid}
        onInvalidTextChange={(text) => onInvalidCapChange(reward.id, text)} onChange={next => onPatchReward(reward.id, current => withUnitCap(current, next))} />}
      <LimitMoneyInput id={`${id}-money`} label={m.unitMoney} value={limits.benefitCaps[reward.id]?.amount ?? null}
        testId={`${id}-money-cap`} decimals={decimals} suffix={currencyLabel} placeholder={m.noLimit}
        invalidText={invalidCaps[moneyKey] ?? null} onInvalidTextChange={text => onInvalidCapChange(moneyKey, text)}
        onChange={amount => onLimits(previewSetBenefitCap(limits, reward.id, "money", amount))} />
    </div>;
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
  campaign, limits, currencyLabel, decimals, quantityPrecision = null, invalidCaps, onInvalidCapChange, onPatchReward, onLimits, m, pm, fmt,
}: {
  campaign: PreviewCampaign;
  limits: PreviewLimitsV2;
  currencyLabel: string;
  decimals: number;
  quantityPrecision?: number | null;
  invalidCaps: Record<string, string>;
  onInvalidCapChange: (key: string, text: string | null) => void;
  onPatchReward: ApplyReward;
  onLimits: (limits: PreviewLimitsV2) => void;
  m: PromotionLimitsFormMessages;
  pm: PromotionPreviewMessages;
  fmt: Intl.NumberFormat;
}) {
  const rows = buildRows(campaign, pm, fmt, currencyLabel);
  if (!rows.some((row) => row.kind === "reward")) {
    return <p className="py-2 text-xs text-muted" data-testid="promotion-preview-limits-benefits-empty">{m.benefitNone}</p>;
  }
  const scale = 10 ** decimals;
  return (
    <div className="overflow-x-auto rounded-lg border border-border p-2">
      <table className="w-full min-w-0 table-fixed border-collapse text-sm" data-testid="promotion-preview-limits-benefits">
        <colgroup><col className="w-auto" /><col className="w-24" /><col className="w-64" /></colgroup>
        <thead>
          <tr className="border-b border-border text-xs text-muted">
            <th className="py-1.5 text-start font-medium">{m.benefitColumn}</th>
            <th className="py-1.5 text-start font-medium">{m.unitColumn}</th>
            <th className="py-1.5 text-start font-medium">{m.capColumn}</th>
          </tr>
        </thead>
        {rows.filter((row) => row.kind === "reward").map((parent) => (
          <tbody key={parent.key} className="border-t-2 border-border" data-testid={`limit-benefit-group-${parent.reward.id}`}>
          {rows.filter((row) => row.reward.id === parent.reward.id).map((row) => {
            if (row.kind === "reward") {
              return (
                <tr key={row.key} className={`border-b border-border/60 align-top ${isTiered(row.reward) ? "bg-secondary/40 font-semibold" : ""}`} data-testid={`promotion-preview-limits-row-${row.reward.id}`}>
                  <td className="py-2 pe-2 align-middle text-foreground">{limitsBenefitLabel(row.reward, pm, fmt, currencyLabel)}</td>
                  <td className="py-2 pe-2 align-middle text-xs text-muted">{unitLabelOf(row.reward.kind, m)}</td>
                  <td className="py-2 align-middle">
                    <RewardCapCell reward={row.reward} limits={limits} decimals={decimals} currencyLabel={currencyLabel} quantityPrecision={quantityPrecision}
                      invalidCaps={invalidCaps} onInvalidCapChange={onInvalidCapChange} onPatchReward={onPatchReward}
                      onLimits={onLimits} m={m} fmt={fmt} />
                  </td>
                </tr>
              );
            }
            const tierBasis = previewTierV2Basis(row.reward);
            const title = `${promotionLimitsFormText(m.tierLabel, { n: fmt.format(row.tierIndex + 1) })} · ${tierRangeLabel(row.tier, tierBasis, m, fmt, scale, currencyLabel)}`;
            const fieldId = `limit-tier-${fieldSlug(row.reward.id)}-${fieldSlug(row.tier.id)}-${row.aggregate ? "agg" : fieldSlug(row.benefitKey ?? "ben")}`;
            const invalidKey = `${row.reward.id}:${row.tier.id}:${row.aggregate ? "agg" : row.benefitKey ?? ""}`;
            const capSet: PreviewTierCapSet | undefined = limits.tierCaps[row.reward.id]?.[row.tier.id];
            const value = row.aggregate
              ? previewTierAggregateOf(limits, row.reward.id, row.tier.id)
              : row.benefitKey && row.component
                ? capSet?.benefitCaps[row.benefitKey]?.amount ?? previewTierBenefitCapFor(capSet, row.tier.id, row.component)?.amount ?? null
                : null;
            return (
              <tr key={row.key} className="border-b border-border/40 bg-secondary/20 align-top" data-testid={`promotion-preview-limits-tier-${row.reward.id}-${row.tier.id}`}>
                <td className="border-s-2 border-primary/40 py-2 pe-2 ps-5 align-middle text-xs text-foreground">
                  {title}{row.benefitLabel ? <span className="text-muted"> · {row.benefitLabel}</span> : null}
                </td>
                <td className="py-2 pe-2 align-middle text-xs text-muted">
                  {row.component === null && !row.aggregate ? m.tierNone : row.unitKind === "count" ? m.unitCount : m.unitMoney}
                </td>
                <td className="py-2 align-middle">
                  {row.component === null && !row.aggregate ? (
                    <p className="py-2 text-xs text-muted">{m.tierNone}</p>
                  ) : !row.editable ? (
                    <p className="py-2 text-xs text-muted" title={m.benefitReadonlyHint}>
                      {value === null ? m.benefitNoCap : `${fmt.format(value)} ${row.unitKind === "count" ? m.unitCount : currencyLabel}`.trim()}
                    </p>
                  ) : row.unitKind === "count" ? (
                    <LimitsCountInput
                      id={fieldId} label={row.aggregate ? m.tierAggregate : m.tierBenefitCap} value={value} testId={fieldId}
                      placeholder={m.noLimit} invalidText={invalidCaps[invalidKey] ?? null} errorText={m.countInvalid}
                      onInvalidTextChange={(text) => onInvalidCapChange(invalidKey, text)}
                      onChange={(amount) => onLimits(previewSetTierBenefitCap(limits, row.reward.id, row.tier.id, row.benefitKey!, amount, "count"))} />
                  ) : (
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
        ))}
      </table>
    </div>
  );
}
