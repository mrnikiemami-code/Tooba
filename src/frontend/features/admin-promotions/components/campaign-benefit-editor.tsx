"use client";

import { useState } from "react";
import { Button, Field, Input, MoneyInput, Select } from "../../../design-system";
import { promotionReferenceMessagesFor } from "../../../lib/i18n/messages.ts";
import type { PartnerReferenceMessages } from "../../../lib/i18n/partner-reference-messages.ts";
import type {
  CampaignContractBenefitInput,
  CampaignContractTierCapInput, CampaignContractTierComponentInput, CampaignContractTierInput,
} from "../api/campaign-contract-api.ts";
import {
  contractBenefitFamilies, contractCreditExpiryKinds, contractCreditKinds, contractFixedModes,
  contractGiftRowKinds, contractLoyaltyAwardModes, contractShippingKinds, contractShippingScopes,
  contractTierBases, contractTierComponentKinds, contractTierModes, newContractBenefit,
  newContractSetPriceTarget, newContractTier, newContractTierCap,
  newContractTierComponent, newContractTieredBenefit,
} from "../api/contract-draft.ts";
import { CampaignCatalogReferencePicker } from "./campaign-catalog-reference-picker.tsx";
import {
  bundleSeller, GiftRowsField, offerCurrency, offerName, offerPrice, offerSeller, useReferenceRows,
} from "./campaign-gift-rows-field.tsx";

export type CampaignBenefitEditorProps = {
  benefit: CampaignContractBenefitInput;
  index: number;
  currency: string;
  busy: boolean;
  copy: PartnerReferenceMessages;
  culture: string;
  optionLabel: (token: string | null) => string;
  onChange: (patch: Partial<CampaignContractBenefitInput>) => void;
  onReplace: (replacement: CampaignContractBenefitInput) => void;
  onRemove: () => void;
};

const numeric = (raw: string): number | null => raw.trim() === "" ? null : Number(raw);

function TierEditor(props: {
  benefit: CampaignContractBenefitInput;
  busy: boolean;
  copy: PartnerReferenceMessages;
  optionLabel: (token: string | null) => string;
  culture: string;
  currency: string;
  onChange: (patch: Partial<CampaignContractBenefitInput>) => void;
}) {
  const { benefit, busy, copy, optionLabel, culture, currency, onChange } = props;
  const basis = benefit.tierBasis ?? "quantity";
  const updateTier = (tierId: string, patch: Partial<CampaignContractTierInput>) =>
    onChange({ tiers: benefit.tiers.map(tier => tier.tierId === tierId ? { ...tier, ...patch } : tier) });
  const updateComponent = (tier: CampaignContractTierInput, componentId: string,
      patch: Partial<CampaignContractTierComponentInput>) =>
    updateTier(tier.tierId, {
      components: tier.components.map(component =>
        component.componentId === componentId ? { ...component, ...patch } : component),
    });
  const updateCap = (tier: CampaignContractTierInput, capId: string, patch: Partial<CampaignContractTierCapInput>) =>
    updateTier(tier.tierId, { caps: tier.caps.map(cap => cap.capId === capId ? { ...cap, ...patch } : cap) });
  const changeCapTarget = (tier: CampaignContractTierInput, capId: string, targetKind: string) => {
    const next = newContractTierCap(
      targetKind as "component" | "gift_row" | "aggregate",
      targetKind === "component" ? tier.components[0]?.componentId ?? null : null,
      targetKind === "gift_row" ? tier.gifts[0]?.rowId ?? null : null);
    const previous = tier.caps.find(cap => cap.capId === capId);
    updateTier(tier.tierId, {
      caps: tier.caps.map(cap => cap.capId === capId
        ? { ...next, capId: cap.capId, capAmount: previous?.capAmount ?? null } : cap),
    });
  };
  const availableCapKinds = (tier: CampaignContractTierInput) => [
    ...(tier.components.length > 0 ? ["component"] : []),
    ...(tier.gifts.length > 0 ? ["gift_row"] : []),
    ...(tier.components.length >= 2 ? ["aggregate"] : []),
  ];
  const addCap = (tier: CampaignContractTierInput) => {
    const kinds = availableCapKinds(tier);
    const kind = kinds[0];
    if (!kind) return;
    updateTier(tier.tierId, {
      caps: [...tier.caps, newContractTierCap(
        kind as "component" | "gift_row" | "aggregate",
        kind === "component" ? tier.components[0]?.componentId ?? null : null,
        kind === "gift_row" ? tier.gifts[0]?.rowId ?? null : null)],
    });
  };
  return <div className="space-y-3 sm:col-span-4">
    <div className="grid gap-2 sm:grid-cols-3">
      <Field id={"tier-basis-" + benefit.benefitId} label={copy.contractTierBasis}>
        <Select value={basis} disabled={busy} onChange={event => {
          const nextBasis = event.target.value;
          onChange({
            tierBasis: nextBasis,
            tiers: benefit.tiers.map(tier => nextBasis === "quantity"
              ? { ...tier, basis: nextBasis, quantityFrom: tier.quantityFrom ?? 1, quantityTo: tier.quantityTo ?? 1, spendFromMinor: null, spendToMinor: null }
              : { ...tier, basis: nextBasis, spendFromMinor: tier.spendFromMinor ?? 1000, spendToMinor: tier.spendToMinor ?? 1000, quantityFrom: null, quantityTo: null }),
          });
        }}>
          {contractTierBases.map(token => <option key={token} value={token}>{optionLabel(token)}</option>)}
        </Select>
      </Field>
      <Field id={"tier-mode-" + benefit.benefitId} label={copy.contractTierMode}>
        <Select value={benefit.tierMode ?? "cumulative"} disabled={busy}
          onChange={event => onChange({ tierMode: event.target.value })}>
          {contractTierModes.map(token => <option key={token} value={token}>{optionLabel(token)}</option>)}
        </Select>
      </Field>
      <Field id={"tier-precision-" + benefit.benefitId} label={copy.contractQuantityPrecision}>
        <Input type="number" min={0} max={6} step={1} dir="ltr" disabled={busy} value={benefit.quantityPrecision ?? ""}
          onChange={event => onChange({ quantityPrecision: numeric(event.target.value) })} />
      </Field>
    </div>
    <h3 className="text-sm font-medium">{copy.contractTiersTitle}</h3>
    {benefit.tiers.map((tier, tierIndex) => <div key={tier.tierId} className="space-y-2 rounded-ds border border-border p-2">
      <div className="grid gap-2 sm:grid-cols-4">
        <Field id={"tier-from-" + tierIndex} label={copy.contractTierFrom}>
          <Input type="number" min={1} step={1} dir="ltr" disabled={busy}
            value={(basis === "quantity" ? tier.quantityFrom : tier.spendFromMinor) ?? ""}
            onChange={event => updateTier(tier.tierId, basis === "quantity"
              ? { quantityFrom: numeric(event.target.value) } : { spendFromMinor: numeric(event.target.value) })} />
        </Field>
        <Field id={"tier-to-" + tierIndex} label={copy.contractTierTo}>
          <Input type="number" min={1} step={1} dir="ltr" disabled={busy}
            value={(basis === "quantity" ? tier.quantityTo : tier.spendToMinor) ?? ""}
            onChange={event => updateTier(tier.tierId, basis === "quantity"
              ? { quantityTo: numeric(event.target.value) } : { spendToMinor: numeric(event.target.value) })} />
        </Field>
        <div className="flex items-end sm:col-span-2">
          <Button type="button" tone="secondary" disabled={busy || benefit.tiers.length <= 1}
            onClick={() => onChange({ tiers: benefit.tiers.filter(item => item.tierId !== tier.tierId) })}>
            {copy.contractTierRemove}
          </Button>
        </div>
      </div>
      <div className="space-y-2">
        <p className="text-xs font-medium">{copy.contractTierComponentsTitle}</p>
        {tier.components.map((component) => <div key={component.componentId}
          className="grid gap-2 rounded-ds border border-border p-2 sm:grid-cols-3">
          <p className="self-end text-sm">{optionLabel(component.componentKind)}</p>
          {component.componentKind === "percentage"
            ? <Field id={"tier-comp-bps-" + component.componentId} label={copy.contractPercentageBps}>
              <fieldset disabled={busy}>
                <MoneyInput value={component.percentageBps == null ? null : component.percentageBps / 100}
                  culture={culture} decimalPlaces={2} suffix="%" testId={"tier-comp-bps-" + component.componentId}
                  onInvalidTextChange={text => { if (text !== null) updateComponent(tier, component.componentId, { percentageBps: null }); }}
                  onChange={(value, valid) => updateComponent(tier, component.componentId, {
                    percentageBps: valid && value !== null ? Math.round(value * 100) : null,
                  })} />
              </fieldset>
            </Field>
            : <Field id={"tier-comp-amount-" + component.componentId} label={copy.contractAmountMinor}>
              <Input type="number" min={1} step={1} dir="ltr" disabled={busy} value={component.amountMinor ?? ""}
                onChange={event => updateComponent(tier, component.componentId, { amountMinor: numeric(event.target.value) })} />
            </Field>}
          <div className="flex items-end">
            <Button type="button" tone="secondary" disabled={busy}
              onClick={() => updateTier(tier.tierId, {
                components: tier.components.filter(item => item.componentId !== component.componentId),
              })}>{copy.contractTierComponentRemove}</Button>
          </div>
        </div>)}
        <div className="flex flex-wrap gap-2">
          {contractTierComponentKinds.filter(kind => !tier.components.some(component => component.componentKind === kind))
            .map((kind, kindIndex) => <Button key={kind} type="button" tone="secondary" disabled={busy}
              onClick={() => updateTier(tier.tierId, { components: [...tier.components, newContractTierComponent(kind)] })}
              data-testid={"tier-component-add-" + tierIndex + "-" + kindIndex}>
              {copy.contractTierComponentAdd}: {optionLabel(kind)}
            </Button>)}
        </div>
      </div>
      <div className="space-y-2" data-testid={"tier-caps-" + tierIndex}>
        <p className="text-xs font-medium">{copy.contractTierCapsTitle}</p>
        {tier.caps.length === 0 && <p className="text-xs text-muted">{copy.contractTierCapNone}</p>}
        {tier.caps.map(cap => <div key={cap.capId}
          className="grid gap-2 rounded-ds border border-border p-2 sm:grid-cols-4">
          <Field id={"tier-cap-kind-" + cap.capId} label={copy.contractTierCapTarget}>
            <Select value={cap.targetKind} disabled={busy}
              onChange={event => changeCapTarget(tier, cap.capId, event.target.value)}>
              {availableCapKinds(tier).map(kind => <option key={kind} value={kind}>{optionLabel(kind)}</option>)}
            </Select>
          </Field>
          <Field id={"tier-cap-ref-" + cap.capId} label={copy.contractTierCapTargetRef}>
            {cap.targetKind === "component"
              ? <Select value={cap.componentId ?? ""} disabled={busy}
                onChange={event => updateCap(tier, cap.capId, { componentId: event.target.value })}>
                {tier.components.map(component => <option key={component.componentId} value={component.componentId}>
                  {optionLabel(component.componentKind)} · {component.componentId.slice(0, 8)}
                </option>)}
              </Select>
              : cap.targetKind === "gift_row"
                ? <Select value={cap.tierGiftId ?? ""} disabled={busy}
                  onChange={event => updateCap(tier, cap.capId, { tierGiftId: event.target.value })}>
                  {tier.gifts.map(gift => <option key={gift.rowId} value={gift.rowId}>
                    {optionLabel(gift.rowKind)} · {gift.rowId.slice(0, 8)}
                  </option>)}
                </Select>
                : <Input value={optionLabel("aggregate")} disabled readOnly dir="ltr" />}
          </Field>
          <Field id={"tier-cap-amount-" + cap.capId} label={copy.contractTierCapAmount}>
            <Input type="number" min={0} step={1} dir="ltr" disabled={busy} value={cap.capAmount ?? ""}
              onChange={event => updateCap(tier, cap.capId, { capAmount: numeric(event.target.value) })} />
          </Field>
          <div className="flex items-end">
            <Button type="button" tone="secondary" disabled={busy}
              onClick={() => updateTier(tier.tierId, { caps: tier.caps.filter(item => item.capId !== cap.capId) })}>
              {copy.contractTierCapRemove}
            </Button>
          </div>
        </div>)}
        <Button type="button" tone="secondary" disabled={busy || availableCapKinds(tier).length === 0}
          onClick={() => addCap(tier)} data-testid={"tier-cap-add-" + tierIndex}>
          {copy.contractTierCapAdd}
        </Button>
      </div>
      <div className="space-y-2">
        <p className="text-xs font-medium">{copy.contractTierGiftsTitle}</p>
        <GiftRowsField rows={tier.gifts} allowedKinds={contractGiftRowKinds} minRows={0} maxRows={20}
          lockQuantity={false} busy={busy} copy={copy} culture={culture} currency={currency} optionLabel={optionLabel}
          addLabel={copy.contractTierGiftsAdd} removeLabel={copy.contractTierGiftRemove}
          onChange={gifts => updateTier(tier.tierId, { gifts })} />
      </div>
    </div>)}
    <Button type="button" tone="secondary" disabled={busy}
      onClick={() => onChange({ tiers: [...benefit.tiers, newContractTier(basis)] })} data-testid="tier-add">
      {copy.contractTierAdd}
    </Button>
  </div>;
}

export function CampaignBenefitEditor(props: CampaignBenefitEditorProps) {
  const { benefit, index, currency, busy, copy, culture, optionLabel } = props;
  const patch = props.onChange;
  const m = promotionReferenceMessagesFor(culture);
  const [bundlePickerOpen, setBundlePickerOpen] = useState(false);
  const [targetPickerId, setTargetPickerId] = useState<string | null>(null);
  const referenceRows = useReferenceRows(
    benefit.setPriceTargets.flatMap(target => target.offerId === null ? [] : [target.offerId]),
    benefit.setPriceVariant === "bundle" ? [benefit.bundleId ?? ""] : []);
  const referenceFor = (id: string | null | undefined) => {
    const key = id?.trim().toLowerCase();
    return key ? referenceRows[key] : undefined;
  };
  const bundleRef = benefit.bundleId ? referenceFor(benefit.bundleId) : undefined;
  // The approved Items workspace owns scoped matrices. The legacy editor must never replace their typed rows.
  if (benefit.setPriceScopeMode === "items" || benefit.setPriceTargets.some(target => target.targetKind === "bundle"))
    return <p role="note" className="text-sm text-muted">{copy.contractReferenceUnavailable}</p>;

  const changeFamily = (family: string) => {
    const replacement = benefit.form === "tiered"
      ? newContractTieredBenefit(family)
      : newContractBenefit(family);
    props.onReplace({ ...replacement, benefitId: benefit.benefitId });
  };

  return <div className="space-y-3 rounded-ds border border-border p-2" data-testid={"campaign-contract-benefit-" + index}>
    <div className="flex flex-wrap items-end justify-between gap-2">
      <div className="grid flex-1 gap-2 sm:grid-cols-3">
        <Field id={"benefit-family-" + index} label={copy.contractBenefitFamily}>
          <Select value={benefit.family ?? "percentage_off"} disabled={busy} onChange={event => changeFamily(event.target.value)}>
            {contractBenefitFamilies.map(family => <option key={family} value={family}>{optionLabel(family)}</option>)}
          </Select>
        </Field>
        <Field id={"benefit-form-" + index} label={copy.contractForm}>
          <Select value={benefit.form} disabled={busy} onChange={event => {
            const replacement = event.target.value === "tiered"
              ? newContractTieredBenefit(benefit.family ?? "percentage_off")
              : newContractBenefit(benefit.family ?? "percentage_off");
            props.onReplace({ ...replacement, benefitId: benefit.benefitId });
          }}>
            <option value="single">{optionLabel("single")}</option>
            <option value="tiered">{optionLabel("tiered")}</option>
          </Select>
        </Field>
        <div className="flex items-end justify-end">
          <Button type="button" tone="secondary" disabled={busy} onClick={props.onRemove}>{copy.contractBenefitRemove}</Button>
        </div>
      </div>
    </div>

    {benefit.form === "tiered" && <TierEditor benefit={benefit} busy={busy} copy={copy} optionLabel={optionLabel}
      culture={culture} currency={currency} onChange={patch} />}

    {benefit.form === "single" && benefit.family === "percentage_off" && <div className="grid gap-2 sm:grid-cols-3">
      <Field id={"benefit-bps-" + index} label={copy.contractPercentageBps}>
        <fieldset disabled={busy}>
          <MoneyInput value={benefit.percentageBps == null ? null : benefit.percentageBps / 100}
            culture={culture} decimalPlaces={2} suffix="%" testId={"benefit-bps-" + index}
            onInvalidTextChange={text => { if (text !== null) patch({ percentageBps: null }); }}
            onChange={(value, valid) => patch({ percentageBps: valid && value !== null ? Math.round(value * 100) : null })} />
        </fieldset>
      </Field>
    </div>}

    {benefit.form === "single" && benefit.family === "fixed_amount_off" && (benefit.fixedMode === "repeating_combination"
      ? <p className="text-xs text-muted">{copy.contractBenefitReadOnly}</p>
      : <div className="grid gap-2 sm:grid-cols-3">
        <Field id={"benefit-amount-" + index} label={copy.contractAmountMinor}>
          <Input type="number" min={1} step={1} dir="ltr" disabled={busy} value={benefit.amountMinor ?? 0}
            onChange={event => patch({ amountMinor: Number(event.target.value) })} />
        </Field>
        <Field id={"benefit-fixed-mode-" + index} label={copy.contractFixedMode}>
          <Select value={benefit.fixedMode ?? "total"} disabled={busy}
            onChange={event => patch({ fixedMode: event.target.value, receiptMode: "once" })}>
            {contractFixedModes.filter(mode => mode !== "repeating_combination")
              .map(mode => <option key={mode} value={mode}>{optionLabel(mode)}</option>)}
          </Select>
        </Field>
      </div>)}

    {benefit.form === "single" && benefit.family === "set_price" && <>
      <Field id={"benefit-setprice-variant-" + index} label={copy.contractSetPriceVariant}>
        <Select value={benefit.setPriceVariant ?? "unit"} disabled={busy} onChange={event => {
          const setPriceVariant = event.target.value;
          patch(setPriceVariant === "bundle"
            ? { setPriceVariant, setPriceTargets: [], bundleId: benefit.bundleId ?? "", bundleRevision: benefit.bundleRevision ?? 1 }
            : { setPriceVariant, bundleId: null, bundleRevision: null, bundleCompositionMode: null, chooseNCount: null, bundlePriceMinor: null,
              setPriceTargets: benefit.setPriceTargets.length > 0 ? benefit.setPriceTargets : [newContractSetPriceTarget(currency)] });
        }}>
          <option value="unit">{optionLabel("unit")}</option>
          <option value="bundle">{optionLabel("bundle")}</option>
        </Select>
      </Field>
      {benefit.setPriceVariant === "bundle"
        ? <div className="grid gap-2 sm:grid-cols-3">
          <div className="space-y-1 sm:col-span-3">
            <p className="text-sm break-words" data-testid={"benefit-bundle-display-" + index}>
              {bundleRef ? bundleRef.label : (benefit.bundleId || m.refDash)}
            </p>
            {bundleRef?.bundle && <p className="text-[11px] text-muted">
              {bundleSeller(bundleRef) || m.refDash}
              {" · "}{bundleRef.bundle.currency || m.refDash}
              {" · rev "}{bundleRef.bundle.bundleRevision ?? benefit.bundleRevision ?? 1}
            </p>}
            <Button type="button" tone="secondary" disabled={busy} onClick={() => setBundlePickerOpen(true)}
              data-testid={"benefit-bundle-pick-" + index}>
              {benefit.bundleId ? copy.contractChange : copy.contractSelectBundle}
            </Button>
          </div>
          {bundlePickerOpen && <div className="sm:col-span-3">
            <CampaignCatalogReferencePicker
              kind="bundle"
              single
              requiredCurrency={currency}
              disabled={busy}
              title={copy.contractBundlePickerTitle}
              initialSelected={bundleRef ? [bundleRef] : undefined}
              onConfirm={selected => {
                const picked = selected[0];
                if (!picked) return;
                const mode = picked.bundle?.compositionMode === "fixed_all_of" ? "fixed_all_of"
                  : picked.bundle?.compositionMode === "choose_n" ? "choose_n"
                  : benefit.bundleCompositionMode === "fixed" ? "fixed_all_of"
                  : benefit.bundleCompositionMode ?? null;
                patch({
                  bundleId: picked.id,
                  bundleRevision: picked.bundle?.bundleRevision ?? 1,
                  bundleCompositionMode: mode,
                });
                setBundlePickerOpen(false);
              }}
              onClose={() => { setBundlePickerOpen(false); }} />
          </div>}
          <Field id={"benefit-bundle-mode-" + index} label={copy.contractBundleCompositionMode}>
            <Select value={benefit.bundleCompositionMode === "fixed" ? "fixed_all_of" : benefit.bundleCompositionMode ?? ""}
              disabled={busy}
              onChange={event => patch({ bundleCompositionMode: event.target.value || null })}>
              <option value="">—</option>
              <option value="fixed_all_of">{copy.contractCompositionFixed}</option>
              <option value="choose_n">{copy.contractCompositionChooseN}</option>
            </Select>
          </Field>
          <Field id={"benefit-bundle-price-" + index} label={copy.contractBundlePriceMinor}>
            <Input type="number" min={0} step={1} dir="ltr" disabled={busy} value={benefit.bundlePriceMinor ?? ""}
              onChange={event => patch({ bundlePriceMinor: numeric(event.target.value) })} />
          </Field>
          <Field id={"benefit-choose-n-" + index} label={copy.contractChooseNCount}>
            <Input type="number" min={1} step={1} dir="ltr" disabled={busy || benefit.bundleCompositionMode !== "choose_n"}
              value={benefit.chooseNCount ?? ""}
              onChange={event => patch({ chooseNCount: numeric(event.target.value) })} />
          </Field>
        </div>
        : <div className="space-y-2">
          <p className="text-sm font-medium">{copy.contractSetPriceTargetsTitle}</p>
          {benefit.setPriceTargets.map((target, targetIndex) => {
            if (target.targetKind === "bundle") return <div key={target.targetId} className="rounded-ds border border-border p-2 text-sm">
              <bdi>{target.bundleId} · #{target.bundleRevision}</bdi> — <bdi>{target.specialPriceMinor} {target.currency}</bdi>
            </div>;
            const targetRef = referenceFor(target.offerId);
            const existingTargetIds = new Set(benefit.setPriceTargets
              .filter(item => item.targetId !== target.targetId && item.offerId)
              .map(item => item.offerId!.toLowerCase()));
            return <div key={target.targetId} className="space-y-2">
              <div className="grid gap-2 rounded-ds border border-border p-2 sm:grid-cols-4">
                <div className="space-y-1">
                  <p className="text-xs text-muted">{copy.contractSetPriceOffer}</p>
                  <p className="text-sm break-words" data-testid={"sp-offer-display-" + targetIndex}>
                    {targetRef ? offerName(targetRef) : (target.offerId || m.refDash)}
                  </p>
                  {targetRef && <p className="text-[11px] text-muted">
                    {offerSeller(targetRef) || m.refDash} · {offerPrice(targetRef) || m.refDash} {offerCurrency(targetRef) || m.refDash}
                  </p>}
                  <Button type="button" tone="secondary" disabled={busy}
                    data-testid={"sp-offer-pick-" + targetIndex}
                    onClick={() => setTargetPickerId(target.targetId)}>
                    {target.offerId ? copy.contractChange : copy.contractSelectOffer}
                  </Button>
                </div>
                <Field id={"sp-amount-" + targetIndex} label={copy.contractSetPriceAmount}>
                  <Input type="number" min={1} step={1} dir="ltr" disabled={busy} value={target.specialPriceMinor}
                    onChange={event => patch({ setPriceTargets: benefit.setPriceTargets.map(item =>
                      item.targetId === target.targetId ? { ...item, specialPriceMinor: Number(event.target.value) } : item) })} />
                </Field>
                <Field id={"sp-currency-" + targetIndex} label={copy.contractSetPriceCurrency}>
                  <Input value={target.currency} maxLength={3} dir="ltr" disabled={busy}
                    onChange={event => patch({ setPriceTargets: benefit.setPriceTargets.map(item =>
                      item.targetId === target.targetId ? { ...item, currency: event.target.value.toUpperCase() } : item) })} />
                </Field>
                <div className="flex items-end">
                  <Button type="button" tone="secondary" disabled={busy}
                    data-testid={"sp-offer-remove-" + targetIndex}
                    onClick={() => {
                      setTargetPickerId(current => current === target.targetId ? null : current);
                      patch({ setPriceTargets: benefit.setPriceTargets.filter(item => item.targetId !== target.targetId) });
                    }}>
                    {copy.contractSetPriceTargetRemove}
                  </Button>
                </div>
              </div>
              {targetPickerId === target.targetId && <CampaignCatalogReferencePicker
                kind="offer"
                single
                offerPurpose="sale"
                requiredCurrency={currency}
                disabled={busy}
                title={copy.contractOfferPickerTitle}
                existingIds={existingTargetIds}
                initialSelected={targetRef ? [targetRef] : undefined}
                onConfirm={selected => {
                  const picked = selected[0];
                  if (!picked) return;
                  patch({ setPriceTargets: benefit.setPriceTargets.map(item =>
                    item.targetId === target.targetId && item.targetKind !== "bundle" ? { ...item, offerId: picked.id } : item) });
                  setTargetPickerId(null);
                }}
                onClose={() => setTargetPickerId(null)} />}
            </div>;
          })}
          <Button type="button" tone="secondary" disabled={busy || benefit.setPriceTargets.length >= 60}
            data-testid={"sp-offer-add-" + index}
            onClick={() => patch({ setPriceTargets: [...benefit.setPriceTargets, newContractSetPriceTarget(currency)] })}>
            {copy.contractSetPriceTargetAdd}
          </Button>
        </div>}
    </>}

    {benefit.form === "single" && (benefit.family === "gift_product" || benefit.family === "gift_choice" || benefit.family === "gift_bundle") && <>
      {benefit.family === "gift_choice" && <Field id={"benefit-choose-count-" + index} label={copy.contractChooseCount}>
        <Select value={String(benefit.chooseCount ?? 1)} disabled={busy} onChange={() => patch({ chooseCount: 1 })}>
          <option value="1">1</option>
        </Select>
      </Field>}
      <p className="text-sm font-medium">{copy.contractGiftRowsTitle}</p>
      <GiftRowsField rows={benefit.giftItems}
        allowedKinds={benefit.family === "gift_bundle" ? ["bundle"] : contractGiftRowKinds}
        minRows={1} maxRows={20} lockQuantity={benefit.family === "gift_choice"}
        busy={busy} copy={copy} culture={culture} currency={currency} optionLabel={optionLabel}
        addLabel={copy.contractGiftRowAdd} removeLabel={copy.contractGiftRowRemove}
        onChange={giftItems => patch({ giftItems, chooseCount: benefit.family === "gift_choice" ? 1 : benefit.chooseCount })} />
    </>}

    {benefit.form === "single" && benefit.family === "shipping_discount" && <div className="grid gap-2 sm:grid-cols-3">
      <Field id={"ship-kind-" + index} label={copy.contractShippingKind}>
        <Select value={benefit.shippingDiscountKind ?? "free"} disabled={busy} onChange={event => {
          const shippingDiscountKind = event.target.value;
          patch(shippingDiscountKind === "percentage"
            ? { shippingDiscountKind, shippingPercentageBps: benefit.shippingPercentageBps ?? 1000, shippingAmountMinor: null }
            : shippingDiscountKind === "fixed"
              ? { shippingDiscountKind, shippingAmountMinor: benefit.shippingAmountMinor ?? 1000, shippingPercentageBps: null }
              : { shippingDiscountKind, shippingPercentageBps: null, shippingAmountMinor: null });
        }}>
          {contractShippingKinds.map(token => <option key={token} value={token}>{optionLabel(token)}</option>)}
        </Select>
      </Field>
      <Field id={"ship-scope-" + index} label={copy.contractShippingMethodScope}>
        <Select value={benefit.shippingMethodScope ?? "all"} disabled={busy} onChange={event => {
          const shippingMethodScope = event.target.value;
          patch({ shippingMethodScope, shippingMethods: shippingMethodScope === "selected" ? benefit.shippingMethods : [] });
        }}>
          {contractShippingScopes.map(token => <option key={token} value={token}>{optionLabel(token)}</option>)}
        </Select>
      </Field>
      {benefit.shippingDiscountKind === "percentage" && <Field id={"ship-bps-" + index} label={copy.contractShippingPercentageBps}>
        <Input type="number" min={0} max={10000} step={1} dir="ltr" disabled={busy} value={benefit.shippingPercentageBps ?? ""}
          onChange={event => patch({ shippingPercentageBps: numeric(event.target.value) })} />
      </Field>}
      {benefit.shippingDiscountKind === "fixed" && <Field id={"ship-amount-" + index} label={copy.contractShippingAmountMinor}>
        <Input type="number" min={1} step={1} dir="ltr" disabled={busy} value={benefit.shippingAmountMinor ?? ""}
          onChange={event => patch({ shippingAmountMinor: numeric(event.target.value) })} />
      </Field>}
      {benefit.shippingMethodScope === "selected" && <Field id={"ship-methods-" + index} label={copy.contractShippingMethods}>
        <Input value={benefit.shippingMethods.join(", ")} dir="ltr" disabled={busy}
          onChange={event => patch({ shippingMethods: event.target.value.split(",").map(code => code.trim()).filter(code => code.length > 0) })} />
      </Field>}
    </div>}

    {benefit.form === "single" && benefit.family === "cashback" && <div className="grid gap-2 sm:grid-cols-3">
      <Field id={"credit-version-" + index} label={copy.contractCreditVersion}>
        <Input type="number" min={1} step={1} dir="ltr" disabled={busy} value={benefit.creditVersion ?? ""}
          onChange={event => patch({ creditVersion: numeric(event.target.value) })} />
      </Field>
      <Field id={"credit-kind-" + index} label={copy.contractCreditKind}>
        <Select value={benefit.creditKind ?? "percentage"} disabled={busy} onChange={event => {
          const creditKind = event.target.value;
          patch(creditKind === "percentage"
            ? { creditKind, creditPercentageBps: benefit.creditPercentageBps ?? 1000, creditAmountMinor: null }
            : { creditKind, creditAmountMinor: benefit.creditAmountMinor ?? 1000, creditPercentageBps: null });
        }}>
          {contractCreditKinds.map(token => <option key={token} value={token}>{optionLabel(token)}</option>)}
        </Select>
      </Field>
      {benefit.creditKind === "percentage" && <Field id={"credit-bps-" + index} label={copy.contractCreditPercentageBps}>
        <Input type="number" min={0} max={10000} step={1} dir="ltr" disabled={busy} value={benefit.creditPercentageBps ?? ""}
          onChange={event => patch({ creditPercentageBps: numeric(event.target.value) })} />
      </Field>}
      {benefit.creditKind === "fixed" && <Field id={"credit-amount-" + index} label={copy.contractCreditAmountMinor}>
        <Input type="number" min={1} step={1} dir="ltr" disabled={busy} value={benefit.creditAmountMinor ?? ""}
          onChange={event => patch({ creditAmountMinor: numeric(event.target.value) })} />
      </Field>}
      <Field id={"credit-expiry-kind-" + index} label={copy.contractCreditExpiryKind}>
        <Select value={benefit.creditExpiryKind ?? "days"} disabled={busy} onChange={event => {
          const creditExpiryKind = event.target.value;
          patch({ creditExpiryKind, creditExpiryDays: creditExpiryKind === "days" ? (benefit.creditExpiryDays ?? 30) : null });
        }}>
          {contractCreditExpiryKinds.map(token => <option key={token} value={token}>{optionLabel(token)}</option>)}
        </Select>
      </Field>
      {benefit.creditExpiryKind === "days" && <Field id={"credit-expiry-days-" + index} label={copy.contractCreditExpiryDays}>
        <Input type="number" min={1} step={1} dir="ltr" disabled={busy} value={benefit.creditExpiryDays ?? ""}
          onChange={event => patch({ creditExpiryDays: numeric(event.target.value) })} />
      </Field>}
    </div>}

    {benefit.form === "single" && benefit.family === "loyalty_points" && <div className="grid gap-2 sm:grid-cols-3">
      <Field id={"loyalty-version-" + index} label={copy.contractLoyaltyVersion}>
        <Input type="number" min={1} step={1} dir="ltr" disabled={busy} value={benefit.loyaltyVersion ?? ""}
          onChange={event => patch({ loyaltyVersion: numeric(event.target.value) })} />
      </Field>
      <Field id={"loyalty-mode-" + index} label={copy.contractLoyaltyAwardMode}>
        <Select value={benefit.loyaltyAwardMode ?? "fixed"} disabled={busy} onChange={event => {
          const loyaltyAwardMode = event.target.value;
          patch(loyaltyAwardMode === "fixed"
            ? { loyaltyAwardMode, loyaltyFixedPoints: benefit.loyaltyFixedPoints ?? 100, loyaltyIncrementMinor: null, loyaltyPointsPerIncrement: null }
            : { loyaltyAwardMode, loyaltyIncrementMinor: benefit.loyaltyIncrementMinor ?? 1000, loyaltyPointsPerIncrement: benefit.loyaltyPointsPerIncrement ?? 10, loyaltyFixedPoints: null });
        }}>
          {contractLoyaltyAwardModes.map(token => <option key={token} value={token}>{optionLabel(token)}</option>)}
        </Select>
      </Field>
      {benefit.loyaltyAwardMode !== "per_spend_increment"
        ? <Field id={"loyalty-fixed-" + index} label={copy.contractLoyaltyFixedPoints}>
          <Input type="number" min={0} step={1} dir="ltr" disabled={busy} value={benefit.loyaltyFixedPoints ?? ""}
            onChange={event => patch({ loyaltyFixedPoints: numeric(event.target.value) })} />
        </Field>
        : <>
          <Field id={"loyalty-increment-" + index} label={copy.contractLoyaltyIncrementMinor}>
            <Input type="number" min={1} step={1} dir="ltr" disabled={busy} value={benefit.loyaltyIncrementMinor ?? ""}
              onChange={event => patch({ loyaltyIncrementMinor: numeric(event.target.value) })} />
          </Field>
          <Field id={"loyalty-points-" + index} label={copy.contractLoyaltyPointsPerIncrement}>
            <Input type="number" min={0} step={1} dir="ltr" disabled={busy} value={benefit.loyaltyPointsPerIncrement ?? ""}
              onChange={event => patch({ loyaltyPointsPerIncrement: numeric(event.target.value) })} />
          </Field>
        </>}
    </div>}
  </div>;
}
