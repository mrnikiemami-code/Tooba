"use client";
import { previewParseTierQuantityInput } from "./preview-tier-v2.ts";

/** OWNER-LIMITS-FORM-FINAL — shared inputs for the four-section limits form (design preview only). */

import { useMemo } from "react";
import { Field, Input, MoneyInput } from "../../../design-system";
import { useRegistryLocale } from "../../../lib/i18n/locale-context.tsx";
import type { PromotionPreviewMessages } from "../../../lib/i18n/promotion-preview-messages.ts";
import type { PreviewCampaign, PreviewRule } from "./preview-model-campaign.ts";
import { previewCampaignRules } from "./preview-model-campaign.ts";
import type { PreviewReward, PreviewRewardKind } from "./preview-model-rewards.ts";
import { previewGiftMode } from "./preview-model-rewards.ts";
import type { PreviewTierBenefit, PreviewTierRow } from "./preview-model-tiers.ts";
import { previewTierBenefits } from "./preview-model-tiers.ts";

const PERSIAN_DIGITS = "۰۱۲۳۴۵۶۷۸۹";
const ARABIC_DIGITS = "٠١٢٣٤٥٦٧٨٩";

export type LimitsCountParse = { status: "empty" } | { status: "valid"; value: number } | { status: "invalid" };

/** Registry digits + plain ASCII only; no float/saturation fallback. Empty is a distinct state. */
export function parseLimitsCount(text: string): LimitsCountParse {
  const normalized = text
    .replace(/[۰-۹]/g, (digit) => String(PERSIAN_DIGITS.indexOf(digit)))
    .replace(/[٠-٩]/g, (digit) => String(ARABIC_DIGITS.indexOf(digit)))
    .trim();
  if (normalized === "") return { status: "empty" };
  if (!/^\d+$/.test(normalized)) return { status: "invalid" };
  const parsed = Number(normalized);
  return Number.isSafeInteger(parsed) ? { status: "valid", value: parsed } : { status: "invalid" };
}

/** Money cap bound to the reward's own authoritative amount; malformed text stays visible and blocking. */
export function LimitMoneyInput({ id, label, value, testId, decimals, suffix, placeholder, invalidText, onInvalidTextChange, onChange }: {
  id: string; label: string; value: number | null | undefined; testId: string; decimals: number; suffix?: string;
  placeholder: string; invalidText?: string | null; onInvalidTextChange?: (text: string | null) => void;
  onChange: (value: number | null) => void;
}) {
  const registry = useRegistryLocale();
  return (
    <Field id={id} label={label}>
      <MoneyInput value={value ?? null} culture={registry.locale.culture} decimalPlaces={decimals} testId={testId}
        ariaLabel={label} placeholder={placeholder} suffix={suffix || undefined}
        invalidText={invalidText ?? null} onInvalidTextChange={onInvalidTextChange}
        onChange={(next, valid) => { if (valid) onChange(next); }} />
    </Field>
  );
}

/** Physical quantity cap uses the same exact decimal parser as tier boundaries, with explicit zero allowed. */
export function LimitsQuantityInput({ id, label, value, testId, placeholder, precision, invalidText, onInvalidTextChange, errorText, onChange }: {
  id: string; label: string; value: number | null; testId: string; placeholder: string; precision: number;
  invalidText: string | null; onInvalidTextChange: (text: string | null) => void; errorText: string;
  onChange: (value: number | null) => void;
}) {
  const registry = useRegistryLocale();
  return (
    <Field id={id} label={label}>
      <MoneyInput value={value} culture={registry.locale.culture} decimalPlaces={precision} testId={testId}
        ariaLabel={label} placeholder={placeholder} invalidText={invalidText} onInvalidTextChange={onInvalidTextChange}
        onChange={(_next, valid, canonical) => {
          if (!valid) return;
          const parsed = previewParseTierQuantityInput(canonical, precision, true);
          if (parsed.kind === "empty" || parsed.kind === "valid") {
            onInvalidTextChange(null);
            onChange(parsed.kind === "valid" ? parsed.value : null);
          } else onInvalidTextChange(canonical);
        }} />
      {invalidText !== null ? <p className="mt-1 text-xs text-danger">{errorText}</p> : null}
    </Field>
  );
}

/** Non-negative integer count; empty means "no limit". Emits only safe integers, keeps raw text meanwhile. */
export function LimitsCountInput({ id, label, value, testId, placeholder, invalidText, onInvalidTextChange, errorText, onChange }: {
  id: string; label: string; value: number | null; testId: string; placeholder: string;
  invalidText: string | null; onInvalidTextChange: (text: string | null) => void; errorText: string;
  onChange: (value: number | null) => void;
}) {
  const registry = useRegistryLocale();
  const format = useMemo(() => new Intl.NumberFormat(registry.locale.culture, { useGrouping: false }), [registry.locale.culture]);
  return (
    <Field id={id} label={label}>
      <Input type="text" inputMode="numeric" dir="ltr" className="!text-center tabular-nums" data-testid={testId} placeholder={placeholder}
        aria-invalid={invalidText !== null || undefined}
        value={invalidText ?? (value === null ? "" : format.format(value))}
        onChange={(event) => {
          const text = event.target.value;
          const parsed = parseLimitsCount(text);
          onInvalidTextChange(parsed.status === "invalid" ? text : null);
          if (parsed.status === "empty") onChange(null);
          else if (parsed.status === "valid") onChange(parsed.value);
        }} />
      {invalidText !== null ? <p className="mt-1 text-xs text-danger">{errorText}</p> : null}
    </Field>
  );
}

const segmentClass = (active: boolean) => "relative flex min-h-9 cursor-pointer items-center justify-center rounded-lg px-2 py-1.5 text-center text-xs transition-colors focus-within:ring-2 focus-within:ring-primary " + (active ? "bg-surface text-primary font-semibold shadow-sm" : "text-muted hover:text-foreground");

/** Existing segmented radio pattern (never a giant native select) for binary/multi choices. */
export function LimitsSegment<T extends string>({ name, label, value, options, testId, onChange }: {
  name: string; label: string; value: T; options: readonly { value: T; label: string }[]; testId: string;
  onChange: (value: T) => void;
}) {
  return (
    <fieldset className="min-w-0">
      <legend className="mb-1.5 text-xs font-medium">{label}</legend>
      <div role="radiogroup" aria-label={label} data-testid={testId}
        className={"grid rounded-xl border border-border bg-secondary/40 p-1 " + (options.length === 2 ? "grid-cols-2" : options.length === 3 ? "grid-cols-3" : "grid-cols-4")}>
        {options.map((option) => (
          <label key={option.value} className={segmentClass(value === option.value)}>
            <input className="sr-only" type="radio" name={name} checked={value === option.value}
              data-testid={`${testId}-${option.value}`} onChange={() => onChange(option.value)} />
            {option.label}
          </label>
        ))}
      </div>
    </fieldset>
  );
}

/** Human family label for a reward, reusing the accepted preview vocabulary. */
export function limitsBenefitLabel(reward: PreviewReward, m: PromotionPreviewMessages, fmt: Intl.NumberFormat, currencyLabel = ""): string {
  const money = (minor: number) => `${fmt.format(minor)}${currencyLabel ? ` ${currencyLabel}` : ""}`;
  switch (reward.kind) {
    case "line-percentage":
    case "cart-percentage":
      return `${m.familyPercentage} — ${fmt.format(reward.percentageBps / 100)}%`;
    case "line-fixed":
    case "cart-fixed":
      return `${m.familyFixed} — ${money(reward.amountMinor)}`;
    case "quantity-tier":
    case "spend-tier":
      return m.familyTiered;
    case "line-target-price":
    case "bundle-price":
      return m.familySetPrice;
    case "gift-line": {
      const mode = previewGiftMode(reward);
      return mode === "pack" ? m.familyGiftBundle : mode === "choice" ? m.familyGiftChoice : m.familyGiftProduct;
    }
    case "shipping":
      return m.familyShipping;
    case "deferred-credit":
      return m.familyCashback;
    case "loyalty-points":
      return m.familyLoyalty;
    case "nth-item":
      return `${m.familyPercentage} — ${fmt.format(reward.percentageBps / 100)}%`;
    case "referral":
      return m.familyFixed;
  }
}

/** Every authored benefit across all rules, with its owning rule for stable identity. */
export function limitsBenefits(campaign: PreviewCampaign): Array<{ rule: PreviewRule; reward: PreviewReward }> {
  return previewCampaignRules(campaign).flatMap((rule) => rule.rewards.map((reward) => ({ rule, reward })));
}

/** Tier rows of a tiered reward, in defined sequence. */
export function limitsTiers(reward: PreviewReward): PreviewTierRow[] {
  return reward.kind === "quantity-tier" || reward.kind === "spend-tier" ? reward.tiers : [];
}

export function limitsTierBenefits(tier: PreviewTierRow): PreviewTierBenefit[] {
  return previewTierBenefits(tier);
}

/** Money-cap field names differ by family; the authoritative store is the existing accepted field. */
export function limitsKindUsesMoneyCap(kind: PreviewRewardKind): boolean {
  return kind !== "line-target-price" && kind !== "bundle-price" && kind !== "gift-line" && kind !== "loyalty-points";
}

export function limitsKindUsesUnitCap(kind: PreviewRewardKind): boolean {
  return kind === "line-target-price" || kind === "bundle-price";
}

export function limitsKindUsesGiftCap(kind: PreviewRewardKind): boolean {
  return kind === "gift-line";
}

export function limitsKindUsesPointsCap(kind: PreviewRewardKind): boolean {
  return kind === "loyalty-points";
}

/** The authoritative authored money cap of a reward, if that family stores one. */
export function limitsAuthoredMoneyCap(reward: PreviewReward): number | null | undefined {
  switch (reward.kind) {
    case "line-percentage":
    case "cart-percentage":
      return reward.capMinor;
    case "line-fixed":
      return reward.capMinor ?? null;
    case "deferred-credit":
      return reward.design?.creditVersion === 2 ? reward.design.creditCapMinor ?? null : undefined;
    default:
      return undefined;
  }
}

/** Max special-priced units / complete bundles, inclusive of accepted legacy semantics. */
export function limitsAuthoredUnitCap(reward: PreviewReward): number | null {
  if (reward.kind !== "line-target-price" && reward.kind !== "bundle-price") return null;
  const authored = reward.design?.specialPriceQtyCap;
  if (authored !== undefined) return authored;
  if (reward.kind === "bundle-price") {
    if (reward.design?.repeatEnabled === true) return reward.design?.repeatCap ?? null;
    return 1;
  }
  return null;
}

/** Whole gift applications; the accepted `repeatCap` is the single authoring field for repetition. */
export function limitsAuthoredGiftCap(reward: PreviewReward): number | null {
  if (reward.kind !== "gift-line") return null;
  if (reward.design?.giftVersion === 2 && reward.design?.repeatEnabled === true) return reward.design?.repeatCap ?? null;
  return 1;
}

export function limitsGiftCapEditable(reward: PreviewReward): boolean {
  return reward.kind === "gift-line" && reward.design?.giftVersion === 2 && reward.design?.repeatEnabled === true;
}

export function limitsUnitCapLabel(kind: PreviewRewardKind, m: import("../../../lib/i18n/promotion-limits-form-messages.ts").PromotionLimitsFormMessages): string {
  if (kind === "bundle-price") return m.benefitCapBundles;
  return m.benefitCapUnits;
}

