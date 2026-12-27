"use client";
import { useApprovedCatalog } from "./catalog-context.tsx";
import { useEffect, useState } from "react";

/** TOOBA-S11-A — family-specific benefit fields: SetPrice, gifts, shipping, Cashback, loyalty, repeat. */

import { Badge, Button, Checkbox, Field, Input, MessageBox, MoneyInput, Select } from "../../../design-system";
import { useRegistryLocale } from "../../../lib/i18n/locale-context.tsx";
import { resolveRegistryFixtureLabel } from "../../../lib/i18n/registry-locale-model.ts";
import { promotionPreviewMessagesFor } from "../../../lib/i18n/promotion-preview-messages.ts";
import { previewRegistryChoiceOptions } from "./preview-choice.tsx";
import { previewShippingMethodEntries } from "./preview-shipping-methods.ts";
import {
  PREVIEW_SHARED_BUNDLE, previewGiftChoiceIssues, previewRewardRepeatable,
  type PreviewGiftOption,
} from "./preview-model-final-preview.ts";
import type { PreviewReward } from "./preview-model-rewards.ts";
import type { PreviewLocale } from "./preview-model.ts";
import type { PreviewMessages } from "./preview-i18n.ts";

const money = (minor: number, currency: string, culture: string) =>
  `${new Intl.NumberFormat(culture).format(Math.round(minor))} ${currency}`;

function useTexts() {
  const registry = useRegistryLocale();
  return { registry, m: promotionPreviewMessagesFor(registry.locale.culture) };
}

/* ————————————————————— gifts ————————————————————— */

export function PreviewGiftFields({ reward, currency, locale, messages, onChange, lockKind = false, modeOverride }: { reward: Extract<PreviewReward, { kind: "gift-line" }>; currency: string; locale: PreviewLocale; messages: PreviewMessages; onChange: (reward: PreviewReward) => void; lockKind?: boolean; modeOverride?: "product" | "bundle" | "choice" }) {
  const { PREVIEW_OFFERS } = useApprovedCatalog();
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
              {PREVIEW_OFFERS.map((offer) => <option key={offer.id} value={offer.id}>{resolveRegistryFixtureLabel(offer.labels, registry, m.spInvalidOffer)}</option>)}
            </Select>
          </Field>
          <p className="self-end text-[11px] text-muted">{m.spProduct}: {reward.giftVariantId} · {m.spSeller}: {reward.design?.giftSellerId ?? PREVIEW_OFFERS.find((offer) => offer.id === reward.giftVariantId)?.sellerPartyId ?? m.dash} · {money(reward.giftUnitPriceMinor, currency, registry.locale.culture)}</p>
        </div>
      ) : null}
      {mode === "bundle" ? (
        <div className="space-y-1 rounded-lg border border-border p-2" data-testid="promotion-preview-gift-bundle">
          <p className="text-[11px] font-bold">{resolveRegistryFixtureLabel(PREVIEW_SHARED_BUNDLE.labels, registry, m.spBundle)} · {m.spVersion} {PREVIEW_SHARED_BUNDLE.version}</p>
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
  const { PREVIEW_OFFERS } = useApprovedCatalog();
  const { registry, m } = useTexts();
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
              {PREVIEW_OFFERS.map((offer) => <option key={offer.id} value={offer.id}>{resolveRegistryFixtureLabel(offer.labels, registry, m.spInvalidOffer)}</option>)}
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

export function PreviewShippingFields({ reward, currencyLabel, currencyDecimals = 0, onChange, onInvalidChange }: { reward: Extract<PreviewReward, { kind: "shipping" }>; locale: PreviewLocale; messages: PreviewMessages; currencyLabel?: string; currencyDecimals?: number; onChange: (reward: PreviewReward) => void; onInvalidChange?: (invalid: boolean) => void }) {
  const { registry, m } = useTexts();
  const [invalidInput, setInvalidInput] = useState(false);
  useEffect(() => { onInvalidChange?.(invalidInput); }, [invalidInput, onInvalidChange]);
  const methodMode = reward.design?.methodMode ?? (reward.targetMethods.length ? "selected" : "all");
  const catalog = useApprovedCatalog();
  const methods = previewRegistryChoiceOptions(previewShippingMethodEntries(catalog), registry);
  const unavailable = catalog.operational ? reward.targetMethods.filter(id => !methods.some(method => method.value === id)) : [];
  const segmentClass = (active: boolean) => "relative flex min-h-10 cursor-pointer items-center justify-center rounded-lg px-2 py-2 text-center text-sm transition-colors focus-within:ring-2 focus-within:ring-primary " + (active ? "bg-surface text-primary font-semibold shadow-sm" : "text-muted hover:text-foreground");
  return (
    <div className="space-y-4 text-start" data-testid="promotion-preview-shipping">
      <fieldset className="min-w-0">
        <legend className="mb-1.5 text-sm font-medium">{m.shipDiscountType}</legend>
        <div role="radiogroup" aria-label={m.shipDiscountType} className="grid grid-cols-3 max-w-2xl rounded-xl border border-border bg-secondary/40 p-1">
          {([{value:"free",label:m.shipFreeOption},{value:"percentage",label:m.shipPercentOption},{value:"fixed",label:m.shipFixedOption}] as const).map(option => (
            <label key={option.value} className={segmentClass(reward.mode === option.value)}>
              <input className="sr-only" type="radio" name={reward.id + "-shipping-mode"} checked={reward.mode === option.value} data-testid={reward.id + "-ship-mode-" + option.value} onChange={() => { setInvalidInput(false); onChange({...reward,mode:option.value}); }} />
              {option.label}
            </label>
          ))}
        </div>
      </fieldset>
      {reward.mode === "percentage" ? (
        <div className="max-w-xs">
          <Field id={reward.id + "-ship-pct"} label={m.percentValue}>
            <MoneyInput key="shipping-percent" value={reward.percentageBps === null ? null : (reward.percentageBps ?? 0) / 100} culture={registry.locale.culture} decimalPlaces={2} suffix="%" testId={reward.id + "-ship-pct"}
              onInvalidTextChange={text => setInvalidInput(text !== null)}
              onChange={(value, valid) => { const rate = value === null ? 0 : Math.round(value * 100); setInvalidInput(!valid || rate > 10000 || rate < 0); if (valid) onChange({...reward, percentageBps:rate}); }} />
          </Field>
        </div>
      ) : null}
      {reward.mode === "fixed" ? (
        <div className="max-w-xs">
          <Field id={reward.id + "-ship-amount"} label={m.amountValue}>
            <MoneyInput key="shipping-amount" value={reward.amountMinor ?? null} culture={registry.locale.culture} decimalPlaces={currencyDecimals} suffix={currencyLabel || undefined} testId={reward.id + "-ship-amount"}
              onInvalidTextChange={text => setInvalidInput(text !== null)}
              onChange={(value, valid) => { if (valid) onChange({...reward,amountMinor:value ?? 0}); }} />
          </Field>
        </div>
      ) : null}
      <fieldset className="min-w-0 border-t border-border pt-3">
        <legend className="mb-1.5 text-sm font-medium">{m.shipMethodScope}</legend>
        <div role="radiogroup" aria-label={m.shipMethodScope} className="grid grid-cols-2 max-w-xl rounded-xl border border-border bg-secondary/40 p-1">
          {([{value:"all",label:m.shipAllOption},{value:"selected",label:m.shipSelectedOption}] as const).map(option => (
            <label key={option.value} className={segmentClass(methodMode === option.value)}>
              <input className="sr-only" type="radio" name={reward.id + "-shipping-method-mode"} checked={methodMode === option.value} data-testid={reward.id + "-ship-method-" + option.value} onChange={() => onChange({...reward,targetMethods:option.value === "all" ? [] : reward.targetMethods,design:{...reward.design,methodMode:option.value}})} />
              {option.label}
            </label>
          ))}
        </div>
        {methodMode === "selected" ? (
          <div className="mt-3 space-y-2" data-testid="shipping-method-options">
            <div className="flex flex-wrap gap-x-6 gap-y-3">
              {methods.map(method => <Checkbox key={method.value} label={method.label} checked={reward.targetMethods.includes(method.value)}
                onChange={event => onChange({...reward,targetMethods:event.target.checked ? [...new Set([...reward.targetMethods,method.value])] : reward.targetMethods.filter(id => id !== method.value)})} />)}
            </div>
            {unavailable.map(id => <Checkbox key={id} label={`${m.fundingUnavailable} · ${id}`} checked
              onChange={event => { if (!event.target.checked) onChange({...reward,targetMethods:reward.targetMethods.filter(code => code !== id)}); }} />)}
            {catalog.operational ? (!methods.length || unavailable.length > 0 ? <p role="alert" className="text-xs text-muted">{m.scopeInvalidReference}</p> : null)
              : <p className="text-xs text-muted">{m.shipSampleMethodsNote}</p>}
          </div>
        ) : null}
      </fieldset>
    </div>
  );
}

export function PreviewCashbackFields({ reward, onChange, currencyLabel, currencyDecimals = 0, onInvalidChange }: { reward: Extract<PreviewReward, { kind: "deferred-credit" }>; onChange: (reward: PreviewReward) => void; currencyLabel?: string; currencyDecimals?: number; onInvalidChange?: (invalid: boolean) => void }) {
  const { registry, m } = useTexts();
  const culture = registry.locale.culture;
  const [invalid, setInvalid] = useState({ value: false, cap: false, days: false });
  const [legacyConfirm, setLegacyConfirm] = useState(false);
  const days = reward.design?.creditExpiryDays;
  const [expiryMode, setExpiryMode] = useState<"unlimited" | "thirty" | "custom">(() => days === null ? "unlimited" : days === 30 ? "thirty" : "custom");
  const [customDays, setCustomDays] = useState<number | null>(() => typeof days === "number" && days > 0 && days !== 30 ? days : null);
  const [capMemory, setCapMemory] = useState<number | null>(reward.design?.creditCapMinor ?? null);
  const invalidInput = invalid.value || (reward.mode === "percentage" && invalid.cap) || (expiryMode === "custom" && invalid.days);
  useEffect(() => { onInvalidChange?.(invalidInput); }, [invalidInput, onInvalidChange]);
  const setFieldInvalid = (field: keyof typeof invalid, value: boolean) => setInvalid(old => ({ ...old, [field]: value }));
  const patchDesign = (patch: Partial<NonNullable<typeof reward.design>>) => onChange({ ...reward, design: { ...reward.design, ...patch } });
  const segmentClass = (active: boolean) => "relative flex min-h-10 cursor-pointer items-center justify-center rounded-lg px-2 py-2 text-center text-sm transition-colors focus-within:ring-2 focus-within:ring-primary " + (active ? "bg-surface text-primary font-semibold shadow-sm" : "text-muted hover:text-foreground");
  const segment = <T extends string,>(name: string, label: string, value: T, options: readonly {value:T;label:string}[], change:(value:T)=>void) => (
    <fieldset className="min-w-0">
      <legend className="mb-1.5 text-sm font-medium">{label}</legend>
      <div role="radiogroup" aria-label={label} className={`grid ${options.length === 3 ? "grid-cols-3" : "grid-cols-2"} max-w-2xl rounded-xl border border-border bg-secondary/40 p-1`}>
        {options.map(option => <label key={option.value} className={segmentClass(value === option.value)}>
          <input className="sr-only" type="radio" name={reward.id + "-" + name} checked={value === option.value} data-testid={reward.id + "-" + name + "-" + option.value} onChange={() => change(option.value)} />
          {option.label}
        </label>)}
      </div>
    </fieldset>
  );
  if (reward.design?.creditVersion !== 2) {
    const value = reward.mode === "percentage" ? (reward.percentageBps ?? 0) / 100 : reward.amountMinor ?? 0;
    const repair = () => {
      onChange({
        ...reward,
        destination: "wallet",
        design: {
          ...reward.design,
          creditVersion: 2,
          creditCapMinor: null,
          creditExpiryDays: 30,
          repeatEnabled: false,
          repeatStep: undefined,
          repeatCap: undefined,
        },
      });
      setExpiryMode("thirty");
      setCustomDays(null);
      setCapMemory(null);
      setInvalid({ value: false, cap: false, days: false });
      setLegacyConfirm(false);
    };
    return <div className="space-y-3" data-testid="promotion-preview-cashback">
      <div data-testid="cashback-legacy-readonly">
        <p role="note" className="rounded-lg border border-warning/40 bg-warning/5 p-3 text-xs text-warning">{m.cbLegacyPolicyNote}</p>
        <p className="mt-2 text-sm" data-testid="cashback-legacy-value">{new Intl.NumberFormat(culture).format(value)} {reward.mode === "percentage" ? "%" : currencyLabel}</p>
        <Button type="button" tone="secondary" className="mt-2 min-h-9 px-3 text-xs" data-testid="cashback-legacy-repair-open" onClick={() => setLegacyConfirm(true)}>
          {m.cbLegacyRepair}
        </Button>
      </div>
      <MessageBox tone="warning" open={legacyConfirm} title={m.cbLegacyRepairTitle} text={m.cbLegacyRepairText} testId="cashback-legacy-repair-confirmation"
        onClose={() => setLegacyConfirm(false)}
        actions={<>
          <Button type="button" tone="secondary" data-testid="cashback-legacy-repair-cancel" onClick={() => setLegacyConfirm(false)}>{m.cbLegacyRepairCancel}</Button>
          <Button type="button" tone="primary" data-testid="cashback-legacy-repair-confirm" onClick={repair}>{m.cbLegacyRepairConfirm}</Button>
        </>} />
    </div>;
  }
  return (
    <div className="space-y-4 text-start" data-testid="promotion-preview-cashback">
      {segment("cb-mode", m.cbCreditType, reward.mode, [{value:"percentage",label:m.cbPercentOption},{value:"amount",label:m.cbFixedOption}], mode => {
        setInvalid(old => ({ ...old, value:false, cap:false }));
        onChange({ ...reward, mode, design: { ...reward.design, creditCapMinor: mode === "percentage" ? capMemory : null } });
      })}
      <div className="grid max-w-2xl gap-3 sm:grid-cols-2">
        {reward.mode === "percentage" ? (
          <>
            <Field id={reward.id + "-cb-pct"} label={m.cbRateLabel}>
              <MoneyInput key="credit-percent" value={reward.percentageBps == null ? null : reward.percentageBps / 100} culture={culture} decimalPlaces={2} suffix="%" testId={reward.id + "-cb-pct"}
                onInvalidTextChange={text => setFieldInvalid("value", text !== null)}
                onChange={(value, valid) => { const rate = Math.round((value ?? 0) * 100); const ok = valid && value !== null && Number.isSafeInteger(rate) && rate > 0 && rate <= 10000; setFieldInvalid("value", !ok); if (ok) onChange({ ...reward, percentageBps: rate }); }} />
            </Field>
            <Field id={reward.id + "-cb-cap"} label={m.cbCapLabel}>
              <MoneyInput value={reward.design.creditCapMinor ?? null} culture={culture} decimalPlaces={currencyDecimals} suffix={currencyLabel || undefined} testId={reward.id + "-cb-cap"}
                onInvalidTextChange={text => setFieldInvalid("cap", text !== null)}
                onChange={(value, valid) => { const ok = valid && (value === null || (Number.isSafeInteger(value) && value > 0)); setFieldInvalid("cap", !ok); if (ok) { setCapMemory(value); patchDesign({ creditCapMinor: value }); } }} />
            </Field>
          </>
        ) : (
          <Field id={reward.id + "-cb-amount"} label={m.cbAmountLabel}>
            <MoneyInput key="credit-amount" value={reward.amountMinor ?? null} culture={culture} decimalPlaces={currencyDecimals} suffix={currencyLabel || undefined} testId={reward.id + "-cb-amount"}
              onInvalidTextChange={text => setFieldInvalid("value", text !== null)}
              onChange={(value, valid) => { const ok = valid && value !== null && Number.isSafeInteger(value) && value > 0; setFieldInvalid("value", !ok); if (ok) onChange({ ...reward, amountMinor: value }); }} />
          </Field>
        )}
      </div>
      <div className="border-t border-border pt-3 space-y-3">
        {segment("cb-expiry", m.cbValidityLabel, expiryMode, [{value:"unlimited",label:m.cbUnlimited},{value:"thirty",label:m.cbThirtyDays},{value:"custom",label:m.cbCustomDays}], mode => {
          setExpiryMode(mode); setFieldInvalid("days", false);
          patchDesign({ creditExpiryDays: mode === "unlimited" ? null : mode === "thirty" ? 30 : customDays ?? 0 });
        })}
        {expiryMode === "custom" ? <div className="max-w-xs">
          <Field id={reward.id + "-cb-days"} label={m.cbDaysLabel}>
            <MoneyInput key="credit-days" value={days === 0 || days == null ? null : days} culture={culture} decimalPlaces={0} testId={reward.id + "-cb-days"}
              onInvalidTextChange={text => setFieldInvalid("days", text !== null)}
              onChange={(value, valid) => { const ok = valid && value !== null && Number.isSafeInteger(value) && value > 0; setFieldInvalid("days", !ok); if (ok) { setCustomDays(value); patchDesign({ creditExpiryDays: value }); } }} />
          </Field>
        </div> : null}
      </div>
      <p role="note" className="text-xs text-muted">{m.cbReleasePolicyNote}</p>
    </div>
  );
}

export function PreviewLoyaltyFields({ reward, onChange, currencyLabel, currencyDecimals = 0, onInvalidChange }: { reward: Extract<PreviewReward, { kind: "loyalty-points" }>; onChange: (reward: PreviewReward) => void; currencyLabel?: string; currencyDecimals?: number; onInvalidChange?: (invalid: boolean) => void }) {
  const { registry, m } = useTexts();
  const culture = registry.locale.culture;
  const fmt = new Intl.NumberFormat(culture);
  // Per-field validity and raw invalid text survive mode switching/unmount so hidden input stays blocking.
  const [invalid, setInvalid] = useState({ fixed: false, pointsPer: false, increment: false });
  const [raw, setRaw] = useState<{ fixed: string | null; pointsPer: string | null; increment: string | null }>({ fixed: null, pointsPer: null, increment: null });
  const [legacyConfirm, setLegacyConfirm] = useState(false);
  const incrementPrecisionBlocked = reward.mode === "multiplier" && currencyDecimals !== 0;
  const activeInvalid = invalid.fixed || invalid.pointsPer || invalid.increment || incrementPrecisionBlocked;
  useEffect(() => { onInvalidChange?.(activeInvalid); }, [activeInvalid, onInvalidChange]);
  const setFieldInvalid = (field: keyof typeof invalid, value: boolean) => setInvalid(old => ({ ...old, [field]: value }));
  const setFieldRaw = (field: keyof typeof raw, text: string | null) => setRaw(old => ({ ...old, [field]: text }));
  const patchDesign = (patch: Partial<NonNullable<typeof reward.design>>) => onChange({ ...reward, design: { ...reward.design, ...patch } });
  const segmentClass = (active: boolean) => "relative flex min-h-10 cursor-pointer items-center justify-center rounded-lg px-2 py-2 text-center text-sm transition-colors focus-within:ring-2 focus-within:ring-primary " + (active ? "bg-surface text-primary font-semibold shadow-sm" : "text-muted hover:text-foreground");
  if (reward.design?.loyaltyVersion !== 2) {
    const repair = () => {
      onChange({ ...reward, multiplier: 1, design: { ...reward.design, loyaltyVersion: 2, incrementMinor: 0, pointsPerIncrement: 0, repeatEnabled: false, repeatStep: undefined, repeatCap: undefined } });
      setInvalid({ fixed: false, pointsPer: false, increment: false }); setRaw({ fixed: null, pointsPer: null, increment: null }); setLegacyConfirm(false);
    };
    return <div className="space-y-3" data-testid="promotion-preview-loyalty">
      <p role="note" className="rounded-lg border border-warning/40 bg-warning/5 p-3 text-xs text-warning">{m.lpLegacyNote}</p>
      <p className="text-sm">{reward.mode === "fixed" ? m.lpSummaryFixed.replace("{points}", fmt.format(reward.fixedPoints)) : fmt.format(reward.multiplier) + " ×"}</p>
      <Button type="button" tone="secondary" data-testid="loyalty-legacy-repair-open" onClick={() => setLegacyConfirm(true)}>{m.lpLegacyRepair}</Button>
      <MessageBox tone="warning" open={legacyConfirm} title={m.lpLegacyRepairTitle} text={m.lpLegacyRepairText} testId="loyalty-legacy-repair-confirmation" onClose={() => setLegacyConfirm(false)}
        actions={<><Button type="button" tone="secondary" onClick={() => setLegacyConfirm(false)}>{m.cbLegacyRepairCancel}</Button><Button type="button" tone="primary" onClick={repair}>{m.cbLegacyRepairConfirm}</Button></>} />
    </div>;
  }
  const fixedPoints = reward.fixedPoints;
  const pointsPer = reward.design.pointsPerIncrement ?? 0;
  return (
    <div className="space-y-4 text-start" data-testid="promotion-preview-loyalty">
      <fieldset className="min-w-0">
        <legend className="mb-1.5 text-sm font-medium">{m.lpCalculation}</legend>
        <div role="radiogroup" aria-label={m.lpCalculation} className="grid grid-cols-2 max-w-2xl rounded-xl border border-border bg-secondary/40 p-1">
          {([{value:"fixed",label:m.lpFixed},{value:"multiplier",label:m.lpSpendOption}] as const).map(option => (
            <label key={option.value} className={segmentClass(reward.mode === option.value)}>
              <input className="sr-only" type="radio" name={reward.id + "-lp-mode"} checked={reward.mode === option.value} data-testid={reward.id + "-lp-mode-" + option.value} onChange={() => onChange({...reward,mode:option.value})} />
              {option.label}
            </label>
          ))}
        </div>
      </fieldset>
      <div className="grid max-w-2xl gap-3 sm:grid-cols-2">
        {reward.mode === "multiplier" ? (
          <Field id={reward.id + "-lp-increment"} label={m.lpSpendAmount}>
            <MoneyInput value={reward.design.incrementMinor || null} culture={culture} decimalPlaces={currencyDecimals} suffix={currencyLabel || undefined} testId={reward.id + "-lp-increment"}
              invalidText={raw.increment}
              onInvalidTextChange={text => { setFieldRaw("increment", text); setFieldInvalid("increment", text !== null); }}
              onChange={(value, valid) => {
                const ok = valid && value !== null && Number.isSafeInteger(value) && value > 0 && currencyDecimals === 0;
                setFieldInvalid("increment", !ok);
                if (valid) patchDesign({ incrementMinor: value ?? 0 });
              }} />
          </Field>
        ) : null}
        {reward.mode === "fixed" ? (
          <Field id={reward.id + "-lp-points"} label={m.lpFixed}>
            <MoneyInput key="lp-points-fixed" value={fixedPoints || null} culture={culture} decimalPlaces={0} testId={reward.id + "-lp-points"}
              invalidText={raw.fixed}
              onInvalidTextChange={text => { setFieldRaw("fixed", text); setFieldInvalid("fixed", text !== null); }}
              onChange={(value, valid) => {
                const ok = valid && value !== null && Number.isSafeInteger(value) && value > 0;
                setFieldInvalid("fixed", !ok);
                if (valid) onChange({...reward,fixedPoints:value ?? 0});
              }} />
          </Field>
        ) : (
          <Field id={reward.id + "-lp-points"} label={m.lpPointsLabel}>
            <MoneyInput key="lp-points-spend" value={pointsPer || null} culture={culture} decimalPlaces={0} testId={reward.id + "-lp-points"}
              invalidText={raw.pointsPer}
              onInvalidTextChange={text => { setFieldRaw("pointsPer", text); setFieldInvalid("pointsPer", text !== null); }}
              onChange={(value, valid) => {
                const ok = valid && value !== null && Number.isSafeInteger(value) && value > 0;
                setFieldInvalid("pointsPer", !ok);
                if (valid) patchDesign({ pointsPerIncrement: value ?? 0 });
              }} />
          </Field>
        )}
      </div>
      {reward.mode === "multiplier" && incrementPrecisionBlocked ? (
        <p role="alert" className="text-xs text-danger" data-testid="loyalty-precision-unsupported">{m.lpInvalid}</p>
      ) : null}
      <p role="note" className="text-xs text-muted">{m.lpReleaseNote}</p>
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
