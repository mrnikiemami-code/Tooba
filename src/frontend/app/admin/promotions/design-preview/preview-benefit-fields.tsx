"use client";
import { useEffect, useState } from "react";

/** TOOBA-S11-A — family-specific benefit fields: SetPrice, gifts, shipping, Cashback, loyalty, repeat. */

import { Badge, Checkbox, Field, Input, MoneyInput, Select } from "../../../../design-system";
import { useRegistryLocale } from "../../../../lib/i18n/locale-context.tsx";
import { resolveRegistryFixtureLabel } from "../../../../lib/i18n/registry-locale-model.ts";
import { promotionPreviewMessagesFor } from "../../../../lib/i18n/promotion-preview-messages.ts";
import { PREVIEW_OFFERS, PREVIEW_SELLERS } from "./preview-fixtures-catalog.ts";
import { PreviewMultiChoice, previewRegistryChoiceOptions } from "./preview-choice.tsx";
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

export function PreviewShippingFields({ reward, locale, messages, currencyDecimals = 0, onChange, onInvalidChange }: { reward: Extract<PreviewReward, { kind: "shipping" }>; locale: PreviewLocale; messages: PreviewMessages; currencyDecimals?: number; onChange: (reward: PreviewReward) => void; onInvalidChange?: (invalid: boolean) => void }) {
  const { registry, m } = useTexts();
  const [invalidAmount, setInvalidAmount] = useState(false);
  useEffect(() => { onInvalidChange?.(invalidAmount); }, [invalidAmount, onInvalidChange]);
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
            <MoneyInput value={reward.amountMinor ?? 0} culture={registry.locale.culture} decimalPlaces={currencyDecimals} testId={`${reward.id}-ship-amount`}
              onInvalidTextChange={(text) => setInvalidAmount(text !== null)}
              onChange={(value, valid) => { if (valid) onChange({ ...reward, amountMinor: value ?? 0 }); }} />
          </Field>
        ) : null}
      </div>
      {methodMode === "selected" ? (
        <PreviewMultiChoice label={m.shipSelectedMethods} values={reward.targetMethods} options={previewRegistryChoiceOptions([{ id: "express", labels: { "lang-fa": "پست پیشتاز", "lang-en": "Express" } }, { id: "standard", labels: { "lang-fa": "پست عادی", "lang-en": "Standard" } }, { id: "pickup", labels: { "lang-fa": "تحویل حضوری", "lang-en": "Pickup" } }], registry)}
          locale={locale} messages={messages} onChange={(targetMethods) => onChange({ ...reward, targetMethods })} />
      ) : null}
      <p className="text-[11px] text-muted">{m.shipNoProductTarget} · {m.shipQuoteUnknown}</p>
    </div>
  );
}

export function PreviewCashbackFields({ reward, onChange, currencyDecimals = 0, onInvalidChange }: { reward: Extract<PreviewReward, { kind: "deferred-credit" }>; onChange: (reward: PreviewReward) => void; currencyDecimals?: number; onInvalidChange?: (invalid: boolean) => void }) {
  const { registry, m } = useTexts();
  const [invalidAmount, setInvalidAmount] = useState(false);
  useEffect(() => { onInvalidChange?.(invalidAmount); }, [invalidAmount, onInvalidChange]);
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
            <MoneyInput value={reward.amountMinor ?? 0} culture={registry.locale.culture} decimalPlaces={currencyDecimals} testId={`${reward.id}-cb-amount`}
              onInvalidTextChange={(text) => setInvalidAmount(text !== null)}
              onChange={(value, valid) => { if (valid) onChange({ ...reward, amountMinor: value ?? 0 }); }} />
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
