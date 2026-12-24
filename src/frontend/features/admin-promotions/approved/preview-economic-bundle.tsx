"use client";

/**
 * TOOBA-S11-A — طراحی «بستهٔ اقتصادی پرداختی» (P14) در پیش‌نمایش.
 * جدا از پک هدیه و بستهٔ SKU کاتالوگ؛ فقط نمایش طراحی، بدون ذخیره/رزرو/مالی.
 */

import { useApprovedCatalog } from "./catalog-context.tsx";
import type { ApprovedCatalogSnapshot } from "./catalog-snapshot.ts";
import { useState } from "react";
import { previewLocaleLanguageId } from "./preview-model-language.ts";
import { Badge, Button, Card, Field, Input, Select } from "../../../design-system";
import { useRegistryLocale } from "../../../lib/i18n/locale-context.tsx";
import { promotionEconomicMessagesFor, promotionEconomicText, type PromotionEconomicMessages } from "../../../lib/i18n/promotion-economic-messages.ts";
import {
  PREVIEW_BUNDLE_CURRENCY, PREVIEW_BUNDLE_UNITS,
  previewDefaultEconomicBundle, previewEvaluateEconomicBundle, previewNewBundleComponent,
  type PreviewBundleAvailability, type PreviewBundleIssueCode, type PreviewEconomicBundle,
} from "./preview-model-economic-bundle.ts";

const ISSUE_TEXT: Record<PreviewBundleIssueCode, keyof PromotionEconomicMessages> = {
  "no-components": "noComponents",
  "duplicate-offer": "duplicateOffer",
  "invalid-quantity": "componentQty",
  "invalid-price": "priceWarning",
  "price-not-lower": "priceWarning",
  "incomplete": "incompleteWarning",
  "unavailable-component": "unavailableWarning",
  "choose-invalid": "chooseInvalid",
  "overlap": "overlapWarning",
  "mixed-seller": "mixedSeller",
  "repeat-cap-invalid": "repeatCapInvalid",
  "choose-repeat-unresolved": "policyRepeat",
};

function offerLabel(id: string, culture: string, catalog: ApprovedCatalogSnapshot): string {
  const { PREVIEW_OFFERS } = catalog;
  const offer = PREVIEW_OFFERS.find((item) => item.id === id);
  if (!offer) return id;
  const language = previewLocaleLanguageId(culture);
  return offer.labels[language] ?? offer.labels["lang-en"] ?? id;
}

export function PreviewEconomicBundle() {
  const catalog = useApprovedCatalog();
  const { PREVIEW_OFFERS } = catalog;
  const registry = useRegistryLocale();
  const m = promotionEconomicMessagesFor(registry.locale.culture);
  const number = new Intl.NumberFormat(registry.locale.culture);
  const money = (minor: number) => `${number.format(Math.round(minor))} ${PREVIEW_BUNDLE_CURRENCY}`;
  const [bundle, setBundle] = useState<PreviewEconomicBundle>(() => previewDefaultEconomicBundle());
  const [overlapDemo, setOverlapDemo] = useState(false);
  const effective: PreviewEconomicBundle = { ...bundle, overlappingOfferIds: overlapDemo ? ["offer-3"] : [] };
  const offerSellers: Readonly<Record<string, string>> = Object.fromEntries(PREVIEW_OFFERS.map((offer) => [offer.id, offer.sellerPartyId]));
  const result = previewEvaluateEconomicBundle(effective, offerSellers);
  const issues = [...new Map(result.issues.map((issue) => [issue.code, issue])).values()];
  const replaceComponent = (index: number, patch: Partial<PreviewEconomicBundle["components"][number]>) =>
    setBundle((current) => ({ ...current, components: current.components.map((item, itemIndex) => itemIndex === index ? { ...item, ...patch } : item) }));

  return (
    <section dir={registry.locale.direction} lang={registry.locale.culture} className="min-w-0 space-y-2" data-testid="promotion-preview-economic-bundle">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <div className="min-w-0">
          <h3 className="text-sm font-black text-foreground">{m.bundleTitle}</h3>
          <p className="mt-1 max-w-2xl text-[11px] text-muted">{m.bundleSubtitle}</p>
        </div>
        <span data-testid="promotion-preview-economic-bundle-currency">
          <Badge tone="info">{promotionEconomicText(m.currencyLabel, { currency: PREVIEW_BUNDLE_CURRENCY })}</Badge>
        </span>
      </div>
      <p className="text-[11px] text-muted">{m.fixtureBadge} · {m.exampleCartNote} · {m.previewOnly}</p>

      <div className="grid gap-2 sm:grid-cols-3" data-testid="promotion-preview-bundle-titles">
        {registry.languages.filter((row) => row.active).map((row) => {
          const key = row.languageId ?? row.culture;
          return (
            <Field key={key} id={`bundle-title-${key}`} label={`${m.bundleTitleField} — ${row.nativeName ?? row.code}`}>
              <Input value={bundle.displayTitles[key] ?? ""} dir={row.direction === "rtl" ? "rtl" : "ltr"}
                data-testid={`promotion-preview-bundle-title-${key}`}
                onChange={(event) => setBundle((current) => ({ ...current, displayTitles: { ...current.displayTitles, [key]: event.target.value } }))} />
            </Field>
          );
        })}
      </div>
      <p className="text-[11px] text-muted">{m.bundleTitleHint}</p>

      <Card className="!p-3">
        <div className="flex flex-wrap items-center justify-between gap-2">
          <p className="text-[11px] font-bold text-foreground">{m.bundleComponents}</p>
          <Button type="button" tone="secondary" className="min-h-8 px-2 text-[11px]" data-testid="promotion-preview-bundle-add"
            onClick={() => setBundle((current) => ({ ...current, components: [...current.components, previewNewBundleComponent(current.components.length + 1)] }))}>
            {m.componentAdd}
          </Button>
        </div>
        <div className="mt-2 space-y-2">
          {bundle.components.length === 0 ? <p className="text-[11px] text-muted">{m.noComponents}</p> : null}
          {bundle.components.map((component, index) => (
            <div key={component.id} className="grid gap-1.5 rounded-lg border border-border p-2 sm:grid-cols-3 lg:grid-cols-6" data-testid={`promotion-preview-bundle-component-${index}`}>
              <Field id={`${component.id}-offer`} label={m.componentOffer}>
                <Select value={component.offerId} onChange={(event) => replaceComponent(index, { offerId: event.target.value })}>
                  {PREVIEW_OFFERS.map((offer) => <option key={offer.id} value={offer.id}>{offerLabel(offer.id, registry.locale.culture, catalog)}</option>)}
                </Select>
              </Field>
              <Field id={`${component.id}-qty`} label={m.componentQty}>
                <Input type="number" inputMode="decimal" min={0.001} step={1} dir="ltr" value={String(component.quantity)}
                  onChange={(event) => replaceComponent(index, { quantity: Math.max(0, Number(event.target.value) || 0) })} />
              </Field>
              <Field id={`${component.id}-unit`} label={m.componentUnit}>
                <Select value={component.unit} onChange={(event) => replaceComponent(index, { unit: event.target.value as typeof component.unit })}>
                  {PREVIEW_BUNDLE_UNITS.map((unit) => <option key={unit} value={unit}>{unit === "piece" ? m.unitPiece : m.unitKg}</option>)}
                </Select>
              </Field>
              <Field id={`${component.id}-price`} label={m.componentPrice}>
                <Input type="number" inputMode="numeric" min={0} step={10000} dir="ltr" value={String(component.unitPriceMinor)}
                  onChange={(event) => replaceComponent(index, { unitPriceMinor: Math.max(0, Number(event.target.value) || 0) })} />
              </Field>
              <Field id={`${component.id}-cart`} label={m.componentCartQty}>
                <Input type="number" inputMode="numeric" min={0} step={1} dir="ltr" value={String(component.cartQuantity)}
                  onChange={(event) => replaceComponent(index, { cartQuantity: Math.max(0, Number(event.target.value) || 0) })} />
              </Field>
              <div className="flex items-end gap-1">
                <Field id={`${component.id}-availability`} label={m.componentAvailability}>
                  <Select value={component.availability} onChange={(event) => replaceComponent(index, { availability: event.target.value as PreviewBundleAvailability })}>
                    <option value="available">{m.availabilityAvailable}</option>
                    <option value="unavailable">{m.availabilityUnavailable}</option>
                    <option value="unknown">{m.availabilityUnknown}</option>
                  </Select>
                </Field>
                <Button type="button" tone="ghost" className="min-h-9 px-2 text-[11px] text-danger" aria-label={m.remove}
                  onClick={() => setBundle((current) => ({ ...current, components: current.components.filter((_, itemIndex) => itemIndex !== index) }))}>
                  ×
                </Button>
              </div>
            </div>
          ))}
        </div>

        <div className="mt-3 grid gap-2 sm:grid-cols-2 lg:grid-cols-5">
          <Field id="bundle-price" label={m.priceLabel}>
            <Input type="number" inputMode="numeric" min={0} step={10000} dir="ltr" value={String(bundle.priceMinor)}
              onChange={(event) => setBundle((current) => ({ ...current, priceMinor: Math.max(0, Number(event.target.value) || 0) }))} />
          </Field>
          <Field id="bundle-completeness" label={m.completeness}>
            <Select value={bundle.completeness} onChange={(event) => setBundle((current) => ({ ...current, completeness: event.target.value as "all-of" | "choose-n" }))}>
              <option value="all-of">{m.allOf}</option>
              <option value="choose-n">{m.chooseN}</option>
            </Select>
          </Field>
          {bundle.completeness === "choose-n" ? (
            <Field id="bundle-choose" label={m.chooseCount}>
              <Input type="number" inputMode="numeric" min={1} step={1} dir="ltr" value={String(bundle.chooseCount ?? 1)}
                onChange={(event) => setBundle((current) => ({ ...current, chooseCount: Math.max(1, Math.round(Number(event.target.value) || 1)) }))} />
            </Field>
          ) : null}
          <Field id="bundle-repeat" label={m.repeatMode}>
            <Select value={bundle.repeatMode} onChange={(event) => setBundle((current) => ({ ...current, repeatMode: event.target.value as "once" | "per-set" }))}>
              <option value="once">{m.repeatOnce}</option>
              <option value="per-set">{m.repeatPerSet}</option>
            </Select>
          </Field>
          {bundle.repeatMode === "per-set" ? (
            <Field id="bundle-repeat-cap" label={m.repeatCap}>
              <Input type="number" inputMode="numeric" min={1} step={1} dir="ltr" value={bundle.repeatCap === null ? "" : String(bundle.repeatCap)}
                onChange={(event) => setBundle((current) => ({ ...current, repeatCap: event.target.value.trim() === "" ? null : Math.max(1, Math.round(Number(event.target.value) || 1)) }))} />
            </Field>
          ) : null}
        </div>
        <label className="mt-2 flex items-center gap-2 text-[11px] text-muted">
          <input type="checkbox" checked={overlapDemo} onChange={(event) => setOverlapDemo(event.target.checked)} data-testid="promotion-preview-bundle-overlap-demo" />
          {m.overlapWarning}
        </label>
      </Card>

      <Card className="!p-3">
        <div className="grid gap-2 sm:grid-cols-5" data-testid="promotion-preview-bundle-summary">
          <div><p className="text-[10px] text-muted">{m.normalTotal}</p><p className="text-sm font-black" data-testid="promotion-preview-bundle-normal">{money(result.normalTotalMinor)}</p></div>
          <div><p className="text-[10px] text-muted">{m.bundlePrice}</p><p className="text-sm font-black" data-testid="promotion-preview-bundle-price">{money(result.priceMinor)}</p></div>
          <div><p className="text-[10px] text-muted">{m.perSetDiscount}</p><p className="text-sm font-black" data-testid="promotion-preview-bundle-per-set">{money(result.perSetDiscountMinor)}</p></div>
          <div><p className="text-[10px] text-muted">{m.appliedSets}</p><p className="text-sm font-black" data-testid="promotion-preview-bundle-sets">{number.format(result.appliedSets)}</p></div>
          <div><p className="text-[10px] text-muted">{m.bundleDiscount}</p><p className="text-sm font-black" data-testid="promotion-preview-bundle-discount">{money(result.totalDiscountMinor)}</p></div>
        </div>
        <ul className="mt-2 space-y-1" data-testid="promotion-preview-bundle-allocations">
          <li className="text-[11px] font-bold text-foreground">{m.allocationTitle}</li>
          {result.allocations.map((allocation) => (
            <li key={allocation.componentId} dir="ltr" className="flex justify-between gap-2 text-[11px] text-muted">
              <span>{offerLabel(allocation.offerId, registry.locale.culture, catalog)}</span><span>{money(allocation.amountMinor)}</span>
            </li>
          ))}
          <li className="text-[11px] text-muted">{m.allocationSum}</li>
        </ul>
        <p className="mt-2 text-[11px] text-muted">{m.refundNote}</p>
        {issues.length > 0 ? (
          <ul className="mt-2 space-y-1 rounded-lg border border-warning/40 bg-warning/5 p-2 text-[11px] text-warning" data-testid="promotion-preview-bundle-issues">
            {issues.map((issue) => <li key={issue.code}>{m[ISSUE_TEXT[issue.code]]}</li>)}
          </ul>
        ) : null}
      </Card>

      <div data-testid="promotion-preview-bundle-policy">
      <Card className="!p-3">
        <p className="text-[11px] font-bold text-foreground">{m.policyTitle}</p>
        <ul className="mt-1 space-y-1 text-[11px] text-muted">
          {[m.policyChoose, m.policyRepeat, m.policyReuse, m.policyAvailability, m.policyMixedSeller, m.policyRefund].map((line) => (
            <li key={line}>• {line}</li>
          ))}
        </ul>
      </Card>
      </div>
    </section>
  );
}
