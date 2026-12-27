"use client";

/**
 * TOOBA-S11-A FINAL UI PREVIEW — Simulator tab (design only).
 * Sample scenarios provide inputs only. All displayed outcomes come from the current draft evaluator.
 */

import { useApprovedCatalog } from "./catalog-context.tsx";
import { useMemo, useState } from "react";
import { Trash2 } from "lucide-react";
import { Badge, Button, Card, Field, Input, MessageBox, MoneyInput, SearchableSelect } from "../../../design-system";
import { useRegistryLocale } from "../../../lib/i18n/locale-context.tsx";
import { promotionPreviewMessagesFor } from "../../../lib/i18n/promotion-preview-messages.ts";
import { promotionLimitsFormMessagesFor } from "../../../lib/i18n/promotion-limits-form-messages.ts";
import { promotionSimulatorMessagesFor } from "../../../lib/i18n/promotion-simulator-messages.ts";
import type { PreviewEdition } from "./preview-model-final-preview.ts";
import type { PreviewCampaign } from "./preview-model.ts";
import { promotionPreviewText } from "../../../lib/i18n/promotion-preview-messages.ts";
import { resolveRegistryFixtureLabel } from "../../../lib/i18n/registry-locale-model.ts";
import { previewParticipationConsequence, type PreviewParticipationConsequence, type PreviewParticipationIssueCode, type PreviewSellerResponse } from "./preview-model-participation.ts";
import { partnerLabel as fundingPartnerLabel } from "./preview-funding-labels.ts";
import { useSellerDisplayNames, usePartnerDisplayNames } from "./preview-item-scope-resolution.ts";
import { PreviewSimulatorBasketPicker } from "./preview-simulator-basket-picker.tsx";
import {
  PREVIEW_SCENARIOS, PREVIEW_SCENARIO_CUSTOMERS, previewScenarioInputs,
  type PreviewScenario, type ScenarioBasketLine, type ScenarioKey,
} from "./preview-model-scenarios.ts";
import { previewSimulatorEvaluate, type PreviewSimulatorInputs as Inputs, type PreviewSimulatorBlocker } from "./preview-simulator-model.ts";
import { previewFactLabel, previewRejectionLabel } from "./preview-i18n.ts";
import { PREVIEW_STORE_CURRENCY } from "./preview-model-base.ts";

const freshInputs = (scenario: PreviewScenario): Inputs => ({
  ...previewScenarioInputs(scenario),
  paymentMethod: "wallet",
  basket: scenario.basket.map((line) => ({ ...line })),
  unknownFacts: [...scenario.unknownFacts],
});

/** Human family label for a benefit kind; never a reward id or internal kind string in the UI. */
function benefitFamilyKey(kind: string, giftMode?: string): ScenarioKey {
  switch (kind) {
    case "line-percentage":
    case "cart-percentage": return "familyPercentage";
    case "quantity-tier":
    case "spend-tier": return "familyTiered";
    case "line-fixed":
    case "cart-fixed": return "familyFixed";
    case "line-target-price":
    case "bundle-price": return "familySetPrice";
    case "gift-line": return giftMode === "pack" ? "familyGiftBundle" : giftMode === "choice" ? "familyGiftChoice" : "familyGiftProduct";
    case "shipping": return "familyShipping";
    case "deferred-credit": return "familyCashback";
    case "loyalty-points": return "familyLoyalty";
    default: return "simUnknownValue";
  }
}

const SIM_PARTICIPATION_ISSUES = {
  "participation-deadline-missing": "participationDeadlineMissing",
  "participation-deadline-invalid": "participationDeadlineInvalid",
  "participation-deadline-after-start": "participationDeadlineAfterStart",
  "participation-candidates-pending": "participationIssueCandidatesPending",
  "participation-no-accepted-sellers": "participationIssueNoAccepted",
} as const satisfies Record<PreviewParticipationIssueCode, keyof ReturnType<typeof promotionPreviewMessagesFor>>;

function PreviewSimParticipationCard({ campaign, edition, participation, materialFingerprint, onSimulateResponse }: { campaign: PreviewCampaign; edition: PreviewEdition; participation?: PreviewParticipationConsequence; materialFingerprint?: string; onSimulateResponse?: (sellerId: string, state: { response: PreviewSellerResponse; acceptedTermsFingerprint?: string }) => void }) {
  const registry = useRegistryLocale();
  const pm = promotionPreviewMessagesFor(registry.locale.culture);
  const s = promotionSimulatorMessagesFor(registry.locale.culture);
  const fmt = new Intl.NumberFormat(registry.locale.culture);
  const [simulate, setSimulate] = useState<string | null>(null);
  const consequence = participation ?? previewParticipationConsequence(campaign, edition);
  const sellerNames = useSellerDisplayNames(consequence.candidates.slice(0, 8).map(candidate => candidate.sellerId), registry.locale.culture);
  const nameOf = (sellerId: string) => {
    const candidate = consequence.candidates.find(row => row.sellerId === sellerId);
    return sellerNames[sellerId] ?? (candidate ? resolveRegistryFixtureLabel(candidate.labels, registry, pm.fundingPayerSeller) : pm.fundingPayerSeller);
  };
  const included = consequence.accepted;
  const excluded = consequence.excluded;
  const countText = (value: number) => fmt.format(value);
  const simulateCandidate = simulate ? consequence.candidates.find(row => row.sellerId === simulate) ?? null : null;
  const setResponse = (sellerId: string, response: PreviewSellerResponse) => {
    if (!onSimulateResponse) return;
    onSimulateResponse(sellerId, response === "accepted"
      ? { response, acceptedTermsFingerprint: materialFingerprint ?? "" }
      : { response });
    setSimulate(null);
  };
  if (consequence.mode !== "platform" || consequence.candidates.length === 0 || !onSimulateResponse) return null;
  return (
    <details className="rounded-ds border border-border bg-surface px-3 py-2">
      <summary className="cursor-pointer text-sm font-medium">{s.simResponseTitle}</summary>
      <div className="mt-3" data-testid="promotion-preview-sim-participation">
        <div className="flex flex-wrap items-center justify-between gap-2">
          <p className="text-sm font-semibold text-foreground">{pm.simParticipationTitle}</p>
          <Badge tone={consequence.mode === "platform" ? "info" : "neutral"}>
            {pm.participationModePlatform}
          </Badge>
        </div>
        {consequence.mode === "platform" ? (
          <div className="mt-1 space-y-1 text-xs">
            <p data-testid="sim-participation-included"><span className="font-bold text-foreground">{pm.simParticipationIncluded}:</span> <span className="text-muted">{[countText(included.length), ...included.slice(0, 3).map(nameOf)].join(" · ")}</span></p>
            <p data-testid="sim-participation-pending"><span className="font-bold text-foreground">{pm.simParticipationPending}:</span> <span className="text-muted">{countText(consequence.pending.length)}</span></p>
            <p data-testid="sim-participation-excluded"><span className="font-bold text-foreground">{pm.simParticipationExcluded}:</span> <span className="text-muted">{countText(excluded.length)}</span></p>
            {consequence.candidatesPending ? <p className="text-warning">{consequence.candidates.length === 0 ? pm.participationCandidatesUnavailable : pm.participationPending}</p> : null}
            {consequence.issues.length > 0 ? (
              <ul data-testid="sim-participation-issues">
                {consequence.issues.map((code) => <li key={code} className="text-danger">{pm[SIM_PARTICIPATION_ISSUES[code]]}</li>)}
              </ul>
            ) : null}
          </div>
        ) : (
          <p className="mt-1 text-xs text-muted">{consequence.mode === "seller-owned" ? pm.participationSellerOwnedStatus : pm.participationStoreStatus}</p>
        )}
        {/* Scenario-only seller response simulation — never in the business form, never on the
            seller's behalf in the real workflow. Changes local preview sample data only. */}
        {consequence.mode === "platform" && consequence.candidates.length > 0 ? (
          <div className="mt-2 border-t border-border pt-2" data-testid="sim-response-controls">
            <p className="text-sm font-semibold text-foreground">{s.simResponseTitle}</p>
            <div className="mt-1 flex flex-wrap gap-1.5">
              {consequence.candidates.slice(0, 8).map((candidate) => (
                <Button key={candidate.sellerId} type="button" tone="secondary" className="min-h-8 px-2 text-xs"
                  data-testid={`sim-response-${candidate.sellerId}`} onClick={() => setSimulate(candidate.sellerId)}>
                  {s.simResponseAction}: {nameOf(candidate.sellerId)}
                </Button>
              ))}
            </div>
          </div>
        ) : null}
        <MessageBox
          tone="info"
          open={simulateCandidate !== null}
          title={s.simResponseTitle}
          text={s.simResponseNote}
          closeLabel={s.simResponseClose}
          testId="sim-response-dialog"
          onClose={() => setSimulate(null)}
          actions={simulateCandidate ? (
            <>
              <Button type="button" tone="secondary" className="min-h-9 px-2 text-xs" data-testid="sim-response-pending"
                onClick={() => setResponse(simulateCandidate.sellerId, "pending")}>{s.simResponsePending}</Button>
              <Button type="button" tone="ghost" className="min-h-9 px-2 text-xs" data-testid="sim-response-declined"
                onClick={() => setResponse(simulateCandidate.sellerId, "declined")}>{s.simResponseRejected}</Button>
              <Button type="button" className="min-h-9 px-2 text-xs" data-testid="sim-response-accepted"
                onClick={() => setResponse(simulateCandidate.sellerId, "accepted")}>{s.simResponseAccepted}</Button>
            </>
          ) : null}
        />
      </div>
    </details>
  );
}

export function PreviewSimulator({
  currency, edition, campaign, participation, materialFingerprint, onSimulateResponse, limitsInvalid = false, onNavigateLimits,
}: {
  currency: string;
  edition: PreviewEdition;
  campaign?: PreviewCampaign;
  participation?: PreviewParticipationConsequence;
  materialFingerprint?: string;
  onSimulateResponse?: (sellerId: string, state: { response: PreviewSellerResponse; acceptedTermsFingerprint?: string }) => void;
  limitsInvalid?: boolean;
  onNavigateLimits?: () => void;
}) {
  const { PREVIEW_OFFERS, PREVIEW_SELLERS, PREVIEW_FIELD_OPTIONS } = useApprovedCatalog();
  const registry = useRegistryLocale();
  const culture = registry.locale.culture;
  const m = promotionPreviewMessagesFor(culture);
  const lm = promotionLimitsFormMessagesFor(culture);
  const s = promotionSimulatorMessagesFor(culture);
  const [inputs, setInputs] = useState<Inputs>(() => ({ ...freshInputs(PREVIEW_SCENARIOS[0]!), basket: [] }));
  const [invalidInputs, setInvalidInputs] = useState<Record<string, string>>({});
  const [pickingItems, setPickingItems] = useState(false);
  const fmt = useMemo(() => new Intl.NumberFormat(culture, { maximumFractionDigits: 6 }), [culture]);
  const currencyLabel = resolveRegistryFixtureLabel(PREVIEW_FIELD_OPTIONS.currency?.find(row => row.id === PREVIEW_STORE_CURRENCY)?.labels ?? {}, registry, currency);
  const fmtMoney = (amount: number) => `${fmt.format(amount)} ${currencyLabel}`;
  const pct = (fraction: number) => new Intl.NumberFormat(culture, { style: "percent", maximumFractionDigits: 2 }).format(fraction);
  const text = (key: ScenarioKey) => (s as Record<string, string>)[key] ?? (m as Record<string, string>)[key] ?? s.simNoResult;
  const labelOf = (field: keyof typeof PREVIEW_FIELD_OPTIONS, id: string) => {
    const option = PREVIEW_FIELD_OPTIONS[field]?.find(row => row.id === id);
    return option ? resolveRegistryFixtureLabel(option.labels, registry, s.simUnknownValue) : s.simUnknownValue;
  };
  const simulation = useMemo(() => campaign ? previewSimulatorEvaluate(campaign, inputs, edition, limitsInvalid) : null,
    [campaign, inputs, edition, limitsInvalid]);
  const evaluated = Object.keys(invalidInputs).length === 0 && simulation?.status === "evaluated" ? simulation : null;
  const blockedCopy: Record<PreviewSimulatorBlocker, string> = {
    "invalid-limits": lm.invalidLimits, currency: s.simCurrencyUnavailable, "customer-target": s.simCustomerUnavailable,
    "item-selection": s.simItemsUnavailable, shipping: s.simShippingUnavailable, basket: s.simBasketUnavailable,
  };
  const blockedMessage = Object.keys(invalidInputs).length > 0 ? m.moneyInvalidInput
    : simulation?.status === "blocked" ? blockedCopy[simulation.reason] : null;
  const result = evaluated?.result;
  const summary = evaluated?.summary;
  // Real registry code — name for any partner in the simulated gift attribution or money summary.
  const partnerNames = usePartnerDisplayNames(useMemo(() => [
    ...(result?.fired ?? []).flatMap((row) => (row.giftPartnerAttribution ?? []).map((partner) => partner.partnerId)),
    ...(summary?.partners ?? []).map((partner) => partner.partnerId),
  ], [result, summary]), culture);
  const rejection = result?.rejected[0];
  const uncertain = rejection?.reason === "conflict-fail-closed";
  const rejectionMessage = rejection?.detail === "seller-not-admitted" ? s.simSellerNotAdmitted
    : rejection?.detail?.startsWith("customer-period-fact-unavailable:") ? s.simCustomerPeriodUnavailable
    : rejection?.detail === "scope-not-satisfied" || rejection?.detail === "empty-scope" ? s.simScopeNotMatched
    : rejection?.reason === "condition-not-met" ? s.simConditionsNotMet
    : rejection ? previewRejectionLabel(rejection.reason, culture) : null;
  const payable = result && !uncertain ? result.order.payableMinor : null;
  const hasBenefits = (result?.fired.length ?? 0) > 0;
  const changeInvalid = (key: string, value: string | null) => setInvalidInputs(previous => {
    const next = { ...previous }; if (value === null) delete next[key]; else next[key] = value; return next;
  });
  const edit = (patch: Partial<Inputs>) => setInputs(current => ({ ...current, ...patch }));
  const editLine = (index: number, patch: Partial<ScenarioBasketLine>) =>
    setInputs(current => ({ ...current, basket: current.basket.map((line, itemIndex) => itemIndex === index ? { ...line, ...patch } : line) }));
  const addLines = (offerIds: readonly string[]) => {
    setInputs(current => {
      const existing = new Set(current.basket.map(line => line.offerId));
      const additions: ScenarioBasketLine[] = PREVIEW_OFFERS.filter(offer => offerIds.includes(offer.id) && !existing.has(offer.id))
        .map(offer => ({ offerId: offer.id, variantId: "variant-1", sellerId: offer.sellerPartyId, quantity: 1, unit: "piece", unitPriceMinor: offer.unitPriceMinor }));
      return { ...current, basket: [...current.basket, ...additions] };
    });
    setPickingItems(false);
  };
  const removeLine = (index: number) => {
    edit({ basket: inputs.basket.filter((_, itemIndex) => itemIndex !== index) });
    setInvalidInputs(previous => {
      const next: Record<string, string> = {};
      for (const [key, value] of Object.entries(previous)) {
        if (!key.startsWith("line-")) { next[key] = value; continue; }
        const priorIndex = Number(key.slice(5));
        if (priorIndex !== index) next[`line-${priorIndex > index ? priorIndex - 1 : priorIndex}`] = value;
      }
      return next;
    });
  };
  const sellerLabel = (id: string) => {
    const seller = PREVIEW_SELLERS.find(item => item.id === id);
    return seller ? resolveRegistryFixtureLabel(seller.labels, registry, m.fundingPayerSeller) : m.fundingPayerSeller;
  };
  const market = inputs.market === "iran" ? "IR" : inputs.market === "uae" ? "AE" : inputs.market;

  return (
    <section className="min-w-0 space-y-4" data-testid="promotion-preview-simulator">
      <header>
        <h2 className="text-lg font-bold text-foreground">{s.title}</h2>
        <p className="mt-1 text-sm text-muted">{s.sampleNote} {s.simBasketSourceNote}</p>
      </header>

      <div className="grid min-w-0 gap-3 xl:grid-cols-[minmax(0,3fr)_minmax(0,2fr)]">
        <div className="min-w-0 space-y-3">
          <Card className="!p-4" data-testid="promotion-preview-sim-basket">
            <div className="mb-3 flex flex-wrap items-center justify-between gap-2">
              <h3 className="text-base font-semibold">{s.basket}</h3>
              <div className="flex gap-2">
                {inputs.basket.length > 0 ? <Button type="button" tone="ghost" onClick={() => {
                  edit({ basket: [] });
                  setInvalidInputs(previous => Object.fromEntries(Object.entries(previous).filter(([key]) => !key.startsWith("line-"))));
                }}>{s.simClearBasket}</Button> : null}
                <Button type="button" tone="secondary" data-testid="sim-add-offer" onClick={() => setPickingItems(true)}>{s.addLine}</Button>
              </div>
            </div>
            {pickingItems ? <PreviewSimulatorBasketPicker selectedIds={inputs.basket.map(line => line.offerId)} onClose={() => setPickingItems(false)} onConfirm={addLines} /> : null}
            <div className="divide-y divide-border rounded-lg border border-border">
              {inputs.basket.map((line, index) => {
                const offer = PREVIEW_OFFERS.find(row => row.id === line.offerId);
                const key = `line-${index}`;
                return <div key={`${line.offerId}-${index}`} className="grid min-w-0 items-end gap-2 p-3 sm:grid-cols-[minmax(0,1fr)_minmax(0,7rem)_auto]" data-testid={`promotion-preview-sim-line-${index}`}>
                  <div className="min-w-0 self-center">
                    <p className="break-words text-sm font-semibold">{offer ? resolveRegistryFixtureLabel(offer.labels, registry, s.simUnknownValue) : s.simUnknownValue}</p>
                    <p className="mt-1 text-xs text-muted">{sellerLabel(line.sellerId)} · {fmtMoney(line.unitPriceMinor)} / {line.unit === "kg" ? m.unitKg : m.unitPiece}</p>
                  </div>
                  <Field id={`sim-line-qty-${index}`} label={s.lineQty}>
                    <MoneyInput value={line.quantity} culture={culture} decimalPlaces={line.unit === "kg" ? 3 : 0}
                      testId={`promotion-preview-sim-line-qty-${index}`} ariaLabel={s.lineQty} invalidText={invalidInputs[key] ?? null}
                      onInvalidTextChange={value => changeInvalid(key, value)}
                      onChange={(value, valid, canonical) => { if (valid && value !== null && value > 0) editLine(index, { quantity: value }); else if (valid) changeInvalid(key, canonical || " "); }} />
                  </Field>
                  <Button type="button" tone="ghost" className="!h-11 !min-h-11 !w-9 !p-0 text-muted hover:!text-danger" aria-label={s.removeLine} title={s.removeLine} onClick={() => removeLine(index)}><Trash2 className="h-4 w-4" aria-hidden="true" /></Button>
                </div>;
              })}
              {inputs.basket.length === 0 ? <p className="p-4 text-sm text-muted">{s.simBasketUnavailable}</p> : null}
            </div>
            <div className="mt-3 grid min-w-0 gap-3 sm:grid-cols-2">
              <Field id="sim-ship-method" label={s.simShippingMethod}>
                <SearchableSelect value={inputs.shipping.method} label={s.simShippingMethod} placeholder={s.simUnknownValue}
                  options={(PREVIEW_FIELD_OPTIONS.shippingMethod ?? []).map(row => ({ value: row.id, label: labelOf("shippingMethod", row.id) }))}
                  searchLabel={s.simSearch} emptyLabel={s.simEmpty} fitViewport
                  onChange={value => edit({ shipping: { ...inputs.shipping, method: value } })} />
              </Field>
              <Field id="sim-ship-cost" label={s.shippingBase}>
                <MoneyInput value={inputs.shipping.costMinor} culture={culture} decimalPlaces={0} suffix={currencyLabel}
                  testId="promotion-preview-sim-ship-cost" ariaLabel={s.shippingBase} invalidText={invalidInputs.shipping ?? null}
                  onInvalidTextChange={value => changeInvalid("shipping", value)}
                  onChange={(value, valid, canonical) => { if (valid && value !== null) edit({ shipping: { ...inputs.shipping, costMinor: value, quote: "known" } }); else if (valid) changeInvalid("shipping", canonical || " "); }} />
              </Field>
            </div>
            {inputs.shipping.quote === "unknown" ? <p className="mt-2 text-xs text-warning">{s.simShippingUnavailable}</p> : null}
          </Card>

          <Card className="!p-4" data-testid="promotion-preview-sim-customer">
            <h3 className="mb-3 text-base font-semibold">{s.customer}</h3>
            <div className="grid min-w-0 gap-3 sm:grid-cols-2">
              <Field id="sim-customer" label={s.customerPick}>
                <SearchableSelect value={inputs.customerId} label={s.customerPick} placeholder={s.simUnknownValue}
                  options={PREVIEW_SCENARIO_CUSTOMERS.map(row => ({ value: row.id, label: resolveRegistryFixtureLabel(row.labels, registry, s.simUnknownValue) }))}
                  searchLabel={s.simSearch} emptyLabel={s.simEmpty} fitViewport testId="promotion-preview-sim-customer-select"
                  onChange={value => edit({ customerId: value, unknownFacts: inputs.unknownFacts.filter(field => !["firstPurchase", "membershipTier", "lifetimeOrderCount", "lifetimeSpend"].includes(field)) })} />
              </Field>
              <Field id="sim-payment" label={previewFactLabel("paymentMethod", culture)}>
                <SearchableSelect value={inputs.paymentMethod} label={previewFactLabel("paymentMethod", culture)} placeholder={s.simUnknownValue}
                  options={[{ value: "", label: s.simUnknownValue }, ...(PREVIEW_FIELD_OPTIONS.paymentMethod ?? []).map(row => ({ value: row.id, label: labelOf("paymentMethod", row.id) }))]}
                  searchLabel={s.simSearch} emptyLabel={s.simEmpty} fitViewport
                  onChange={value => edit({ paymentMethod: value, unknownFacts: inputs.unknownFacts.filter(field => field !== "paymentMethod") })} />
              </Field>
              <Field id="sim-market" label={previewFactLabel("market", culture)}>
                <SearchableSelect value={market} label={previewFactLabel("market", culture)} placeholder={s.simUnknownValue}
                  options={[{ value: "IR", label: labelOf("market", "iran") }, { value: "AE", label: labelOf("market", "uae") }]}
                  searchLabel={s.simSearch} emptyLabel={s.simEmpty} fitViewport
                  onChange={value => edit({ market: value })} />
              </Field>
              <Field id="sim-channel" label={previewFactLabel("salesChannel", culture)}>
                <SearchableSelect value={inputs.channel} label={previewFactLabel("salesChannel", culture)} placeholder={s.simUnknownValue}
                  options={(PREVIEW_FIELD_OPTIONS.salesChannel ?? []).map(row => ({ value: row.id, label: labelOf("salesChannel", row.id) }))}
                  searchLabel={s.simSearch} emptyLabel={s.simEmpty} fitViewport
                  onChange={value => edit({ channel: value })} />
              </Field>
              {campaign?.claimPolicy === "code" ? <Field id="sim-coupon" label={previewFactLabel("couponCode", culture)}>
                <Input value={inputs.coupon} dir="ltr" data-testid="promotion-preview-sim-coupon" onChange={event => edit({ coupon: event.target.value.toUpperCase(), unknownFacts: inputs.unknownFacts.filter(field => field !== "couponCode") })} />
              </Field> : null}
            </div>
          </Card>

        </div>

        <div className="min-w-0 space-y-3 xl:self-start">
          <Card className="!p-4" data-testid="promotion-preview-sim-financial">
            <div className="flex flex-wrap items-center justify-between gap-2 border-b border-border pb-3">
              <h3 className="text-base font-semibold">{s.simResultTitle}</h3>
              <Badge tone={blockedMessage || uncertain ? "warning" : hasBenefits ? "success" : "neutral"}>
                {blockedMessage || uncertain ? s.simNoResult : hasBenefits ? s.simApplied : s.simNotApplied}
              </Badge>
            </div>
            {blockedMessage ? <p className="mt-3 text-sm text-warning" data-testid={limitsInvalid ? "promotion-preview-sim-limits-invalid" : "promotion-preview-sim-unavailable"}>{blockedMessage}</p> : null}
            {limitsInvalid && onNavigateLimits ? <Button type="button" tone="secondary" className="mt-3" onClick={onNavigateLimits}>{s.simFixLimits}</Button> : null}
            {rejectionMessage ? <p className="mt-3 text-sm text-muted">{rejectionMessage}</p> : null}
            {result && !uncertain ? <>
              <dl className="space-y-2 py-3 text-sm">
                <div className="flex justify-between gap-3"><dt className="text-muted">{s.subtotal}</dt><dd className="tabular-nums">{fmtMoney(result.order.subtotalMinor)}</dd></div>
                <div className="flex justify-between gap-3"><dt className="text-muted">{s.directDiscount}</dt><dd className="tabular-nums text-success">−{fmtMoney(result.order.lineDiscountMinor)}</dd></div>
                <div className="flex justify-between gap-3"><dt className="text-muted">{s.shippingBase}</dt><dd className="tabular-nums">{fmtMoney(result.order.shippingBaseMinor)}</dd></div>
                <div className="flex justify-between gap-3"><dt className="text-muted">{s.shippingDiscount}</dt><dd className="tabular-nums text-success">−{fmtMoney(result.order.shippingDiscountMinor)}</dd></div>
              </dl>
              <div className="flex flex-wrap items-center justify-between gap-2 rounded-lg bg-primary/5 p-3">
                <span className="text-sm font-semibold">{s.payableBeforeTax}</span>
                <strong className="text-lg tabular-nums text-primary" data-testid="promotion-preview-sim-payable">{payable === null ? m.dash : fmtMoney(payable)}</strong>
              </div>
              <p className="mt-2 text-xs text-muted" data-testid="promotion-preview-sim-tax">{s.taxNotCalculated}</p>
            </> : !blockedMessage && !rejectionMessage ? <p className="mt-3 text-sm text-muted">{s.simNoResult}</p> : null}
            {evaluated ? <p className="mt-2 text-xs text-muted">{s.simTestDate}: {new Intl.DateTimeFormat(culture, { dateStyle: "medium" }).format(new Date(evaluated.nowIso))}</p> : null}
          </Card>

          {result && result.fired.length > 0 ? <Card className="!p-4" data-testid="promotion-preview-sim-applied">
            <h3 className="mb-2 font-semibold">{s.appliedBenefits}</h3>
            <div className="divide-y divide-border">
              {result.fired.map(row => {
                const giftCount = (row.gifts ?? []).reduce((total, gift) => total + gift.qty, 0) + (row.giftItems ?? []).reduce((total, gift) => total + gift.quantity, 0);
                return <div key={row.rewardId} className="space-y-1 py-2 text-sm">
                  <div className="flex justify-between gap-2"><span>{text(benefitFamilyKey(row.kind))}</span><strong className="tabular-nums">{row.points !== null ? `${fmt.format(row.points)} ${s.pointsDeferred}` : row.benefitMinor > 0 ? fmtMoney(row.benefitMinor) : m.dash}</strong></div>
                  {giftCount > 0 ? <p className="text-xs text-muted">{s.giftSelection}: {fmt.format(giftCount)}</p> : null}
                  {(row.giftItems ?? []).map(gift => <p key={gift.key} className="text-xs text-muted">{gift.productTitle} × {fmt.format(gift.quantity)}</p>)}
                  {row.giftCostMinor !== undefined && row.giftFunding ? <div className="rounded-lg bg-secondary/30 p-2 text-xs">
                    <p className="flex justify-between gap-2 font-semibold"><span>{s.simGiftCost}</span><span>{fmtMoney(row.giftCostMinor)}</span></p>
                    {row.giftSellerFundingReconciled === false || row.giftPartnerFundingReconciled === false ? <p className="text-warning">{s.simMoneyUnreconciled}</p> : [
                      { label: m.fundingPayerPlatform, amount: row.giftFunding.platformMinor },
                      { label: m.fundingPayerSeller, amount: row.giftFunding.sellerMinor },
                      ...(row.giftPartnerAttribution ?? []).map(partner => ({ label: fundingPartnerLabel(partner.partnerId, registry, m, partnerNames, false), amount: partner.amountMinor })),
                    ].filter(part => part.amount > 0).map((part, index) => <p key={index} className="flex justify-between gap-2"><span>{part.label}</span><span>{fmtMoney(part.amount)}</span></p>)}
                  </div> : giftCount > 0 ? <p className="text-xs text-warning">{m.fundingGiftUnvalued}</p> : null}
                  {row.giftChoice?.status === "pending" ? <p className="text-xs text-warning">{s.simGiftPending}</p> : null}
                  {row.kind === "deferred-credit" ? <p className="text-xs text-muted">{s.cashbackDeferred}</p> : null}
                </div>;
              })}
            </div>
          </Card> : null}

          {summary && result && summary.benefitMinor > 0 ? <Card className="!p-4" data-testid="promotion-preview-sim-actual-money">
            <h3 className="font-semibold">{s.simMoneyTitle}</h3>
            {hasBenefits && summary.reconciled ? <>
              <p className="my-2 flex justify-between gap-2 text-sm"><span>{s.simMoneyBenefit}</span><strong className="tabular-nums">{fmtMoney(summary.benefitMinor)}</strong></p>
              <div className="divide-y divide-border">
                {[{ key: "platform", label: m.fundingPayerPlatform, amount: summary.platformMinor },
                  { key: "seller", label: m.fundingPayerSeller, amount: summary.sellerMinor },
                  ...summary.partners.map(partner => ({ key: `partner-${partner.partnerId}`, label: fundingPartnerLabel(partner.partnerId, registry, m, partnerNames, false), amount: partner.amountMinor }))]
                  .filter(row => row.amount > 0).map(row => <p key={row.key} className="flex justify-between gap-2 py-2 text-sm" data-testid={`sim-money-${row.key}`}>
                    <span>{row.label}</span><span className="tabular-nums">{pct(summary.benefitMinor > 0 ? row.amount / summary.benefitMinor : 0)} · {fmtMoney(row.amount)}</span>
                  </p>)}
              </div>
            </> : <p className="mt-2 text-sm text-muted" data-testid={hasBenefits ? "sim-money-unreconciled" : "sim-money-unavailable"}>
              {hasBenefits ? s.simMoneyUnreconciled : s.simMoneyUnavailable}</p>}
          </Card> : null}
        </div>
      </div>

      {campaign ? <PreviewSimParticipationCard campaign={campaign} edition={edition} participation={participation} materialFingerprint={materialFingerprint} onSimulateResponse={onSimulateResponse} /> : null}
    </section>
  );
}
