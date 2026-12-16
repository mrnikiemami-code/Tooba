"use client";

/**
 * TOOBA-S11-A FINAL UI PREVIEW — Limits tab (design only).
 * Single source for budget and usage caps; seller/funder campaign limits vs read-only contractual
 * limits; limit-exceeded examples. No eligibility conditions and no real counters/reservations.
 */

import { Badge, Button, Checkbox, Field, Input, MoneyInput, Select } from "../../../../design-system";
import { useRegistryLocale } from "../../../../lib/i18n/locale-context.tsx";
import { promotionPreviewMessagesFor } from "../../../../lib/i18n/promotion-preview-messages.ts";
import type { PreviewCampaign, PreviewClaimPolicy, PreviewLocale } from "./preview-model.ts";
import {
  PREVIEW_LIMIT_EXCESS_CASES, previewBudgetAvailable, previewDefaultFinalLimits, previewFinalLimitIssues,
  type PreviewFinalLimits,
} from "./preview-model-final-preview.ts";
import type { PreviewMessages } from "./preview-i18n.ts";

const money = (minor: number, currency: string, culture: string) =>
  `${new Intl.NumberFormat(culture).format(Math.round(minor))} ${currency}`;

function NullableNumber({ id, label, value, onChange, hint }: {
  id: string; label: string; value: number | null; onChange: (value: number | null) => void; hint?: string;
}) {
  const registry = useRegistryLocale();
  const m = promotionPreviewMessagesFor(registry.locale.culture);
  return (
    <Field id={id} label={label} hint={value === null ? m.limitsNone : value === 0 ? m.limitsZero : hint ?? m.limitsAsOf}>
      <Input type="number" inputMode="numeric" min={0} step={1} dir="ltr" placeholder={m.dash}
        value={value === null ? "" : String(value)}
        onChange={(event) => {
          const trimmed = event.target.value.trim();
          if (trimmed === "") return onChange(null);
          const parsed = Number(trimmed);
          onChange(Number.isFinite(parsed) && parsed >= 0 ? Math.round(parsed) : null);
        }} />
    </Field>
  );
}

export function PreviewLimits({
  campaign, currency, currencyLabel, currencyDecimals = 0, locale, messages, onLimits, onClaim, onRewards, invalidCaps = {}, onInvalidCapChange,
}: {
  campaign: PreviewCampaign;
  currency: string;
  currencyLabel: string;
  currencyDecimals?: number;
  invalidCaps?: Record<string, string>;
  onInvalidCapChange?: (rewardId: string, text: string | null) => void;
  locale: PreviewLocale;
  messages: PreviewMessages;
  onLimits: (limits: PreviewFinalLimits) => void;
  onRewards: (rewards: PreviewCampaign["rewards"]) => void;
  onClaim: (patch: Partial<Pick<PreviewCampaign, "claimPolicy" | "couponCode">>) => void;
}) {
  const registry = useRegistryLocale();
  const m = promotionPreviewMessagesFor(registry.locale.culture);
  const limits = campaign.finalLimits ?? previewDefaultFinalLimits();
  const issues = previewFinalLimitIssues(limits);
  const patch = (next: Partial<PreviewFinalLimits>) => onLimits({ ...limits, ...next });
  const available = previewBudgetAvailable(limits);

  return (
    <section className="space-y-3" data-testid="promotion-preview-limits">
      <div>
        <h2 className="text-lg font-black text-foreground">{m.limitsBudgetTitle}</h2>
        <p className="mt-1 max-w-3xl text-xs text-muted">{m.sampleNote} · {m.limitsNoConditions}</p>
      </div>

      <div className="rounded-lg border border-border p-2" data-testid="promotion-preview-limits-budget">
        <div className="grid gap-2 sm:grid-cols-4">
          <Field id="limit-budget-mode" label={m.limitsBudgetTitle}>
            <Select value={limits.budgetMode} onChange={(event) => patch({ budgetMode: event.target.value as "limited" | "unlimited" })}>
              <option value="limited">{m.limitsLimited}</option>
              <option value="unlimited">{m.limitsUnlimited}</option>
            </Select>
          </Field>
          {limits.budgetMode === "limited" ? (
            <Field id="limit-budget-amount" label={m.amountValue} hint={m.limitsEmptyNotUnlimited}>
              <Input type="number" inputMode="numeric" min={0} step={100000} dir="ltr" data-testid="promotion-preview-limits-budget-input" value={limits.budgetMinor === null ? "" : String(limits.budgetMinor)}
                placeholder={m.dash}
                onChange={(event) => {
                  const trimmed = event.target.value.trim();
                  patch({ budgetMinor: trimmed === "" ? null : Math.max(0, Number(trimmed) || 0) });
                }} />
            </Field>
          ) : <p className="self-end pb-2 text-[11px] text-muted">{m.limitsUnlimited} · {m.limitsEmptyNotUnlimited}</p>}
          <Field id="limit-budget-period" label={m.limitsPeriod}>
            <Select value={limits.budgetPeriod} onChange={(event) => patch({ budgetPeriod: event.target.value as PreviewFinalLimits["budgetPeriod"] })}>
              <option value="campaign">{m.limitsBudgetTitle}</option>
              <option value="month">{m.limitsPerCustomer}</option>
              <option value="day">{m.limitsCustomerPeriod}</option>
            </Select>
          </Field>
          <p className="self-end pb-2 text-[11px] font-bold text-foreground">{currency} · as-of {limits.asOf.slice(0, 10)}</p>
        </div>
        <div className="mt-2 grid gap-1 text-[11px] text-muted sm:grid-cols-5" data-testid="promotion-preview-limits-budget-status">
          <p>{m.limitsReserved}: <span className="font-bold text-foreground">{money(limits.reservedMinor, currency, registry.locale.culture)}</span></p>
          <p>{m.limitsConsumed}: <span className="font-bold text-foreground">{money(limits.consumedMinor, currency, registry.locale.culture)}</span></p>
          <p>{m.limitsAvailable}: <span className="font-bold text-foreground">{available === null ? m.limitsUnlimited : money(available, currency, registry.locale.culture)}</span></p>
          <p>{m.limitsReleased}: <span className="font-bold text-foreground">{money(limits.releasedMinor, currency, registry.locale.culture)}</span></p>
          <p>{m.sampleNote}</p>
        </div>
        {issues.includes("budget-empty") ? <p className="mt-1 text-[11px] text-danger">{m.limitsEmptyNotUnlimited}</p> : null}
      </div>

      <div className="grid gap-2 sm:grid-cols-2" data-testid="promotion-preview-limits-caps">
        <div className="rounded-lg border border-border p-2">
          <p className="text-[11px] font-bold text-foreground">{m.limitsCapsTitle}</p>
          <div className="mt-1 grid gap-2">
            <NullableNumber id="limits-total" label={m.limitsTotalUsage} value={limits.totalCap} onChange={(totalCap) => patch({ totalCap })} />
            <NullableNumber id="limits-customer" label={m.limitsPerCustomer} value={limits.perCustomerCap} onChange={(perCustomerCap) => patch({ perCustomerCap })} />
            <Field id="limits-customer-period" label={m.limitsCustomerPeriod}>
              <Select value={limits.perCustomerPeriod} onChange={(event) => patch({ perCustomerPeriod: event.target.value as PreviewFinalLimits["perCustomerPeriod"] })}>
                <option value="order">{m.limitsTotalUsage}</option>
                <option value="day">{m.limitsAsOf}</option>
                <option value="month">{m.limitsPerCustomer}</option>
                <option value="campaign">{m.limitsBudgetTitle}</option>
              </Select>
            </Field>
            <NullableNumber id="limits-amount" label={m.limitsBenefitAmount} value={limits.benefitAmountCapMinor} onChange={(benefitAmountCapMinor) => patch({ benefitAmountCapMinor })} />
            <NullableNumber id="limits-reward-qty" label={m.limitsRewardQty} value={limits.rewardQtyCap} onChange={(rewardQtyCap) => patch({ rewardQtyCap })} />
          </div>
        </div>

        <div className="rounded-lg border border-border p-2" data-testid="promotion-preview-limits-seller">
          <p className="text-[11px] font-bold text-foreground">{m.limitsSellerTitle}</p>
          <p className="mt-1 text-[10px] text-muted">{m.limitsSellerCampaign}</p>
          {limits.sellerLimits.map((row) => (
            <div key={row.id} className="mt-1 grid gap-1 sm:grid-cols-3" data-testid={`limits-seller-row-${row.id}`}>
              <Input value={row.target} dir="ltr" onChange={(event) => patch({ sellerLimits: limits.sellerLimits.map((item) => item.id === row.id ? { ...item, target: event.target.value } : item) })} />
              <Input type="number" inputMode="numeric" min={0} step={100000} dir="ltr" value={row.cap === null ? "" : String(row.cap)}
                onChange={(event) => patch({ sellerLimits: limits.sellerLimits.map((item) => item.id === row.id ? { ...item, cap: event.target.value.trim() === "" ? null : Math.max(0, Number(event.target.value) || 0) } : item) })} />
              <Button type="button" tone="ghost" className="px-2 text-[10px] text-danger" onClick={() => patch({ sellerLimits: limits.sellerLimits.filter((item) => item.id !== row.id) })}>{m.remove}</Button>
            </div>
          ))}
          <Button type="button" tone="secondary" className="mt-1 min-h-8 px-2 text-[10px]"
            onClick={() => patch({ sellerLimits: [...limits.sellerLimits, { id: `sl-${limits.sellerLimits.length + 1}`, target: "seller-1", cap: 1_000_000, period: "month" }] })}>
            {m.add}
          </Button>
          <div className="mt-2 rounded-lg border border-dashed border-border p-1.5" data-testid="promotion-preview-limits-contract">
            <p className="text-[10px] text-muted">{m.limitsSellerContract} · {m.limitsContractSource}</p>
            <p className="text-[11px] text-foreground">seller-1 · 3,000,000 · {m.limitsAsOf}</p>
            <p className="text-[10px] text-muted">{m.pendingPolicy}</p>
          </div>
        </div>
      </div>

      {campaign.rewards.some(reward => reward.kind === "line-percentage" || reward.kind === "cart-percentage" || reward.kind === "line-fixed" || reward.kind === "line-target-price" || reward.kind === "bundle-price") ? (
        <div className="rounded-lg border border-border p-3 space-y-2" data-testid="promotion-preview-benefit-limits">
          <h3 className="text-sm font-bold">{m.limitsIndividualBenefits}</h3>
          {campaign.rewards.map(reward => {
            const fmt = new Intl.NumberFormat(registry.locale.culture);
            if (reward.kind === "line-target-price" || reward.kind === "bundle-price") {
              const authored = reward.design?.specialPriceQtyCap;
              const legacyOneTime = reward.kind === "bundle-price" && authored === undefined && reward.design?.repeatEnabled !== true;
              const legacyRepeat = reward.kind === "bundle-price" && authored === undefined && reward.design?.repeatEnabled === true;
              const cap = authored !== undefined ? authored : legacyRepeat ? (reward.design?.repeatCap ?? null) : legacyOneTime ? 1 : null;
              const selectedCount = reward.design?.offerSelection?.memberCount ?? reward.design?.offerPrices?.length ?? 0;
              const title = reward.kind === "line-target-price"
                ? `${m.familySetPrice} — ${m.spUnit} · ${fmt.format(selectedCount)}`
                : `${m.familySetPrice} — ${m.spBundle} · ${fmt.format(reward.priceMinor)} ${currencyLabel}`;
              return (
                <div key={reward.id} className="grid items-center gap-2 rounded-lg border border-border p-2 sm:grid-cols-2">
                  <span className="text-sm font-medium">{title}</span>
                  <Field id={`benefit-qty-cap-${reward.id}`} label={reward.kind === "line-target-price" ? m.limitsSpecialPriceUnits : m.limitsSpecialPriceBundles}>
                    <Input type="text" inputMode="numeric" dir={registry.locale.direction} className="!text-start" data-testid={`benefit-qty-cap-${reward.id}`}
                      value={cap == null ? "" : String(cap)} placeholder={m.limitsNone}
                      onChange={event => {
                        const raw = event.target.value.replace(/[۰-۹]/g, digit => String("۰۱۲۳۴۵۶۷۸۹".indexOf(digit))).replace(/[٠-٩]/g, digit => String("٠١٢٣٤٥٦٧٨٩".indexOf(digit)));
                        if (!/^\d*$/.test(raw)) return;
                        const value = raw === "" ? null : Number(raw);
                        if (value !== null && (!Number.isSafeInteger(value) || value <= 0)) return;
                        onRewards(campaign.rewards.map(row => row.id === reward.id ? { ...reward, design: { ...reward.design, specialPriceQtyCap: value } } : row));
                      }} />
                  </Field>
                </div>
              );
            }
            if (reward.kind !== "line-percentage" && reward.kind !== "cart-percentage" && reward.kind !== "line-fixed") return null;
            const title = reward.kind === "line-fixed" ? `${m.familyFixed} — ${fmt.format(reward.amountMinor)} ${currencyLabel}` : `${m.familyPercentage} — ${fmt.format(reward.percentageBps / 100)}%`;
            return (
              <div key={reward.id} className="grid items-center gap-2 rounded-lg border border-border p-2 sm:grid-cols-2">
                <span className="text-sm font-medium">{title}</span>
                <Field id={`benefit-limit-${reward.id}`} label={m.limitsIndividualDiscountCap}>
                                    <MoneyInput value={reward.capMinor} culture={registry.locale.culture} decimalPlaces={currencyDecimals} testId={`benefit-limit-cap-${reward.id}`}
                    placeholder={m.limitsNone} suffix={currencyLabel || undefined}
                    invalidText={invalidCaps[reward.id] ?? null}
                    onInvalidTextChange={(text) => onInvalidCapChange?.(reward.id, text)}
                    onChange={(value, valid) => { if (!valid) return; onRewards(campaign.rewards.map(row => row.id === reward.id ? { ...reward, capMinor: value } : row)); }} />
                </Field>
              </div>
            );
          })}
        </div>
      ) : null}

      {campaign.rewards.some(reward => (reward.kind === "line-fixed" || reward.kind === "cart-fixed") && ((reward.design?.fixedMode === "combination") || (reward.design?.fixedMode === undefined && reward.design?.amountBasis !== "per-unit" && reward.design?.repeatEnabled === true))) ? (
        <div className="rounded-lg border border-border p-3 space-y-2" data-testid="promotion-preview-fixed-repeat-limits">
          <h3 className="text-sm font-bold">{m.fixedRepeatLimitsTitle}</h3>
          {campaign.rewards.map(reward => {
            if ((reward.kind !== "line-fixed" && reward.kind !== "cart-fixed")) return null;
            const comboMode = reward.design?.fixedMode === "combination";
            const legacyAggregate = reward.design?.fixedMode === undefined && reward.design?.amountBasis !== "per-unit" && reward.design?.repeatEnabled === true;
            if (!comboMode && !legacyAggregate) return null;
            const fmt = new Intl.NumberFormat(registry.locale.culture);
            return (
              <div key={reward.id} className="grid items-center gap-2 rounded-lg border border-border p-2 sm:grid-cols-2">
                <span className="text-sm font-medium">{m.familyFixed} — {fmt.format(reward.amountMinor)} {currencyLabel}</span>
                <Field id={`benefit-repeat-limit-${reward.id}`} label={m.fixedRepeatLimitPerOrder}>
                  <Input type="text" inputMode="numeric" dir={registry.locale.direction} className="!text-start"
                    data-testid={`benefit-repeat-limit-${reward.id}`} value={reward.design?.repeatCap == null ? "" : String(reward.design.repeatCap)} placeholder={m.limitsNone}
                    onChange={event => {
                      const raw = event.target.value.replace(/[۰-۹]/g, digit => String("۰۱۲۳۴۵۶۷۸۹".indexOf(digit))).replace(/[٠-٩]/g, digit => String("٠١٢٣٤٥٦٧٨٩".indexOf(digit)));
                      if (!/^\d*$/.test(raw)) return;
                      const value = raw === "" ? null : Number(raw);
                      if (value !== null && (!Number.isSafeInteger(value) || value <= 0)) return;
                      onRewards(campaign.rewards.map(row => row.id === reward.id ? { ...reward, design: { ...reward.design, repeatCap: value } } : row));
                    }} />
                </Field>
              </div>
            );
          })}
        </div>
      ) : null}

      <div className="rounded-lg border border-border p-2" data-testid="promotion-preview-limits-exceeded">
        <div className="flex flex-wrap items-center justify-between gap-2">
          <p className="text-[11px] font-bold text-foreground">{m.limitsExceededTitle}</p>
          <Field id="limits-behavior" label={m.limitsExceededTitle}>
            <Select value={limits.behavior} data-testid="promotion-preview-limits-behavior" onChange={(event) => patch({ behavior: event.target.value as "reject" | "partial" })}>
              <option value="reject">{m.limitsReject}</option>
              <option value="partial">{m.limitsPartial}</option>
            </Select>
          </Field>
        </div>
        <div className="mt-1 grid gap-1 sm:grid-cols-2">
          {PREVIEW_LIMIT_EXCESS_CASES.map((row) => (
            <div key={row.id} className="flex items-center justify-between gap-2 rounded-lg bg-secondary/30 px-2 py-1 text-[11px]">
              <span className="text-muted">{m[row.titleKey as keyof typeof m]}</span>
              <Badge tone={row.outcome === "reject" ? "warning" : "info"}>{row.outcome === "reject" ? m.limitsReject : m.limitsPartial}</Badge>
            </div>
          ))}
        </div>
        <p className="mt-1 text-[11px] text-warning">{m.limitsPolicyPending}</p>
      </div>

      <div className="rounded-lg border border-border p-2" data-testid="promotion-preview-limits-claim">
        <p className="text-[11px] font-bold text-foreground">{messages.claimPolicyLabel}</p>
        <div className="mt-1 grid gap-2 sm:grid-cols-2">
          <Field id="limits-claim-policy" label={messages.claimPolicyLabel}>
            <Select value={campaign.claimPolicy} onChange={(event) => onClaim({ claimPolicy: event.target.value as PreviewClaimPolicy })}>
              <option value="auto">{messages.claimAuto}</option>
              <option value="code">{messages.claimCode}</option>
            </Select>
          </Field>
          {campaign.claimPolicy === "code" ? (
            <Field id="limits-coupon" label={messages.couponBinding} hint={messages.gatedCoupon}>
              <Input value={campaign.couponCode ?? ""} dir="ltr" placeholder={messages.couponBindingPlaceholder}
                onChange={(event) => onClaim({ couponCode: event.target.value.trim().toUpperCase() || null })} />
            </Field>
          ) : null}
        </div>
        <p className="mt-1 text-[10px] text-muted">{messages.gatedBadge} · {messages.claimPolicyLabel}</p>
      </div>
    </section>
  );
}
