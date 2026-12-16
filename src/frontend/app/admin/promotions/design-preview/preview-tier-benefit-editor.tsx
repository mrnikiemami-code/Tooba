"use client";
import { useEffect, useState } from "react";

/** BENEFITS-V2 — compact tier subeditor inside the shared benefit dialog (no separate main-screen tier section). */

import { Badge, Button, Checkbox, Field, Input, MoneyInput, Select } from "../../../../design-system";
import { useRegistryLocale } from "../../../../lib/i18n/locale-context.tsx";
import { resolveRegistryFixtureLabel, type RegistryLocaleState } from "../../../../lib/i18n/registry-locale-model.ts";
import { promotionPreviewMessagesFor } from "../../../../lib/i18n/promotion-preview-messages.ts";
import { PREVIEW_OFFERS } from "./preview-fixtures-catalog.ts";
import type { PreviewReward } from "./preview-model-rewards.ts";
import type { PreviewTierBenefit, PreviewTierMode, PreviewTierRow } from "./preview-model-tiers.ts";
import { previewTierBenefits, previewTierOverlaps } from "./preview-model-tiers.ts";
import { previewNewTierBenefitRow } from "./preview-model-benefits-v2.ts";

type TierReward = Extract<PreviewReward, { kind: "quantity-tier" | "spend-tier" }>;
type ComponentKind = PreviewTierBenefit["kind"];

const COMPONENT_KEYS: Record<ComponentKind, "tierComponentPercentage" | "tierComponentFixed" | "tierComponentGift"> = {
  percentage: "tierComponentPercentage",
  fixed: "tierComponentFixed",
  "gift-pack": "tierComponentGift",
  "gift-choice": "tierComponentGift",
};

const offerOptions = (registry: RegistryLocaleState) => PREVIEW_OFFERS.map((offer) => ({
  id: offer.id,
  label: resolveRegistryFixtureLabel(offer.labels, registry, offer.id),
}));

export function PreviewTierBenefitEditor({ reward, currency, currencyDecimals = 0, onChange, onInvalidChange }: {
  reward: TierReward;
  currency: string;
  currencyDecimals?: number;
  onChange: (reward: PreviewReward) => void;
  onInvalidChange?: (invalid: boolean) => void;
}) {
  const registry = useRegistryLocale();
  const [invalidComponents, setInvalidComponents] = useState<Record<string, string>>({});
  useEffect(() => { onInvalidChange?.(Object.keys(invalidComponents).length > 0); }, [invalidComponents, onInvalidChange]);
  const m = promotionPreviewMessagesFor(registry.locale.culture);
  const options = offerOptions(registry);
  const basis: "quantity" | "amount" = reward.kind === "quantity-tier" ? "quantity" : "amount";
  const mode: PreviewTierMode = reward.mode ?? "all-units";
  const tiers = reward.tiers;

  const patchTier = (index: number, patch: Partial<PreviewTierRow>) =>
    onChange({ ...reward, tiers: tiers.map((tier, i) => i === index ? { ...tier, ...patch } : tier) });
  const patchComponents = (index: number, components: PreviewTierBenefit[]) =>
    patchTier(index, { benefits: components, percentageBps: null, fixedAmountMinor: null });
  const switchBasis = (next: "quantity" | "amount") => {
    if (next === basis) return;
    const empty = [previewNewTierBenefitRow(`${reward.id}-t1`, next)];
    onChange({ ...reward, kind: next === "quantity" ? "quantity-tier" : "spend-tier", tiers: empty, target: { kind: "all" } } as PreviewReward);
  };
  const overlapIndexes = new Set<number>();
  for (let i = 0; i < tiers.length; i += 1) {
    for (let j = i + 1; j < tiers.length; j += 1) {
      if (previewTierOverlaps(tiers[i]!, tiers[j]!, basis === "quantity" ? "quantity" : "subtotal")) { overlapIndexes.add(i); overlapIndexes.add(j); }
    }
  }

  return (
    <div className="space-y-3" data-testid="benefit-tier-editor">
      <div className="grid gap-2 sm:grid-cols-2">
        <Field id="tier-basis" label={m.tierBasis}>
          <Select value={basis} data-testid="tier-basis" onChange={(event) => switchBasis(event.target.value as "quantity" | "amount")}>
            <option value="quantity">{m.tierBasisQuantity}</option>
            <option value="amount">{m.tierBasisAmount}</option>
          </Select>
        </Field>
        <Field id="tier-mode" label={m.tierMode}>
          <Select value={mode} data-testid="tier-mode" onChange={(event) => onChange({ ...reward, mode: event.target.value as PreviewTierMode })}>
            <option value="all-units">{m.tierModeAll}</option>
            <option value="marginal">{m.tierModeMarginal}</option>
          </Select>
        </Field>
      </div>

      <div className="space-y-2">
        {tiers.map((tier, index) => {
          const components = tier.benefits ?? previewTierBenefits(tier);
          const from = basis === "quantity" ? tier.minQuantity : tier.minSubtotalMinor;
          const to = basis === "quantity" ? tier.maxQuantity : tier.maxSubtotalMinor;
          return (
            <div key={tier.id} className="rounded-lg border border-border p-2" data-testid={`tier-row-${index}`}>
              <div className="grid gap-2 sm:grid-cols-[1fr_1fr_auto]">
                <Field id={`tier-from-${index}`} label={m.tierFrom}>
                  <Input type="number" inputMode="numeric" min={0} dir="ltr" data-testid={`tier-from-${index}`} value={from === null ? "" : String(from)}
                    placeholder={m.dash}
                    onChange={(event) => patchTier(index, basis === "quantity"
                      ? { minQuantity: event.target.value.trim() === "" ? null : Math.max(0, Number(event.target.value) || 0) }
                      : { minSubtotalMinor: event.target.value.trim() === "" ? null : Math.max(0, Number(event.target.value) || 0) })} />
                </Field>
                <Field id={`tier-to-${index}`} label={m.tierTo}>
                  <Input type="number" inputMode="numeric" min={0} dir="ltr" data-testid={`tier-to-${index}`} value={to === null ? "" : String(to)}
                    placeholder={m.dash}
                    onChange={(event) => patchTier(index, basis === "quantity"
                      ? { maxQuantity: event.target.value.trim() === "" ? null : Math.max(0, Number(event.target.value) || 0) }
                      : { maxSubtotalMinor: event.target.value.trim() === "" ? null : Math.max(0, Number(event.target.value) || 0) })} />
                </Field>
                <div className="flex items-end gap-2 pb-1">
                  <Checkbox label={m.tierIncludeUpper} checked={tier.includeMax} onChange={(event) => patchTier(index, { includeMax: event.target.checked })} />
                  <Button type="button" tone="ghost" className="px-2 text-[11px] text-danger" data-testid={`tier-remove-${index}`}
                    onClick={() => onChange({ ...reward, tiers: tiers.filter((_, i) => i !== index) })}>{m.tierRemove}</Button>
                </div>
              </div>
              {overlapIndexes.has(index) ? <p role="alert" className="mt-1 text-[11px] text-danger">{m.tierIssues}</p> : null}
              <p className="mt-2 text-[11px] font-bold text-muted">{m.tierComponents}</p>
              <div className="mt-1 space-y-1">
                {components.map((component, componentIndex) => (
                  <div key={`${tier.id}-c${componentIndex}`} className="grid gap-1 sm:grid-cols-[9rem_1fr_auto]">
                    <Select value={component.kind} data-testid={`tier-component-kind-${index}-${componentIndex}`}
                      onChange={(event) => {
                        const kind = event.target.value as ComponentKind;
                        const next: PreviewTierBenefit = kind === "percentage"
                          ? { kind, percentageBps: 0, amountMinor: null, giftOfferId: null, giftQty: null }
                          : kind === "fixed"
                            ? { kind, percentageBps: null, amountMinor: 0, giftOfferId: null, giftQty: null }
                            : { kind: "gift-pack", percentageBps: null, amountMinor: null, giftOfferId: "", giftQty: 1 };
                        patchComponents(index, components.map((item, i) => i === componentIndex ? next : item));
                      }}>
                      <option value="percentage">{m.tierComponentPercentage}</option>
                      <option value="fixed">{m.tierComponentFixed}</option>
                      <option value="gift-pack">{m.tierComponentGift}</option>
                    </Select>
                    {component.kind === "percentage" ? (
                      <Input type="number" inputMode="decimal" min={0} max={100} step={0.5} dir="ltr" data-testid={`tier-component-value-${index}-${componentIndex}`}
                        value={String((component.percentageBps ?? 0) / 100)}
                        onChange={(event) => patchComponents(index, components.map((item, i) => i === componentIndex ? { ...item, percentageBps: Math.max(0, Math.min(100, Number(event.target.value) || 0)) * 100 } : item))} />
                    ) : component.kind === "fixed" ? (
                      <div className="flex items-center gap-1">
                        <MoneyInput value={component.amountMinor ?? 0} culture={registry.locale.culture} decimalPlaces={currencyDecimals} testId={`tier-component-value-${index}-${componentIndex}`}
                          invalidText={invalidComponents[`${index}-${componentIndex}`] ?? null}
                          onInvalidTextChange={(text) => setInvalidComponents((previous) => { const next = { ...previous }; const key = `${index}-${componentIndex}`; if (text === null) delete next[key]; else next[key] = text; return next; })}
                          onChange={(value, valid) => { if (valid) patchComponents(index, components.map((item, i) => i === componentIndex ? { ...item, amountMinor: value ?? 0 } : item)); }} />
                        <Badge tone="info">{currency}</Badge>
                      </div>
                    ) : (
                      <div className="flex min-w-0 flex-wrap items-center gap-1">
                        <Select value={component.giftOfferId ?? ""} data-testid={`tier-gift-offer-${index}-${componentIndex}`}
                          onChange={(event) => patchComponents(index, components.map((item, i) => i === componentIndex ? { ...item, giftOfferId: event.target.value } : item))}>
                          <option value="">{m.tierGiftOffer}</option>
                          {options.map((offer) => <option key={offer.id} value={offer.id}>{offer.label}</option>)}
                        </Select>
                        <Input type="number" inputMode="numeric" min={1} step={1} dir="ltr" className="w-20" data-testid={`tier-gift-qty-${index}-${componentIndex}`}
                          value={String(component.giftQty ?? 1)}
                          onChange={(event) => patchComponents(index, components.map((item, i) => i === componentIndex ? { ...item, giftQty: Math.max(1, Math.round(Number(event.target.value) || 1)) } : item))} />
                      </div>
                    )}
                    <Button type="button" tone="ghost" className="px-2 text-[11px] text-danger" data-testid={`tier-component-remove-${index}-${componentIndex}`}
                      onClick={() => patchComponents(index, components.filter((_, i) => i !== componentIndex))}>{m.remove}</Button>
                  </div>
                ))}
                <Button type="button" tone="secondary" className="min-h-8 px-2 text-[11px]" data-testid={`tier-add-component-${index}`}
                  onClick={() => patchComponents(index, [...components, { kind: "percentage", percentageBps: 0, amountMinor: null, giftOfferId: null, giftQty: null }])}>
                  {m.tierAddComponent}
                </Button>
              </div>
            </div>
          );
        })}
        <Button type="button" tone="secondary" className="min-h-9 px-2 text-xs" data-testid="tier-add"
          onClick={() => onChange({ ...reward, tiers: [...tiers, previewNewTierBenefitRow(`${reward.id}-t${tiers.length + 1}`, basis)] })}>
          {m.tierAdd}
        </Button>
      </div>

      <div className="grid gap-2 sm:grid-cols-2">
        <Field id="tier-repeat-every" label={m.tierRepeatEvery}>
          <Input type="number" inputMode="numeric" min={1} step={1} dir="ltr" placeholder={m.limitsNone}
            value={reward.repeatEvery === null || reward.repeatEvery === undefined ? "" : String(reward.repeatEvery)}
            data-testid="tier-repeat-every"
            onChange={(event) => onChange({ ...reward, repeatEvery: event.target.value.trim() === "" ? null : Math.max(1, Math.round(Number(event.target.value) || 1)) })} />
        </Field>
        <Field id="tier-repeat-cap" label={m.tierRepeatCap}>
          <Input type="number" inputMode="numeric" min={1} step={1} dir="ltr" placeholder={m.limitsNone}
            value={reward.repeatCap === null || reward.repeatCap === undefined ? "" : String(reward.repeatCap)}
            data-testid="tier-repeat-cap"
            onChange={(event) => onChange({ ...reward, repeatCap: event.target.value.trim() === "" ? null : Math.max(1, Math.round(Number(event.target.value) || 1)) })} />
        </Field>
      </div>

      <details className="rounded-lg border border-dashed border-border p-2 text-[11px] text-muted" data-testid="tier-help">
        <summary className="cursor-pointer font-bold text-foreground">{m.tierHelpTitle}</summary>
        <p className="mt-1 leading-5">{m.tierHelpText}</p>
      </details>
    </div>
  );
}
