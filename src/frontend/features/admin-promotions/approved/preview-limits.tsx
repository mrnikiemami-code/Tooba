"use client";

/**
 * OWNER-LIMITS-FORM-FINAL — the owner limits form (design preview only).
 *
 * Exactly four business sections — بودجه کمپین، محدودیت‌های عمومی، محدودیت مزایا، سقف تعهد
 * تأمین‌کنندگان — over one explicit v2 config. No mock counters, no hand-typed seller, no fake
 * contract row: every control writes the single resolved limit model that the simulator consumes.
 */

import { useMemo, useState } from "react";
import { useApprovedCatalog } from "./catalog-context.tsx";
import { Button, Field, Input } from "../../../design-system";
import { useRegistryLocale } from "../../../lib/i18n/locale-context.tsx";
import {
  promotionLegacyGapText,
  promotionLimitsFormMessagesFor,
  type PromotionLimitsFormMessages,
} from "../../../lib/i18n/promotion-limits-form-messages.ts";
import { promotionPreviewMessagesFor } from "../../../lib/i18n/promotion-preview-messages.ts";
import type { PreviewCampaign } from "./preview-model.ts";
import {
  previewBudgetCapacity,
  previewDefaultLimitsV2,
  previewIsLimitsV2,
  previewLegacyConversionGaps,
  previewResolveLimits,
  previewSeedLimitsV2FromLegacy,
  type PreviewCustomerPeriod,
  type PreviewLimitsV2,
} from "./preview-limits-model.ts";
import { LimitMoneyInput, LimitsCountInput, LimitsSegment } from "./preview-limits-inputs.tsx";
import { previewTierQuantitySupport } from "./preview-tier-v2.ts";
import type { ItemScopeResolutionState } from "./preview-item-scope-resolution.ts";
import { PreviewLimitsBenefits } from "./preview-limits-benefits.tsx";
import { PreviewLimitsFunders } from "./preview-limits-funders.tsx";
import type { ParticipationRosterQuery } from "./preview-funding-participation.tsx";
import type { PreviewEdition } from "./preview-model-final-preview.ts";

const PERIODS: { value: PreviewCustomerPeriod; labelKey: keyof PromotionLimitsFormMessages }[] = [
  { value: "campaign", labelKey: "periodCampaign" },
  { value: "day", labelKey: "periodDay" },
  { value: "week", labelKey: "periodWeek" },
  { value: "month", labelKey: "periodMonth" },
];

export function PreviewLimits({
  campaign, edition, currencyLabel, currencyDecimals = 0, scopeState, eligibleCount = 0, rosterQuery, invalidCaps = {}, onInvalidCapChange, onLimits, onPatchReward, onClaim, onCoupon, onConvertLegacy,
}: {
  campaign: PreviewCampaign;
  edition: PreviewEdition;
  currencyLabel: string;
  currencyDecimals?: number;
  scopeState?: ItemScopeResolutionState;
  eligibleCount?: number;
  rosterQuery?: ParticipationRosterQuery;
  invalidCaps?: Record<string, string>;
  onInvalidCapChange?: (key: string, text: string | null) => void;
  onLimits: (limits: PreviewLimitsV2) => void;
  onPatchReward: (rewardId: string, updater: (reward: import("./preview-model-rewards.ts").PreviewReward) => import("./preview-model-rewards.ts").PreviewReward) => void;
  onClaim: (policy: "auto" | "code") => void;
  onCoupon: (code: string) => void;
  onConvertLegacy: (limits: PreviewLimitsV2) => void;
}) {
  const registry = useRegistryLocale();
  const { operational } = useApprovedCatalog();
  const m = promotionLimitsFormMessagesFor(registry.locale.culture);
  const pm = promotionPreviewMessagesFor(registry.locale.culture);
  const fmt = useMemo(() => new Intl.NumberFormat(registry.locale.culture), [registry.locale.culture]);
  const [gapConfirmed, setGapConfirmed] = useState(false);
  const legacy = !previewIsLimitsV2(campaign.limitsV2);
  const limits = previewIsLimitsV2(campaign.limitsV2) ? campaign.limitsV2 : previewDefaultLimitsV2();
  const patch = (next: Partial<PreviewLimitsV2>) => onLimits({ ...limits, ...next });
  const resolved = previewResolveLimits(campaign);
  const quantitySupport = previewTierQuantitySupport(undefined, scopeState);

  if (legacy) {
    const gaps = previewLegacyConversionGaps(campaign);
    const convert = () => {
      if (gaps.length > 0 && !gapConfirmed) return;
      onConvertLegacy(previewSeedLimitsV2FromLegacy(campaign));
    };
    return (
      <section className="space-y-3" data-testid="promotion-preview-limits">
        <div>
          <h2 className="text-lg font-black text-foreground">{m.formTitle}</h2>
          {!operational ? <p className="mt-1 max-w-3xl text-xs text-muted">{m.formSubtitle}</p> : null}
        </div>
        <div className="rounded-lg border border-border p-3" data-testid="promotion-preview-limits-legacy">
          <p className="text-sm font-medium text-foreground">{m.legacyNotice}</p>
          <p className="mt-1 text-xs text-muted">{m.legacyHint}</p>
          {gaps.length > 0 ? (
            <div className="mt-2 space-y-1" data-testid="promotion-preview-limits-legacy-gaps">
              <p className="text-xs font-medium text-foreground">{m.legacyGapTitle}</p>
              <ul className="list-disc space-y-0.5 ps-4 text-xs text-muted">
                {gaps.map((gap) => <li key={gap}>{promotionLegacyGapText(m, gap)}</li>)}
              </ul>
              <label className="mt-2 flex items-center gap-2 text-xs text-foreground">
                <input type="checkbox" checked={gapConfirmed} data-testid="promotion-preview-limits-legacy-confirm"
                  onChange={(event) => setGapConfirmed(event.target.checked)} />
                {m.legacyGapConfirm}
              </label>
            </div>
          ) : null}
          <Button type="button" tone="secondary" className="mt-2 min-h-9 px-3 text-xs" data-testid="promotion-preview-limits-convert"
            disabled={gaps.length > 0 && !gapConfirmed} onClick={convert}>
            {gaps.length > 0 ? m.legacyGapConfirmButton : m.legacyConvert}
          </Button>
        </div>
      </section>
    );
  }

  const budgetLimited = limits.budget.mode === "limited";
  const periodOptions = PERIODS.map((row) => ({ value: row.value, label: m[row.labelKey] }));
  const orderMoneyId = "limits-order-money";
  const periodId = "limits-customer-period";
  const customerCapLimited = limits.maxUsesPerCustomer !== null;

  return (
    <section className="space-y-5" data-testid="promotion-preview-limits">
      <div>
        <h2 className="text-lg font-black text-foreground">{m.formTitle}</h2>
        {!operational ? <p className="mt-1 max-w-3xl text-xs text-muted">{m.formSubtitle}</p> : null}
      </div>

      {/* 1. بودجهٔ کمپین */}
      <section className="min-w-0 space-y-3 rounded-lg border border-border bg-surface p-3" data-testid="promotion-preview-limits-budget-section" aria-labelledby="limits-budget-heading">
        <h3 id="limits-budget-heading" className="border-b border-border pb-1 text-sm font-bold text-foreground">{m.sectionBudget}</h3>
        <div className="grid gap-3 sm:grid-cols-2 lg:grid-cols-[minmax(0,20rem)_minmax(0,1fr)] lg:items-end">
          <LimitsSegment name="limits-budget-mode" label={m.budgetMode} value={limits.budget.mode}
            options={[{ value: "limited", label: m.limited }, { value: "unlimited", label: m.unlimited }]}
            testId="promotion-preview-limits-budget-mode"
            onChange={(mode) => patch({ budget: { mode, capMinor: limits.budget.capMinor } })} />
          {budgetLimited ? (
            <LimitMoneyInput id="limits-budget-amount" label={m.budgetAmount} testId="promotion-preview-limits-budget-input"
              value={limits.budget.capMinor} decimals={currencyDecimals} suffix={currencyLabel} placeholder={m.budgetEnterAmount}
              invalidText={invalidCaps["budget"] ?? null} onInvalidTextChange={(text) => onInvalidCapChange?.("budget", text)}
              onChange={(amount) => patch({ budget: { mode: "limited", capMinor: amount } })} />
          ) : <p className="self-center text-xs text-muted">{m.budgetCapHint}</p>}
        </div>
        <p className="text-[11px] text-muted">{m.budgetScopeNote}</p>
        {!operational ? <p className="text-[11px] text-muted tabular-nums" data-testid="promotion-preview-limits-budget-remaining">
          {m.budgetRemaining}: {(() => {
            const capacity = previewBudgetCapacity(resolved);
            return budgetLimited && limits.budget.capMinor === null ? m.budgetBlank : capacity === null ? m.budgetNotModeled : fmt.format(capacity) + (currencyLabel ? ` ${currencyLabel}` : "");
          })()}
        </p> : null}
      </section>

      {/* 2. محدودیت‌های عمومی */}
      <section className="min-w-0 space-y-3 rounded-lg border border-border bg-surface p-3" data-testid="promotion-preview-limits-general-section" aria-labelledby="limits-general-heading">
        <h3 id="limits-general-heading" className="border-b border-border pb-1 text-sm font-bold text-foreground">{m.sectionGeneral}</h3>
        <div className="grid gap-3 sm:grid-cols-2 lg:grid-cols-4">
          <LimitsCountInput id="limits-max-orders" label={m.maxOrders} value={limits.maxOrders} testId="promotion-preview-limits-max-orders"
            placeholder={m.noLimit} invalidText={invalidCaps["max-orders"] ?? null} errorText={m.countInvalid}
            onInvalidTextChange={(text) => onInvalidCapChange?.("max-orders", text)} onChange={(value) => patch({ maxOrders: value })} />
          <LimitsCountInput id="limits-max-uses" label={m.maxUsesPerCustomer} value={limits.maxUsesPerCustomer} testId="promotion-preview-limits-max-uses"
            placeholder={m.noLimit} invalidText={invalidCaps["max-uses"] ?? null} errorText={m.countInvalid}
            onInvalidTextChange={(text) => onInvalidCapChange?.("max-uses", text)} onChange={(value) => patch({ maxUsesPerCustomer: value })} />
          {customerCapLimited ? <LimitsSegment name={periodId} label={m.perCustomerPeriod} value={limits.perCustomerPeriod} options={periodOptions}
            testId="promotion-preview-limits-customer-period" onChange={(period) => patch({ perCustomerPeriod: period })} /> : null}
          {customerCapLimited && limits.perCustomerPeriod !== "campaign" ? (
            <p className="text-[11px] leading-5 text-muted sm:col-span-2 lg:col-span-4" data-testid="promotion-preview-limits-period-help">
              {m.periodHelpExample}
            </p>
          ) : null}
          <LimitMoneyInput id={orderMoneyId} label={m.maxOrderMoney} value={limits.maxMonetaryPerOrderMinor} testId="promotion-preview-limits-order-money"
            decimals={currencyDecimals} suffix={currencyLabel} placeholder={m.noLimit} invalidText={invalidCaps["order-money"] ?? null}
            onInvalidTextChange={(text) => onInvalidCapChange?.("order-money", text)} onChange={(amount) => patch({ maxMonetaryPerOrderMinor: amount })} />
        </div>

        {/* R03 — compact "نحوهٔ استفاده" claim/coupon sub-row inside the general section. */}
        <div className="grid gap-3 rounded-lg bg-secondary/40 p-2 sm:grid-cols-[minmax(0,16rem)_minmax(0,1fr)] sm:items-end" data-testid="promotion-preview-limits-usage">
          <LimitsSegment name="limits-claim" label={m.usageHow} value={campaign.claimPolicy}
            options={[{ value: "auto", label: m.claimAuto }, { value: "code", label: m.claimCode }]}
            testId="promotion-preview-limits-claim" onChange={(claimPolicy) => { if (claimPolicy !== campaign.claimPolicy) onClaim(claimPolicy); }} />
          {campaign.claimPolicy === "code" ? (
            <Field id="limits-coupon" label={m.couponCode}>
              <Input value={campaign.couponCode ?? ""} dir="ltr" placeholder={m.couponPlaceholder} data-testid="promotion-preview-limits-coupon"
                onChange={(event) => onCoupon(event.target.value.trim().toUpperCase())} />
            </Field>
          ) : null}
        </div>
      </section>

      {/* 3. محدودیت مزایا */}
      <section className="min-w-0 space-y-3 rounded-lg border border-border bg-surface p-3" data-testid="promotion-preview-limits-benefit-section" aria-labelledby="limits-benefit-heading">
        <h3 id="limits-benefit-heading" className="border-b border-border pb-1 text-sm font-bold text-foreground">{m.sectionBenefit}</h3>
        <PreviewLimitsBenefits campaign={campaign} limits={limits} currencyLabel={currencyLabel} decimals={currencyDecimals}
          quantityPrecision={quantitySupport.status === "authoritative" ? quantitySupport.precision : null}
          invalidCaps={invalidCaps} onInvalidCapChange={(key, text) => onInvalidCapChange?.(key, text)}
          onPatchReward={onPatchReward} onLimits={onLimits} m={m} pm={pm} fmt={fmt} />
      </section>

      {/* 4. سقف تعهد تأمین‌کنندگان */}
      <section className="min-w-0 space-y-3 rounded-lg border border-border bg-surface p-3" data-testid="promotion-preview-limits-funder-section" aria-labelledby="limits-funder-heading">
        <h3 id="limits-funder-heading" className="border-b border-border pb-1 text-sm font-bold text-foreground">{m.sectionFunder}</h3>
        <PreviewLimitsFunders campaign={campaign} edition={edition} culture={registry.locale.culture} direction={registry.locale.direction}
          limits={limits} currencyLabel={currencyLabel} decimals={currencyDecimals} eligibleCount={eligibleCount}
          rosterQuery={rosterQuery} invalidCaps={invalidCaps} onInvalidCapChange={onInvalidCapChange}
          onLimits={onLimits} m={m} fmt={fmt} />
      </section>

      {Object.keys(invalidCaps).length > 0 ? <p className="text-[11px] text-danger" data-testid="promotion-preview-limits-errors">{m.invalidLimits}</p> : null}

      {!operational ? <p className="text-[11px] text-muted">{m.previewOnly}</p> : null}
    </section>
  );
}

