"use client";

/** TOOBA-S11-A — family-specific benefit fields: SetPrice, gifts, shipping, Cashback, loyalty, repeat. */

import { Badge, Checkbox, Field, Input, Select } from "../../../../design-system";
import { useRegistryLocale } from "../../../../lib/i18n/locale-context.tsx";
import { promotionPreviewMessagesFor } from "../../../../lib/i18n/promotion-preview-messages.ts";
import { PREVIEW_OFFERS, PREVIEW_SELLERS } from "./preview-fixtures-catalog.ts";
import { PreviewMultiChoice, previewChoiceOptions } from "./preview-choice.tsx";
import {
  PREVIEW_SHARED_BUNDLE, previewBundleNormalTotal, previewBundleState, previewFixedExample,
  previewGiftChoiceIssues, previewRewardRepeatable, previewUnitPriceRows, previewUnitPriceStatus,
  type PreviewGiftOption,
} from "./preview-model-final-preview.ts";
import type { PreviewReward } from "./preview-model-rewards.ts";
import type { PreviewLocale } from "./preview-model.ts";
import type { PreviewMessages } from "./preview-i18n.ts";

const money = (minor: number, currency: string, locale: PreviewLocale) =>
  `${new Intl.NumberFormat(locale === "fa" ? "fa-IR" : "en-US").format(Math.round(minor))} ${currency}`;

function useTexts() {
  const registry = useRegistryLocale();
  return { registry, m: promotionPreviewMessagesFor(registry.locale.culture) };
}

/* ————————————————————— SetPrice ————————————————————— */

export function PreviewSetPriceFields({ reward, currency, locale, onChange }: { reward: PreviewReward; currency: string; locale: PreviewLocale; onChange: (reward: PreviewReward) => void }) {
  const { m } = useTexts();
  const mode = reward.kind === "bundle-price" ? "bundle" : "unit";
  const switchMode = (next: "unit" | "bundle") => {
    if (next === mode) return;
    onChange(next === "unit"
      ? { kind: "line-target-price", id: reward.id, funding: reward.funding, priceMinor: 0, target: { kind: "offer", ids: [] }, design: { ...reward.design } } as PreviewReward
      : { kind: "bundle-price", id: reward.id, funding: reward.funding, bundleOfferIds: [], priceMinor: 0, completeness: "all-of", chooseCount: null, design: { ...reward.design, bundleId: PREVIEW_SHARED_BUNDLE.id, bundleMode: "fixed" } } as PreviewReward);
  };
  return (
    <div className="space-y-2" data-testid="promotion-preview-setprice">
      <Field id={`${reward.id}-sp-mode`} label={m.spMode}>
        <Select value={mode} data-testid={`${reward.id}-sp-mode-select`} onChange={(event) => switchMode(event.target.value as "unit" | "bundle")}>
          <option value="unit">{m.spUnit}</option>
          <option value="bundle">{m.spBundle}</option>
        </Select>
      </Field>
      {mode === "unit" && reward.kind === "line-target-price" ? <UnitPriceTable reward={reward} currency={currency} onChange={onChange} /> : null}
      {mode === "bundle" && reward.kind === "bundle-price" ? <BundlePriceEditor reward={reward} currency={currency} locale={locale} onChange={onChange} /> : null}
    </div>
  );
}

function UnitPriceTable({ reward, currency, onChange }: { reward: Extract<PreviewReward, { kind: "line-target-price" }>; currency: string; onChange: (reward: PreviewReward) => void }) {
  const { registry, m } = useTexts();
  const offers = reward.design?.offerPrices ?? [];
  const update = (offerId: string, priceMinor: number | null) => {
    const next = offers.some((row) => row.offerId === offerId)
      ? offers.map((row) => row.offerId === offerId ? { ...row, priceMinor: priceMinor ?? 0 } : row)
      : [...offers, { offerId, priceMinor: priceMinor ?? 0 }];
    onChange({ ...reward, design: { ...reward.design, offerPrices: next } });
  };
  return (
    <div className="space-y-1.5" data-testid="promotion-preview-setprice-unit">
      <p className="text-[11px] font-bold text-muted">{m.spOfferTable}</p>
      <p className="text-[11px] text-muted">{m.spExplicitOnly}</p>
      {PREVIEW_OFFERS.slice(0, 4).map((offer) => {
        const row = previewUnitPriceRows({ ...reward, design: { ...reward.design, offerPrices: offers.filter((item) => item.offerId === offer.id).length ? offers : [...offers, { offerId: offer.id, priceMinor: null as unknown as number }] } })
          .find((item) => item.offerId === offer.id);
        const current = row?.currentMinor ?? offer.unitPriceMinor;
        const special = offers.find((item) => item.offerId === offer.id)?.priceMinor ?? null;
        const status = previewUnitPriceStatus({ offerId: offer.id, currentMinor: current, specialMinor: special });
        const label = offer.labels[registry.locale.culture.toLowerCase().startsWith("fa") ? "lang-fa" : "lang-en"] ?? offer.id;
        return (
          <div key={offer.id} className="grid gap-1.5 rounded-lg border border-border p-2 sm:grid-cols-[1.6fr_1fr_1fr_1fr]" data-testid={`promotion-preview-setprice-offer-${offer.id}`}>
            <div className="min-w-0">
              <p className="truncate text-xs font-bold">{label}</p>
              <p className="text-[10px] text-muted">{offer.id} · {offer.sellerPartyId}</p>
            </div>
            <p className="self-center text-[11px] text-muted">{m.spCurrent}: <span className="font-bold text-foreground">{money(current, currency, registry.locale.culture.startsWith("fa") ? "fa" : "en")}</span></p>
            <Field id={`sp-price-${offer.id}`} label={m.spSpecial}>
              <Input type="number" inputMode="numeric" min={0} step={1000} dir="ltr" data-testid={`sp-price-${offer.id}-input`} value={special === null ? "" : String(special)}
                placeholder={m.dash}
                onChange={(event) => update(offer.id, event.target.value.trim() === "" ? null : Math.max(0, Number(event.target.value) || 0))} />
            </Field>
            <p className={`self-center text-[11px] ${status.increase ? "text-danger" : "text-muted"}`}>
              {status.increase ? m.spNoIncrease : `${m.spReduction}: ${(status.reductionBps / 100).toLocaleString(registry.locale.culture)}%`}
            </p>
          </div>
        );
      })}
      <p role="note" className="rounded-lg border border-warning/40 bg-warning/5 px-2 py-1 text-[11px] text-warning">{m.spAbnormalGate}: {m.spAbnormalPending}</p>
    </div>
  );
}

function BundlePriceEditor({ reward, currency, locale, onChange }: { reward: Extract<PreviewReward, { kind: "bundle-price" }>; currency: string; locale: PreviewLocale; onChange: (reward: PreviewReward) => void }) {
  const { registry, m } = useTexts();
  const bundleLabel = PREVIEW_SHARED_BUNDLE.labels[registry.locale.culture.toLowerCase().startsWith("fa") ? "lang-fa" : "lang-en"];
  const mode = reward.design?.bundleMode ?? (reward.completeness === "choose-n" ? "choose-n" : "fixed");
  const chosen = reward.design?.bundleMode === "choose-n" ? reward.bundleOfferIds : PREVIEW_SHARED_BUNDLE.components.map((item) => item.offerId);
  const cart = PREVIEW_SHARED_BUNDLE.components.map((item) => ({ offerId: item.offerId, quantity: item.quantity, unitPriceMinor: item.unitPriceMinor }));
  const state = previewBundleState(PREVIEW_SHARED_BUNDLE, mode, chosen, cart, reward.priceMinor);
  return (
    <div className="space-y-2" data-testid="promotion-preview-setprice-bundle">
      <p className="text-[11px] font-bold text-muted">{m.spBundlePick}: {bundleLabel} · {m.spVersion} {PREVIEW_SHARED_BUNDLE.version}</p>
      <div className="grid gap-2 sm:grid-cols-3">
        <Field id={`${reward.id}-bundle-mode`} label={m.spMode}>
          <Select value={mode} data-testid={`${reward.id}-bundle-mode-select`} onChange={(event) => {
            const bundleMode = event.target.value as "fixed" | "choose-n";
            onChange({ ...reward, completeness: bundleMode === "fixed" ? "all-of" : "choose-n", design: { ...reward.design, bundleId: PREVIEW_SHARED_BUNDLE.id, bundleMode } });
          }}>
            <option value="fixed">{m.spFixedBundle}</option>
            <option value="choose-n">{m.spChooseBundle}</option>
          </Select>
        </Field>
        {mode === "choose-n" ? (
          <Field id={`${reward.id}-choose`} label={m.spChooseCount}>
            <Input type="number" inputMode="numeric" min={1} max={PREVIEW_SHARED_BUNDLE.components.length} step={1} dir="ltr"
              value={String(reward.chooseCount ?? 3)}
              onChange={(event) => {
                const count = Math.max(1, Math.min(PREVIEW_SHARED_BUNDLE.components.length, Number(event.target.value) || 1));
                onChange({ ...reward, chooseCount: count, bundleOfferIds: PREVIEW_SHARED_BUNDLE.components.slice(0, count).map((item) => item.offerId), design: { ...reward.design, bundleMode: "choose-n" } });
              }} />
          </Field>
        ) : null}
        <Field id={`${reward.id}-bundle-price`} label={m.spTotalPrice}>
          <Input type="number" inputMode="numeric" min={0} step={10000} dir="ltr" data-testid={`${reward.id}-bundle-price-input`} value={String(reward.priceMinor)}
            onChange={(event) => onChange({ ...reward, priceMinor: Math.max(0, Number(event.target.value) || 0) })} />
        </Field>
      </div>
      <div className="space-y-1 rounded-lg border border-border p-2" data-testid="promotion-preview-setprice-components">
        <p className="text-[11px] font-bold text-muted">{m.spComponents}</p>
        {PREVIEW_SHARED_BUNDLE.components.map((item) => (
          <p key={item.offerId} className="text-[11px] text-muted">{item.offerId} · {item.quantity} × {money(item.unitPriceMinor, currency, locale)} · {item.unit}</p>
        ))}
        <p className="text-[11px] font-bold text-foreground">{m.spSaving}: {money(state.savingMinor, currency, locale)} · {state.complete ? m.spComplete : m.spIncomplete}</p>
        {state.extraItemMinor > 0 ? <p className="text-[11px] text-muted">{m.spExtras}: {money(state.extraItemMinor, currency, locale)}</p> : null}
      </div>
    </div>
  );
}

/* ————————————————————— gifts ————————————————————— */

function offerOptions(locale: PreviewLocale) {
  return previewChoiceOptions(PREVIEW_OFFERS, locale);
}

export function PreviewGiftFields({ reward, currency, locale, messages, onChange, lockKind = false, modeOverride }: { reward: Extract<PreviewReward, { kind: "gift-line" }>; currency: string; locale: PreviewLocale; messages: PreviewMessages; onChange: (reward: PreviewReward) => void; lockKind?: boolean; modeOverride?: "product" | "bundle" | "choice" }) {
  const { registry, m } = useTexts();
  const legacy = reward.giftMode === "same";
  const mode = modeOverride ?? (reward.design?.giftBundleId ? "bundle" : (reward.design?.choiceOptions?.length ?? 0) > 0 || reward.giftMode === "choice" ? "choice" : "product");
  const setMode = (next: "product" | "bundle" | "choice") => {
    if (next === "product") onChange({ ...reward, giftMode: "different", design: { ...reward.design, giftBundleId: undefined, choiceOptions: undefined } });
    else if (next === "bundle") onChange({ ...reward, giftMode: "pack", design: { ...reward.design, giftBundleId: PREVIEW_SHARED_BUNDLE.id, choiceOptions: undefined } });
    else onChange({ ...reward, giftMode: "choice", design: { ...reward.design, giftBundleId: undefined, choiceOptions: reward.design?.choiceOptions ?? [] } });
  };
  return (
    <div className="space-y-2" data-testid="promotion-preview-gift">
      {legacy ? <p role="alert" className="rounded-lg border border-danger/40 bg-danger/5 px-2 py-1 text-[11px] text-danger">{m.giftLegacyInvalid}</p> : null}
      <p className="text-[11px] text-muted">{m.giftSameRemoved}</p>
      <div className="grid gap-2 sm:grid-cols-3">
        {lockKind ? null : (
          <Field id={`${reward.id}-gift-kind`} label={m.familyGiftProduct}>
            <Select value={mode} data-testid={`${reward.id}-gift-kind-select`} onChange={(event) => setMode(event.target.value as "product" | "bundle" | "choice")}>
              <option value="product">{m.giftPickProduct}</option>
              <option value="bundle">{m.giftBundlePick}</option>
              <option value="choice">{m.giftChoicePick}</option>
            </Select>
          </Field>
        )}
        <Field id={`${reward.id}-gift-qty`} label={m.giftQtyFixed}>
          <Input type="number" inputMode="numeric" min={1} step={1} dir="ltr" value={String(reward.giftQty)}
            onChange={(event) => onChange({ ...reward, giftQty: Math.max(1, Math.round(Number(event.target.value) || 1)) })} />
        </Field>
      </div>
      {mode === "product" ? (
        <div className="grid gap-2 sm:grid-cols-2">
          <Field id={`${reward.id}-gift-offer`} label={m.giftPickProduct}>
            <Select value={reward.giftVariantId} onChange={(event) => onChange({ ...reward, giftVariantId: event.target.value, design: { ...reward.design, giftSellerId: PREVIEW_OFFERS.find((offer) => offer.id === event.target.value)?.sellerPartyId ?? undefined } })}>
              {PREVIEW_OFFERS.map((offer) => <option key={offer.id} value={offer.id}>{offer.labels[registry.locale.culture.toLowerCase().startsWith("fa") ? "lang-fa" : "lang-en"] ?? offer.id}</option>)}
            </Select>
          </Field>
          <p className="self-end text-[11px] text-muted">{m.spProduct}: {reward.giftVariantId} · {m.spSeller}: {reward.design?.giftSellerId ?? PREVIEW_OFFERS.find((offer) => offer.id === reward.giftVariantId)?.sellerPartyId ?? m.dash} · {money(reward.giftUnitPriceMinor, currency, locale)}</p>
        </div>
      ) : null}
      {mode === "bundle" ? (
        <div className="space-y-1 rounded-lg border border-border p-2" data-testid="promotion-preview-gift-bundle">
          <p className="text-[11px] font-bold">{PREVIEW_SHARED_BUNDLE.labels[registry.locale.culture.toLowerCase().startsWith("fa") ? "lang-fa" : "lang-en"]} · {m.spVersion} {PREVIEW_SHARED_BUNDLE.version}</p>
          <p className="text-[11px] text-muted">{m.giftBundleReadOnly}</p>
          {PREVIEW_SHARED_BUNDLE.components.map((item) => <p key={item.offerId} className="text-[11px] text-muted">{item.offerId} · {item.quantity} {item.unit}</p>)}
          <Field id={`${reward.id}-gift-bundle-qty`} label={m.giftBundleQty}>
            <Input type="number" inputMode="numeric" min={1} step={1} dir="ltr" value={String(reward.giftQty)}
              onChange={(event) => onChange({ ...reward, giftQty: Math.max(1, Math.round(Number(event.target.value) || 1)) })} />
          </Field>
        </div>
      ) : null}
      {mode === "choice" ? <ChoiceOptions reward={reward} locale={locale} messages={messages} onChange={onChange} /> : null}
    </div>
  );
}

function ChoiceOptions({ reward, locale, messages, onChange }: { reward: Extract<PreviewReward, { kind: "gift-line" }>; locale: PreviewLocale; messages: PreviewMessages; onChange: (reward: PreviewReward) => void }) {
  const { m } = useTexts();
  const options = reward.design?.choiceOptions ?? [];
  const issues = previewGiftChoiceIssues(options, reward.chooseCount ?? 1);
  const update = (index: number, patch: Partial<PreviewGiftOption>) =>
    onChange({ ...reward, design: { ...reward.design, choiceOptions: options.map((item, itemIndex) => itemIndex === index ? { ...item, ...patch } : item) } });
  const add = () => onChange({ ...reward, design: { ...reward.design, choiceOptions: [...options, { id: `g-${options.length + 1}`, offerId: PREVIEW_OFFERS[0]!.id, variantId: "variant-1", bundleId: null, quantity: 1, available: true }] } });
  return (
    <div className="space-y-1.5" data-testid="promotion-preview-gift-choice">
      <p className="text-[11px] text-muted">{m.giftDistinct}</p>
      <div className="flex flex-wrap items-end gap-2">
        <Field id={`${reward.id}-choose-count`} label={m.giftChoiceCount}>
          <Input type="number" inputMode="numeric" min={1} step={1} dir="ltr" value={String(reward.chooseCount ?? 1)}
            onChange={(event) => onChange({ ...reward, chooseCount: Math.max(1, Math.round(Number(event.target.value) || 1)), giftMode: "choice" })} />
        </Field>
        <button type="button" className="min-h-9 rounded-ds border border-border px-2 text-[11px]" data-testid="promotion-preview-gift-choice-add" onClick={add}>{m.add}</button>
      </div>
      {options.map((option, index) => (
        <div key={option.id} className="grid gap-1.5 rounded-lg border border-border p-2 sm:grid-cols-5" data-testid={`promotion-preview-gift-option-${index}`}>
          <Field id={`${option.id}-offer`} label={m.giftChoicePick}>
            <Select value={option.offerId} onChange={(event) => update(index, { offerId: event.target.value })}>
              {PREVIEW_OFFERS.map((offer) => <option key={offer.id} value={offer.id}>{offer.labels[locale === "fa" ? "lang-fa" : "lang-en"] ?? offer.id}</option>)}
            </Select>
          </Field>
          <Field id={`${option.id}-variant`} label={m.spVariant}>
            <Select value={option.variantId} onChange={(event) => update(index, { variantId: event.target.value })}>
              {["variant-1", "variant-2", "variant-3"].map((variant) => <option key={variant} value={variant}>{variant}</option>)}
            </Select>
          </Field>
          <Field id={`${option.id}-qty`} label={m.giftChoiceQtyPer}>
            <Input type="number" inputMode="numeric" min={1} step={1} dir="ltr" value={String(option.quantity)}
              onChange={(event) => update(index, { quantity: Math.max(1, Math.round(Number(event.target.value) || 1)) })} />
          </Field>
          <Checkbox label={m.giftChoiceUnavailable} checked={!option.available} onChange={(event) => update(index, { available: !event.target.checked })} />
          <button type="button" className="self-end text-[11px] text-danger" onClick={() => onChange({ ...reward, design: { ...reward.design, choiceOptions: options.filter((_, itemIndex) => itemIndex !== index) } })}>{m.remove}</button>
        </div>
      ))}
      {issues.length > 0 ? <p className="text-[11px] text-danger">{issues.includes("choice-duplicate-variant") ? m.giftDistinct : m.giftChoicePending}</p> : null}
      <div className="rounded-lg border border-dashed border-border p-2" data-testid="promotion-preview-gift-grid">
        <p className="text-[11px] font-bold">{m.giftChoiceGrid}</p>
        {options.length === 0 ? <p className="text-[11px] text-muted">{messages.choiceEmpty}</p> : options.slice(0, 5).map((option) => (
          <label key={option.id} className="mt-1 flex items-center gap-2 text-[11px]">
            <input type="checkbox" disabled={!option.available} />
            <span className={option.available ? "" : "text-muted line-through"}>{option.offerId} · {option.variantId} · ×{option.quantity}</span>
            {!option.available ? <Badge tone="warning">{m.giftChoiceUnavailable}</Badge> : null}
          </label>
        ))}
        <p className="mt-1 text-[11px] text-muted">{m.giftChoiceNoSub} {m.giftChoicePending}</p>
      </div>
    </div>
  );
}

/* ————————————————————— shipping / cashback / loyalty / repeat ————————————————————— */

export function PreviewShippingFields({ reward, locale, messages, onChange }: { reward: Extract<PreviewReward, { kind: "shipping" }>; locale: PreviewLocale; messages: PreviewMessages; onChange: (reward: PreviewReward) => void }) {
  const { m } = useTexts();
  const methodMode = reward.design?.methodMode ?? (reward.targetMethods.length ? "selected" : "all");
  return (
    <div className="space-y-2" data-testid="promotion-preview-shipping">
      <div className="grid gap-2 sm:grid-cols-3">
        <Field id={`${reward.id}-ship-mode`} label={m.familyShipping}>
          <Select value={reward.mode} data-testid={`${reward.id}-ship-mode-select`} onChange={(event) => onChange({ ...reward, mode: event.target.value as "free" | "percentage" | "fixed" })}>
            <option value="free">{messages.shippingFree}</option>
            <option value="percentage">{messages.shippingPercentage}</option>
            <option value="fixed">{messages.shippingFixed}</option>
          </Select>
        </Field>
        <Field id={`${reward.id}-ship-methods`} label={m.shipAllMethods}>
          <Select value={methodMode} onChange={(event) => {
            const mode = event.target.value as "all" | "selected";
            onChange({ ...reward, targetMethods: mode === "all" ? [] : reward.targetMethods, design: { ...reward.design, methodMode: mode } });
          }}>
            <option value="all">{m.shipAllMethods}</option>
            <option value="selected">{m.shipSelectedMethods}</option>
          </Select>
        </Field>
        {reward.mode === "percentage" ? (
          <Field id={`${reward.id}-ship-pct`} label={messages.percentage}>
            <Input type="number" inputMode="decimal" min={0} max={100} step={1} dir="ltr" value={String((reward.percentageBps ?? 0) / 100)}
              onChange={(event) => onChange({ ...reward, percentageBps: Math.max(0, Math.min(100, Number(event.target.value) || 0)) * 100 })} />
          </Field>
        ) : null}
        {reward.mode === "fixed" ? (
          <Field id={`${reward.id}-ship-amount`} label={m.amountValue}>
            <Input type="number" inputMode="numeric" min={0} step={1000} dir="ltr" value={String(reward.amountMinor ?? 0)}
              onChange={(event) => onChange({ ...reward, amountMinor: Math.max(0, Number(event.target.value) || 0) })} />
          </Field>
        ) : null}
      </div>
      {methodMode === "selected" ? (
        <PreviewMultiChoice label={m.shipSelectedMethods} values={reward.targetMethods} options={previewChoiceOptions([{ id: "express", labels: { "lang-fa": "پست پیشتاز", "lang-en": "Express" } }, { id: "standard", labels: { "lang-fa": "پست عادی", "lang-en": "Standard" } }, { id: "pickup", labels: { "lang-fa": "تحویل حضوری", "lang-en": "Pickup" } }], locale)}
          locale={locale} messages={messages} onChange={(targetMethods) => onChange({ ...reward, targetMethods })} />
      ) : null}
      <p className="text-[11px] text-muted">{m.shipNoProductTarget} · {m.shipQuoteUnknown}</p>
    </div>
  );
}

export function PreviewCashbackFields({ reward, onChange }: { reward: Extract<PreviewReward, { kind: "deferred-credit" }>; onChange: (reward: PreviewReward) => void }) {
  const { m } = useTexts();
  return (
    <div className="space-y-2" data-testid="promotion-preview-cashback">
      <div className="grid gap-2 sm:grid-cols-3">
        <Field id={`${reward.id}-cb-mode`} label={m.familyCashback}>
          <Select value={reward.mode} onChange={(event) => onChange({ ...reward, mode: event.target.value as "amount" | "percentage" })}>
            <option value="percentage">{m.percentValue}</option>
            <option value="amount">{m.amountValue}</option>
          </Select>
        </Field>
        {reward.mode === "percentage" ? (
          <Field id={`${reward.id}-cb-pct`} label={m.percentValue}>
            <Input type="number" inputMode="decimal" min={0} max={100} step={1} dir="ltr" value={String((reward.percentageBps ?? 0) / 100)}
              onChange={(event) => onChange({ ...reward, percentageBps: Math.max(0, Math.min(100, Number(event.target.value) || 0)) * 100 })} />
          </Field>
        ) : (
          <Field id={`${reward.id}-cb-amount`} label={m.amountValue}>
            <Input type="number" inputMode="numeric" min={0} step={1000} dir="ltr" value={String(reward.amountMinor ?? 0)}
              onChange={(event) => onChange({ ...reward, amountMinor: Math.max(0, Number(event.target.value) || 0) })} />
          </Field>
        )}
        <Field id={`${reward.id}-cb-dest`} label={m.cbFuture}>
          <Select value={reward.destination} onChange={(event) => onChange({ ...reward, destination: event.target.value as "wallet" | "gift-card" })}>
            <option value="wallet">{m.cbPending}</option>
            <option value="gift-card">{m.cbReleased}</option>
          </Select>
        </Field>
      </div>
      <p className="text-[11px] text-muted">{m.cbNoPayable} · {m.cbBaseHint}</p>
      <p className="text-[11px] text-warning">{m.cbPendingPolicies}</p>
    </div>
  );
}

export function PreviewLoyaltyFields({ reward, onChange }: { reward: Extract<PreviewReward, { kind: "loyalty-points" }>; onChange: (reward: PreviewReward) => void }) {
  const { m } = useTexts();
  return (
    <div className="space-y-2" data-testid="promotion-preview-loyalty">
      <div className="grid gap-2 sm:grid-cols-3">
        <Field id={`${reward.id}-lp-mode`} label={m.lpPlatform}>
          <Select value={reward.mode} onChange={(event) => onChange({ ...reward, mode: event.target.value as "multiplier" | "fixed" })}>
            <option value="fixed">{m.lpFixed}</option>
            <option value="multiplier">{m.lpPerIncrement}</option>
          </Select>
        </Field>
        {reward.mode === "multiplier" ? (
          <>
            <Field id={`${reward.id}-lp-increment`} label={m.lpIncrement}>
              <Input type="number" inputMode="numeric" min={1000} step={10000} dir="ltr" value={String(reward.design?.incrementMinor ?? 100_000)}
                onChange={(event) => onChange({ ...reward, design: { ...reward.design, incrementMinor: Math.max(1000, Number(event.target.value) || 100_000) } })} />
            </Field>
            <Field id={`${reward.id}-lp-points`} label={m.lpPerIncrement}>
              <Input type="number" inputMode="numeric" min={1} step={1} dir="ltr" value={String(reward.design?.pointsPerIncrement ?? 10)}
                onChange={(event) => onChange({ ...reward, design: { ...reward.design, pointsPerIncrement: Math.max(1, Math.round(Number(event.target.value) || 1)) } })} />
            </Field>
          </>
        ) : (
          <Field id={`${reward.id}-lp-fixed`} label={m.lpFixed}>
            <Input type="number" inputMode="numeric" min={0} step={10} dir="ltr" value={String(reward.fixedPoints)}
              onChange={(event) => onChange({ ...reward, fixedPoints: Math.max(0, Math.round(Number(event.target.value) || 0)) })} />
          </Field>
        )}
      </div>
      <p className="text-[11px] text-muted">{m.lpDeferred} · {m.lpNoSellerLedger} · {m.lpExample}</p>
      <p className="text-[11px] text-warning">{m.lpP2}</p>
    </div>
  );
}

export function PreviewRepeatControl({ reward, onChange }: { reward: PreviewReward; onChange: (reward: PreviewReward) => void }) {
  const { m } = useTexts();
  const repeatable = previewRewardRepeatable(reward);
  if (!repeatable) return <p className="text-[11px] text-muted" data-testid="promotion-preview-repeat">{m.repeatNotApplicable}</p>;
  const repeatEnabled = reward.design?.repeatEnabled === true;
  return (
    <div className="grid gap-2 sm:grid-cols-3" data-testid="promotion-preview-repeat">
      <Field id={`${reward.id}-repeat`} label={m.repeatLabel}>
        <Select value={repeatEnabled ? "repeat" : "once"} onChange={(event) => onChange({ ...reward, design: { ...reward.design, repeatEnabled: event.target.value === "repeat" } })}>
          <option value="once">{m.repeatOnce}</option>
          <option value="repeat">{m.repeatTimes}</option>
        </Select>
      </Field>
      {repeatEnabled ? (
        <>
          <Field id={`${reward.id}-repeat-step`} label={m.repeatHint}>
            <Input type="number" inputMode="numeric" min={1} step={1} dir="ltr" value={String(reward.design?.repeatStep ?? 30)}
              onChange={(event) => onChange({ ...reward, design: { ...reward.design, repeatStep: Math.max(1, Math.round(Number(event.target.value) || 30)) } })} />
          </Field>
          <Field id={`${reward.id}-repeat-cap`} label={m.repeatTimes}>
            <Input type="number" inputMode="numeric" min={1} step={1} dir="ltr" value={reward.design?.repeatCap === null || reward.design?.repeatCap === undefined ? "" : String(reward.design.repeatCap)}
              placeholder={m.limitsNone}
              onChange={(event) => onChange({ ...reward, design: { ...reward.design, repeatCap: event.target.value.trim() === "" ? null : Math.max(1, Math.round(Number(event.target.value) || 1)) } })} />
          </Field>
        </>
      ) : null}
      <p className="text-[11px] text-muted sm:col-span-3">{m.repeatHint}</p>
    </div>
  );
}
