"use client";

import { useState } from "react";
import { Button, Field, Input, MoneyInput, Select } from "../../../design-system";
import type { PartnerReferenceMessages } from "../../../lib/i18n/partner-reference-messages.ts";
import type {
  CampaignContractBenefitInput, CampaignContractGiftRowInput, CampaignContractGiftValuationInput,
  CampaignContractTierCapInput, CampaignContractTierComponentInput, CampaignContractTierInput,
} from "../api/campaign-contract-api.ts";
import {
  contractBenefitFamilies, contractCreditExpiryKinds, contractCreditKinds, contractFixedModes,
  contractGiftRowKinds, contractLoyaltyAwardModes, contractShippingKinds, contractShippingScopes,
  contractTierBases, contractTierComponentKinds, contractTierModes, contractValuationAuthorities,
  contractValuationBases, newContractBenefit, newContractGiftRow, newContractSetPriceTarget,
  newContractTier, newContractTierCap, newContractTierComponent, newContractTieredBenefit,
  newPendingGiftValuation,
} from "../api/contract-draft.ts";
import { CampaignCatalogReferencePicker } from "./campaign-catalog-reference-picker.tsx";

export type BenefitValutationApproval = {
  authority: string; basis: string; amountMinor: number; currency: string;
  validityDays: number | null; agreementRef: string | null;
};

export type CampaignBenefitEditorProps = {
  benefit: CampaignContractBenefitInput;
  index: number;
  currency: string;
  expectedAuthority: "marketplace" | "supplier";
  busy: boolean;
  dirty: boolean;
  copy: PartnerReferenceMessages;
  culture: string;
  optionLabel: (token: string | null) => string;
  onChange: (patch: Partial<CampaignContractBenefitInput>) => void;
  onReplace: (replacement: CampaignContractBenefitInput) => void;
  onRemove: () => void;
  onApproveValuation: (benefitId: string, valuationId: string, input: BenefitValutationApproval) => void;
};

const numeric = (raw: string): number | null => raw.trim() === "" ? null : Number(raw);

function GiftRowsField(props: {
  rows: CampaignContractGiftRowInput[];
  allowedKinds: readonly string[];
  minRows: number;
  maxRows: number;
  lockQuantity: boolean;
  busy: boolean;
  copy: PartnerReferenceMessages;
  optionLabel: (token: string | null) => string;
  addLabel: string;
  removeLabel: string;
  onChange: (rows: CampaignContractGiftRowInput[]) => void;
}) {
  const { rows, allowedKinds, minRows, maxRows, lockQuantity, busy, copy, optionLabel, onChange } = props;
  const [bundlePickerRowId, setBundlePickerRowId] = useState<string | null>(null);
  const update = (rowId: string, patch: Partial<CampaignContractGiftRowInput>) =>
    onChange(rows.map(row => row.rowId === rowId ? { ...row, ...patch } : row));
  const changeKind = (rowId: string, kind: string) => onChange(rows.map(row => row.rowId === rowId
    ? kind === "bundle"
      ? { rowId: row.rowId, rowKind: "bundle", offerId: null, bundleId: "", bundleRevision: 1, quantity: row.quantity }
      : { rowId: row.rowId, rowKind: "offer", offerId: "", bundleId: null, bundleRevision: null, quantity: row.quantity }
    : row));
  return <div className="space-y-2">
    {rows.map((row, i) => <div key={row.rowId} className="grid gap-2 rounded-ds border border-border p-2 sm:grid-cols-5">
      <Field id={"gift-kind-" + i} label={copy.contractGiftRowKind}>
        <Select value={row.rowKind} disabled={busy || allowedKinds.length < 2}
          onChange={event => changeKind(row.rowId, event.target.value)}>
          {contractGiftRowKinds.filter(kind => allowedKinds.includes(kind))
            .map(kind => <option key={kind} value={kind}>{optionLabel(kind)}</option>)}
        </Select>
      </Field>
      {row.rowKind === "offer"
        ? <Field id={"gift-offer-" + i} label={copy.contractGiftRowOffer}>
          <Input value={row.offerId ?? ""} dir="ltr" disabled={busy}
            onChange={event => update(row.rowId, { offerId: event.target.value })} />
        </Field>
        : <>
          <Field id={"gift-bundle-" + i} label={copy.contractGiftRowBundleId}>
            <Input value={row.bundleId ?? ""} dir="ltr" disabled={busy}
              onChange={event => update(row.rowId, { bundleId: event.target.value })} />
          </Field>
          <Field id={"gift-bundle-rev-" + i} label={copy.contractGiftRowBundleRevision}>
            <Input type="number" min={1} step={1} dir="ltr" disabled={busy} value={row.bundleRevision ?? ""}
              onChange={event => update(row.rowId, { bundleRevision: numeric(event.target.value) })} />
          </Field>
          <div className="flex items-end sm:col-span-2">
            <Button type="button" tone="secondary" disabled={busy} onClick={() => setBundlePickerRowId(row.rowId)}
              data-testid={"gift-bundle-pick-" + i}>{copy.contractBundlePickerTitle}</Button>
          </div>
          {bundlePickerRowId === row.rowId && <div className="sm:col-span-5">
            <CampaignCatalogReferencePicker
              kind="bundle"
              single
              disabled={busy}
              existingIds={new Set(rows.filter(item => item.rowId !== row.rowId && item.bundleId)
                .map(item => (item.bundleId ?? "").toLowerCase()))}
              onConfirm={selected => {
                const picked = selected[0];
                if (!picked) return;
                update(row.rowId, { bundleId: picked.id, bundleRevision: picked.bundle?.bundleRevision ?? row.bundleRevision ?? 1 });
                setBundlePickerRowId(null);
              }}
              onClose={() => setBundlePickerRowId(null)} />
          </div>}
        </>}
      <Field id={"gift-qty-" + i} label={copy.contractGiftRowQuantity}>
        <Input type="number" min={1} step={1} dir="ltr" disabled={busy || lockQuantity} value={row.quantity}
          onChange={event => update(row.rowId, { quantity: Number(event.target.value) })} />
      </Field>
      <div className="flex items-end">
        <Button type="button" tone="secondary" disabled={busy || rows.length <= minRows}
          onClick={() => onChange(rows.filter(item => item.rowId !== row.rowId))}>{props.removeLabel}</Button>
      </div>
    </div>)}
    <Button type="button" tone="secondary" disabled={busy || rows.length >= maxRows}
      onClick={() => onChange([...rows, newContractGiftRow(allowedKinds.includes("bundle") && allowedKinds.length === 1 ? "bundle" : "offer")])}>
      {props.addLabel}
    </Button>
  </div>;
}

export function ValuationApprovalRow(props: {
  benefitId: string;
  valuation: CampaignContractGiftValuationInput;
  defaultAuthority: "marketplace" | "supplier";
  defaultCurrency: string;
  busy: boolean;
  dirty: boolean;
  copy: PartnerReferenceMessages;
  optionLabel: (token: string | null) => string;
  onApprove: (benefitId: string, valuationId: string, input: BenefitValutationApproval) => void;
}) {
  const { benefitId, valuation, defaultAuthority, defaultCurrency, busy, dirty, copy, optionLabel, onApprove } = props;
  const [authority, setAuthority] = useState<string>(defaultAuthority);
  const [basis, setBasis] = useState("per_unit");
  const [amount, setAmount] = useState("");
  const [currency, setCurrency] = useState(defaultCurrency);
  const [validity, setValidity] = useState("");
  const [agreement, setAgreement] = useState("");
  const parsedAmount = numeric(amount);
  const parsedValidity = numeric(validity);
  const normalizedCurrency = currency.trim().toUpperCase();
  const valid = parsedAmount !== null && Number.isSafeInteger(parsedAmount) && parsedAmount > 0
    && /^[A-Z]{3}$/.test(normalizedCurrency)
    && (validity.trim() === "" || (parsedValidity !== null && Number.isSafeInteger(parsedValidity) && parsedValidity >= 1))
    && agreement.trim().length <= 128;
  return <div className="grid gap-2 rounded-ds border border-border p-2 sm:grid-cols-3">
    <Field id={"val-authority-" + valuation.valuationId} label={copy.contractValuationAuthority}>
      <Select value={authority} disabled={busy} onChange={event => setAuthority(event.target.value)}>
        {contractValuationAuthorities.map(token => <option key={token} value={token}>{optionLabel(token)}</option>)}
      </Select>
    </Field>
    <Field id={"val-basis-" + valuation.valuationId} label={copy.contractValuationBasis}>
      <Select value={basis} disabled={busy} onChange={event => setBasis(event.target.value)}>
        {contractValuationBases.map(token => <option key={token} value={token}>{optionLabel(token)}</option>)}
      </Select>
    </Field>
    <Field id={"val-amount-" + valuation.valuationId} label={copy.contractValuationAmount}>
      <Input type="number" min={1} step={1} dir="ltr" disabled={busy} value={amount}
        onChange={event => setAmount(event.target.value)} />
    </Field>
    <Field id={"val-currency-" + valuation.valuationId} label={copy.contractValuationCurrency}>
      <Input value={currency} maxLength={3} dir="ltr" disabled={busy}
        onChange={event => setCurrency(event.target.value.toUpperCase())} />
    </Field>
    <Field id={"val-validity-" + valuation.valuationId} label={copy.contractValuationValidityDays}>
      <Input type="number" min={1} step={1} dir="ltr" disabled={busy} value={validity}
        onChange={event => setValidity(event.target.value)} />
    </Field>
    <Field id={"val-agreement-" + valuation.valuationId} label={copy.contractValuationAgreement}>
      <Input value={agreement} maxLength={128} disabled={busy} onChange={event => setAgreement(event.target.value)} />
    </Field>
    <div className="flex items-end sm:col-span-3">
      <Button type="button" disabled={busy || dirty || !valid}
        onClick={() => onApprove(benefitId, valuation.valuationId, {
          authority, basis, amountMinor: parsedAmount ?? 0, currency: normalizedCurrency,
          validityDays: validity.trim() === "" ? null : parsedValidity,
          agreementRef: agreement.trim() || null,
        })} data-testid={"valuation-approve-" + valuation.valuationId}>
        {copy.contractValuationApprove}
      </Button>
    </div>
  </div>;
}

function TierEditor(props: {
  benefit: CampaignContractBenefitInput;
  busy: boolean;
  copy: PartnerReferenceMessages;
  optionLabel: (token: string | null) => string;
  culture: string;
  onChange: (patch: Partial<CampaignContractBenefitInput>) => void;
}) {
  const { benefit, busy, copy, optionLabel, culture, onChange } = props;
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
          lockQuantity={false} busy={busy} copy={copy} optionLabel={optionLabel}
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
  const { benefit, index, currency, expectedAuthority, busy, dirty, copy, culture, optionLabel } = props;
  const patch = props.onChange;
  const [valuationTarget, setValuationTarget] = useState("");
  const [bundlePickerOpen, setBundlePickerOpen] = useState(false);
  const giftChoices: { key: string; giftItemId: string | null; tierGiftId: string | null; label: string }[] = [];
  const valuedGiftItems = new Set(benefit.giftValuations.map(v => v.giftItemId).filter((id): id is string => id !== null));
  const valuedTierGifts = new Set(benefit.giftValuations.map(v => v.tierGiftId).filter((id): id is string => id !== null));
  benefit.giftItems.forEach(row => {
    if (valuedGiftItems.has(row.rowId)) return;
    giftChoices.push({
      key: "gi:" + row.rowId, giftItemId: row.rowId, tierGiftId: null,
      label: copy.contractValuationTarget + " " + optionLabel(row.rowKind) + " " + (row.offerId ?? row.bundleId ?? ""),
    });
  });
  benefit.tiers.forEach((tier, tierIndex) => tier.gifts.forEach(row => {
    if (valuedTierGifts.has(row.rowId)) return;
    giftChoices.push({
      key: "tg:" + row.rowId, giftItemId: null, tierGiftId: row.rowId,
      label: copy.contractValuationTarget + " #" + (tierIndex + 1) + " " + optionLabel(row.rowKind) + " " + (row.offerId ?? row.bundleId ?? ""),
    });
  }));
  const chosenTarget = giftChoices.find(choice => choice.key === valuationTarget) ?? giftChoices[0] ?? null;
  const hasGiftRows = benefit.giftItems.length > 0 || benefit.tiers.some(tier => tier.gifts.length > 0);
  const valuationLabel = (valuation: CampaignContractGiftValuationInput): string =>
    valuation.giftItemId !== null
      ? optionLabel(benefit.giftItems.find(row => row.rowId === valuation.giftItemId)?.rowKind ?? null)
      : optionLabel(benefit.tiers.flatMap(tier => tier.gifts).find(row => row.rowId === valuation.tierGiftId)?.rowKind ?? null);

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

    {benefit.form === "tiered" && <TierEditor benefit={benefit} busy={busy} copy={copy} optionLabel={optionLabel} culture={culture} onChange={patch} />}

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
          <Field id={"benefit-bundle-id-" + index} label={copy.contractBundleId}>
            <Input value={benefit.bundleId ?? ""} dir="ltr" disabled={busy}
              onChange={event => patch({ bundleId: event.target.value })} />
          </Field>
          <Field id={"benefit-bundle-rev-" + index} label={copy.contractBundleRevision}>
            <Input type="number" min={1} step={1} dir="ltr" disabled={busy} value={benefit.bundleRevision ?? ""}
              onChange={event => patch({ bundleRevision: numeric(event.target.value) })} />
          </Field>
          <div className="flex items-end">
            <Button type="button" tone="secondary" disabled={busy} onClick={() => setBundlePickerOpen(true)}
              data-testid={"benefit-bundle-pick-" + index}>{copy.contractBundlePickerTitle}</Button>
          </div>
          {bundlePickerOpen && <div className="sm:col-span-3">
            <CampaignCatalogReferencePicker
              kind="bundle"
              single
              disabled={busy}
              onConfirm={selected => {
                const picked = selected[0];
                if (!picked) return;
                const mode = picked.bundle?.compositionMode === "fixed_all_of" ? "fixed"
                  : picked.bundle?.compositionMode === "choose_n" ? "choose_n" : benefit.bundleCompositionMode;
                patch({
                  bundleId: picked.id,
                  bundleRevision: picked.bundle?.bundleRevision ?? benefit.bundleRevision ?? 1,
                  bundleCompositionMode: mode ?? null,
                });
                setBundlePickerOpen(false);
              }}
              onClose={() => setBundlePickerOpen(false)} />
          </div>}
          <Field id={"benefit-bundle-mode-" + index} label={copy.contractBundleCompositionMode}>
            <Select value={benefit.bundleCompositionMode ?? ""} disabled={busy}
              onChange={event => patch({ bundleCompositionMode: event.target.value || null })}>
              <option value="">—</option>
              <option value="fixed">{copy.contractCompositionFixed}</option>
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
          {benefit.setPriceTargets.map((target, targetIndex) => <div key={target.targetId}
            className="grid gap-2 rounded-ds border border-border p-2 sm:grid-cols-4">
            <Field id={"sp-offer-" + targetIndex} label={copy.contractSetPriceOffer}>
              <Input value={target.offerId} dir="ltr" disabled={busy}
                onChange={event => patch({ setPriceTargets: benefit.setPriceTargets.map(item =>
                  item.targetId === target.targetId ? { ...item, offerId: event.target.value } : item) })} />
            </Field>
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
                onClick={() => patch({ setPriceTargets: benefit.setPriceTargets.filter(item => item.targetId !== target.targetId) })}>
                {copy.contractSetPriceTargetRemove}
              </Button>
            </div>
          </div>)}
          <Button type="button" tone="secondary" disabled={busy || benefit.setPriceTargets.length >= 60}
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
        busy={busy} copy={copy} optionLabel={optionLabel}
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
      {benefit.loyaltyAwardMode !== "increment"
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

    <section className="space-y-2 rounded-ds border border-border p-2" data-testid={"campaign-contract-valuations-" + index}>
      <h3 className="text-sm font-medium">{copy.contractValuationsTitle}</h3>
      {!hasGiftRows && benefit.giftValuations.length === 0
        && <p className="text-xs text-muted">{copy.contractValuationNoRows}</p>}
      {benefit.giftValuations.map(valuation => <div key={valuation.valuationId} className="space-y-2 rounded-ds border border-border p-2">
        <p className="text-xs text-muted">
          {copy.contractValuationTarget}: {valuationLabel(valuation)} — {valuation.status === "valued" ? copy.contractValuationValued : copy.contractValuationPending}
          {valuation.status === "valued" && valuation.amountMinor != null
            ? " — " + optionLabel(valuation.authority) + " — " + optionLabel(valuation.valuationBasis)
              + " — " + new Intl.NumberFormat(culture).format(valuation.amountMinor) + " " + (valuation.currency ?? "")
            : ""}
        </p>
        {valuation.status === "pending_supplier"
          ? <ValuationApprovalRow benefitId={benefit.benefitId} valuation={valuation}
            defaultAuthority={expectedAuthority} defaultCurrency={currency} busy={busy} dirty={dirty}
            copy={copy} optionLabel={optionLabel} onApprove={props.onApproveValuation} />
          : null}
      </div>)}
      {giftChoices.length > 0 && <div className="flex flex-wrap items-end gap-2">
        <Field id={"valuation-target-" + index} label={copy.contractValuationTarget}>
          <Select value={chosenTarget?.key ?? ""} disabled={busy}
            onChange={event => setValuationTarget(event.target.value)}>
            {giftChoices.map(choice => <option key={choice.key} value={choice.key}>{choice.label}</option>)}
          </Select>
        </Field>
        <Button type="button" tone="secondary" disabled={busy || !chosenTarget} onClick={() => {
          if (!chosenTarget) return;
          patch({
            giftValuations: [...benefit.giftValuations,
              newPendingGiftValuation(benefit.benefitId, chosenTarget.giftItemId, chosenTarget.tierGiftId)],
          });
          setValuationTarget("");
        }} data-testid={"valuation-add-" + index}>{copy.contractValuationAddPending}</Button>
      </div>}
    </section>
  </div>;
}
