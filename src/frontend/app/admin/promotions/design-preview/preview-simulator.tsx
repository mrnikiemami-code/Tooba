"use client";

/**
 * TOOBA-S11-A FINAL UI PREVIEW — Simulator tab (design only).
 * 20 labeled scenarios with internally consistent results; any edit marks the result stale.
 * No evaluation engine: scenario results are fixtures and only simple subtotal math is displayed.
 */

import { useMemo, useState } from "react";
import { Badge, Button, Card, Checkbox, Field, Input, MessageBox, Select } from "../../../../design-system";
import { useRegistryLocale } from "../../../../lib/i18n/locale-context.tsx";
import { promotionPreviewMessagesFor } from "../../../../lib/i18n/promotion-preview-messages.ts";
import { promotionLimitsFormMessagesFor } from "../../../../lib/i18n/promotion-limits-form-messages.ts";
import { promotionSimulatorMessagesFor, type PromotionSimulatorMessages } from "../../../../lib/i18n/promotion-simulator-messages.ts";
import type { PreviewEdition } from "./preview-model-final-preview.ts";
import type { PreviewCampaign } from "./preview-model.ts";
import { promotionPreviewText } from "../../../../lib/i18n/promotion-preview-messages.ts";
import { resolveRegistryFixtureLabel } from "../../../../lib/i18n/registry-locale-model.ts";
import { previewParticipationConsequence, type PreviewParticipationConsequence, type PreviewParticipationIssueCode, type PreviewSellerResponse } from "./preview-model-participation.ts";
import { previewCampaignFundingBlocker, previewEffectiveFunding, previewFundingContextOf } from "./preview-funding-model.ts";
import { partnerLabel as fundingPartnerLabel } from "./preview-funding-labels.ts";
import { previewIsLegacyRuleModel } from "./preview-model-rules.ts";
import { previewSimulate, previewSimulatedFundingByParty } from "./preview-model-simulation.ts";
import { previewCart } from "./preview-fixtures.ts";
import type { PreviewCartFixture } from "./preview-model-cart.ts";
import { useSellerDisplayNames, type ItemScopeResolutionState } from "./preview-item-scope-resolution.ts";
import {
  PREVIEW_SCENARIOS, PREVIEW_SCENARIO_CUSTOMERS, previewScenarioById, previewScenarioInputs,
  previewScenarioSignature, type PreviewScenario, type ScenarioBasketLine, type ScenarioKey, type ScenarioTruth,
} from "./preview-model-scenarios.ts";
import { PREVIEW_OFFERS } from "./preview-fixtures-catalog.ts";

const TRUTH_TONE: Record<ScenarioTruth, "success" | "neutral" | "warning"> = { true: "success", false: "neutral", unknown: "warning" };
const TRUTH_KEY = { true: "conditionsMatched", false: "conditionsUnmatched", unknown: "conditionsUnknown" } as const;

type Inputs = ReturnType<typeof previewScenarioInputs>;

const freshInputs = (scenario: PreviewScenario): Inputs => ({
  ...previewScenarioInputs(scenario),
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
    default: return "familyPercentage";
  }
}

const SIM_PARTICIPATION_ISSUES = {
  "participation-deadline-missing": "participationDeadlineMissing",
  "participation-deadline-invalid": "participationDeadlineInvalid",
  "participation-deadline-after-start": "participationDeadlineAfterStart",
  "participation-candidates-pending": "participationIssueCandidatesPending",
  "participation-no-accepted-sellers": "participationIssueNoAccepted",
} as const satisfies Record<PreviewParticipationIssueCode, keyof ReturnType<typeof promotionPreviewMessagesFor>>;

function PreviewSimParticipationCard({ campaign, edition, participation, activeScopeState, materialFingerprint, onSimulateResponse }: { campaign: PreviewCampaign; edition: PreviewEdition; participation?: PreviewParticipationConsequence; activeScopeState?: ItemScopeResolutionState; materialFingerprint?: string; onSimulateResponse?: (sellerId: string, state: { response: PreviewSellerResponse; acceptedTermsFingerprint?: string }) => void }) {
  const registry = useRegistryLocale();
  const pm = promotionPreviewMessagesFor(registry.locale.culture);
  const s = promotionSimulatorMessagesFor(registry.locale.culture);
  const fmt = new Intl.NumberFormat(registry.locale.culture);
  const [simulate, setSimulate] = useState<string | null>(null);
  const consequence = participation ?? previewParticipationConsequence(campaign, edition);
  const legacy = previewIsLegacyRuleModel(campaign);
  const sellerNames = useSellerDisplayNames(consequence.candidates.map(candidate => candidate.sellerId), registry.locale.culture);
  const nameOf = (sellerId: string) => {
    const candidate = consequence.candidates.find(row => row.sellerId === sellerId);
    return sellerNames[sellerId] ?? (candidate ? resolveRegistryFixtureLabel(candidate.labels, registry, sellerId) : sellerId);
  };
  const included = consequence.accepted;
  const excluded = consequence.excluded;
  const countText = (value: number) => fmt.format(value);
  const scopeReady = activeScopeState?.status === "ready" && activeScopeState.result.status === "valid";
  const simulateCandidate = simulate ? consequence.candidates.find(row => row.sellerId === simulate) ?? null : null;
  const setResponse = (sellerId: string, response: PreviewSellerResponse) => {
    if (!onSimulateResponse) return;
    onSimulateResponse(sellerId, response === "accepted"
      ? { response, acceptedTermsFingerprint: materialFingerprint ?? "" }
      : { response });
    setSimulate(null);
  };
  return (
    <Card className="!p-3">
      <div data-testid="promotion-preview-sim-participation">
        <div className="flex flex-wrap items-center justify-between gap-2">
          <p className="text-[11px] font-bold text-foreground">{pm.simParticipationTitle}</p>
          <Badge tone={consequence.mode === "platform" ? "info" : "neutral"}>
            {consequence.mode === "implicit-store" ? pm.participationModeImplicit : consequence.mode === "seller-owned" ? pm.participationModeSellerOwned : pm.participationModePlatform}
          </Badge>
        </div>
        {consequence.mode === "platform" ? (
          <div className="mt-1 space-y-1 text-[11px]">
            <p data-testid="sim-participation-included"><span className="font-bold text-foreground">{pm.simParticipationIncluded}:</span> <span className="text-muted">{included.map(nameOf).join(" · ") || pm.dash}</span></p>
            <p data-testid="sim-participation-pending"><span className="font-bold text-foreground">{pm.simParticipationPending}:</span> <span className="text-muted">{consequence.pending.map(nameOf).join(" · ") || pm.dash}</span></p>
            <p data-testid="sim-participation-excluded"><span className="font-bold text-foreground">{pm.simParticipationExcluded}:</span> <span className="text-muted">{excluded.map(nameOf).join(" · ") || pm.dash}</span></p>
            {consequence.candidatesPending ? <p className="text-warning">{consequence.candidates.length === 0 ? pm.participationCandidatesUnavailable : pm.participationPending}</p> : null}
            {consequence.issues.length > 0 ? (
              <ul data-testid="sim-participation-issues">
                {consequence.issues.map((code) => <li key={code} className="text-danger">{pm[SIM_PARTICIPATION_ISSUES[code]]}</li>)}
              </ul>
            ) : null}
          </div>
        ) : (
          <p className="mt-1 text-[11px] text-muted">{consequence.mode === "seller-owned" ? pm.participationSellerOwnedStatus : pm.participationStoreStatus}</p>
        )}
        <div className="mt-2 border-t border-border pt-2">
          <p className="text-[11px] font-bold text-foreground">{pm.simScopeTitle}</p>
          {legacy ? (
            <p className="mt-1 text-[11px] text-warning">{pm.simScopeLegacyNote}</p>
          ) : (
            <div className="mt-1 space-y-0.5 text-[11px]" data-testid="sim-scope-status">
              <p className="text-muted">
                {pm.simScopeItemsTitle}: <span className="font-bold text-foreground">
                  {activeScopeState?.status === "loading" || !activeScopeState ? pm.itemsLoading : scopeReady ? pm.itemsStatusValid : pm.scopeUnavailable}
                </span>
                {scopeReady ? " · " + promotionPreviewText(pm.simScopeCounts, {
                  products: countText(activeScopeState!.result.productCount),
                  offers: countText(activeScopeState!.result.offerCount),
                  sellers: countText(activeScopeState!.result.sellerCount),
                }) : ""}
              </p>
            </div>
          )}
        </div>
        {/* Scenario-only seller response simulation — never in the business form, never on the
            seller's behalf in the real workflow. Changes local preview sample data only. */}
        {consequence.mode === "platform" && onSimulateResponse && consequence.candidates.length > 0 ? (
          <div className="mt-2 border-t border-border pt-2" data-testid="sim-response-controls">
            <p className="text-[11px] font-bold text-foreground">{s.simResponseTitle}</p>
            <div className="mt-1 flex flex-wrap gap-1.5">
              {consequence.candidates.slice(0, 8).map((candidate) => (
                <Button key={candidate.sellerId} type="button" tone="secondary" className="min-h-8 px-2 text-[11px]"
                  data-testid={`sim-response-${candidate.sellerId}`} onClick={() => setSimulate(candidate.sellerId)}>
                  {s.simResponseAction}: {nameOf(candidate.sellerId)}
                </Button>
              ))}
            </div>
          </div>
        ) : null}
        <MessageBox
          open={simulateCandidate !== null}
          title={s.simResponseTitle}
          text={s.simResponseNote}
          closeLabel={s.simResponseClose}
          testId="sim-response-dialog"
          onClose={() => setSimulate(null)}
          actions={simulateCandidate ? (
            <>
              <Button type="button" tone="secondary" className="min-h-9 px-2 text-[11px]" data-testid="sim-response-pending"
                onClick={() => setResponse(simulateCandidate.sellerId, "pending")}>{s.simResponsePending}</Button>
              <Button type="button" tone="ghost" className="min-h-9 px-2 text-[11px]" data-testid="sim-response-declined"
                onClick={() => setResponse(simulateCandidate.sellerId, "declined")}>{s.simResponseRejected}</Button>
              <Button type="button" className="min-h-9 px-2 text-[11px]" data-testid="sim-response-accepted"
                onClick={() => setResponse(simulateCandidate.sellerId, "accepted")}>{s.simResponseAccepted}</Button>
            </>
          ) : null}
        />
      </div>
    </Card>
  );
}

export function PreviewSimulator({
  currency, edition, comboEnabled, onComboChange, campaign, participation, activeScopeState, materialFingerprint, onSimulateResponse, limitsInvalid = false,
}: {
  currency: string;
  edition: PreviewEdition;
  comboEnabled: boolean;
  onComboChange: (enabled: boolean) => void;
  campaign?: PreviewCampaign;
  participation?: PreviewParticipationConsequence;
  activeScopeState?: ItemScopeResolutionState;
  materialFingerprint?: string;
  onSimulateResponse?: (sellerId: string, state: { response: PreviewSellerResponse; acceptedTermsFingerprint?: string }) => void;
  limitsInvalid?: boolean;
}) {
  const registry = useRegistryLocale();
  const m = promotionPreviewMessagesFor(registry.locale.culture);
  const lm = promotionLimitsFormMessagesFor(registry.locale.culture);
  const s = promotionSimulatorMessagesFor(registry.locale.culture);
  const [scenarioId, setScenarioId] = useState(PREVIEW_SCENARIOS[0]!.id);
  const [inputs, setInputs] = useState<Inputs>(() => freshInputs(PREVIEW_SCENARIOS[0]!));
  const scenario = previewScenarioById(scenarioId)!;
  const signature = useMemo(() => previewScenarioSignature({ ...inputs, comboEnabled }), [inputs, comboEnabled]);
  const expected = useMemo(() => previewScenarioSignature(previewScenarioInputs(scenario)), [scenario]);
  const stale = signature !== expected;
  const result = scenario.result;
  const currencyCode = currency;
  const fmtMoney = (minor: number) => `${new Intl.NumberFormat(registry.locale.culture).format(Math.round(minor))} ${currencyCode}`;
  const pct = (bps: number) => new Intl.NumberFormat(registry.locale.culture, { style: "percent", maximumFractionDigits: 2 }).format(bps / 10_000);

  // The scenario numbers above are static fixtures. This block is the live draft: the same canonical
  // effective-funding resolver the funding tab and the simulation engine use, evaluated against the
  // current draft, so the reviewer sees the actual authored split (or an explicit fail-closed gate)
  // rather than a sample. It never writes and never settles anything.
  const liveFunding = useMemo(() => {
    if (!campaign) return null;
    const fundingContext = previewFundingContextOf(edition, campaign.ownerSellerId ?? null);
    const benefits = Array.isArray(campaign.rules) ? campaign.rules.flatMap((rule) => rule.rewards) : campaign.rewards;
    const rows = benefits.map((reward) => ({
      id: reward.id,
      titleKey: benefitFamilyKey(reward.kind, reward.kind === "gift-line" ? reward.giftMode : undefined),
      effective: previewEffectiveFunding(
        { fundingPlanV2: campaign.fundingPlanV2, benefitFundingV2: campaign.benefitFundingV2, benefitId: reward.id },
        fundingContext,
        reward.funding,
      ),
    }));
    return { blocker: previewCampaignFundingBlocker(campaign, fundingContext), rows, authored: Boolean(campaign.fundingPlanV2) || Object.keys(campaign.benefitFundingV2 ?? {}).length > 0 };
  }, [campaign, edition]);

  // Actual simulated money for the current draft: the same canonical previewSimulate engine that
  // enforces conditions, caps, floors, seller admission and exact splits. Money shown here is the
  // real canonical outcome (after cap/floor), itemized per named partner via the reconciled
  // partnerAttribution — never the sample fixture total multiplied by current percentages.
  const liveSimulation = useMemo(() => {
    if (!campaign || limitsInvalid) return null;
    const lines = inputs.basket.map((line, index) => {
      const offer = PREVIEW_OFFERS.find((row) => row.id === line.offerId);
      return {
        id: `sim-line-${index}`,
        offerId: line.offerId,
        variantId: line.variantId,
        categoryId: offer?.categoryId ?? "cat-general",
        brandId: offer?.brandId ?? "brand-general",
        sellerPartyId: line.sellerId,
        unitPriceMinor: line.unitPriceMinor,
        quantity: line.quantity,
        titles: { "lang-en": offer?.labels["lang-en"] ?? line.offerId },
      };
    });
    const cart: PreviewCartFixture = {
      ...previewCart("cart-simulator"),
      lines,
      shippingCostMinor: inputs.shipping.costMinor,
      shippingMethod: inputs.shipping.method,
      market: inputs.market,
      salesChannel: inputs.channel,
    };
    // Drafts are never active yet, so the preview-only engine is asked "if this draft were active
    // now". Nothing is persisted or settled; status is not part of the negotiated material terms.
    const simulated = previewSimulate({ campaigns: [{ ...campaign, status: "active" }], cart, couponCode: inputs.coupon || null, edition });
    return { summary: previewSimulatedFundingByParty(simulated), firedCount: simulated.fired.length };
  }, [campaign, edition, inputs, limitsInvalid]);

  const apply = (next: PreviewScenario) => { setScenarioId(next.id); setInputs(freshInputs(next)); };
  const edit = (patch: Partial<Inputs>) => setInputs((current) => ({ ...current, ...patch }));
  const editLine = (index: number, patch: Partial<ScenarioBasketLine>) =>
    edit({ basket: inputs.basket.map((line, itemIndex) => itemIndex === index ? { ...line, ...patch } : line) });
  const addLine = (offerId: string) => {
    const offer = PREVIEW_OFFERS.find((item) => item.id === offerId);
    if (!offer) return;
    edit({ basket: [...inputs.basket, { offerId, variantId: "variant-1", sellerId: offer.sellerPartyId, quantity: 1, unit: "piece", unitPriceMinor: offer.unitPriceMinor }] });
  };
  const text = (key: ScenarioKey) => (s as Record<string, string>)[key] ?? (m as Record<string, string>)[key] ?? String(key);
  const customer = PREVIEW_SCENARIO_CUSTOMERS.find((row) => row.id === inputs.customerId) ?? PREVIEW_SCENARIO_CUSTOMERS[0]!;

  return (
    <section className="space-y-3" data-testid="promotion-preview-simulator">
      <div className="flex flex-wrap items-start justify-between gap-2">
        <div>
          <h2 className="text-lg font-black text-foreground">{s.title}</h2>
          <p className="mt-1 max-w-3xl text-xs text-muted">{s.sampleNote}</p>
        </div>
        <div className="flex flex-wrap items-center gap-1">
          <Badge tone="info">{edition === "single-store" ? m.fundingEditionSingle : m.fundingEditionMarket}</Badge>
          <Badge tone={comboEnabled ? "success" : "neutral"}>{comboEnabled ? s.comboOn : s.comboOff}</Badge>
          <Badge tone="warning">{s.fixtureNote}</Badge>
        </div>
      </div>

      {campaign ? <PreviewSimParticipationCard campaign={campaign} edition={edition} participation={participation} activeScopeState={activeScopeState} materialFingerprint={materialFingerprint} onSimulateResponse={onSimulateResponse} /> : null}

      <Card className="!p-3" data-testid="promotion-preview-sim-scenario">
        <div className="flex flex-wrap items-end gap-2">
          <Field id="sim-scenario" label={s.scenario} hint={s.scenarioHint}>
            <Select value={scenarioId} data-testid="promotion-preview-sim-scenario-select" onChange={(event) => apply(previewScenarioById(event.target.value) ?? scenario)}>
              {PREVIEW_SCENARIOS.map((row) => <option key={row.id} value={row.id}>{row.id.toUpperCase()} · {text(row.titleKey)}</option>)}
            </Select>
          </Field>
          <Button type="button" tone="secondary" className="min-h-9 px-2 text-xs" onClick={() => apply(scenario)}>{s.applyScenario}</Button>
          <p className="min-w-0 flex-1 text-[11px] text-muted">{text(scenario.descKey)}</p>
        </div>
      </Card>

      <div className="grid gap-2 lg:grid-cols-2">
        <Card className="!p-3" data-testid="promotion-preview-sim-customer">
          <p className="text-[11px] font-bold text-foreground">{s.customer}</p>
          <div className="mt-1 grid gap-2 sm:grid-cols-2">
            <Field id="sim-customer" label={s.customerPick}>
              <Select value={inputs.customerId} data-testid="promotion-preview-sim-customer-select" onChange={(event) => edit({ customerId: event.target.value })}>
                {PREVIEW_SCENARIO_CUSTOMERS.map((row) => <option key={row.id} value={row.id}>{resolveRegistryFixtureLabel(row.labels, registry, row.id)}</option>)}
              </Select>
            </Field>
            <p className="self-end pb-2 text-[11px] text-muted">{customer.segment} · {customer.membership}</p>
            <Field id="sim-market" label={m.spSeller}>
              <Select value={inputs.market} onChange={(event) => edit({ market: event.target.value })}>
                <option value="IR">IR</option><option value="AE">AE</option>
              </Select>
            </Field>
            <Field id="sim-channel" label={m.spVariant}>
              <Select value={inputs.channel} onChange={(event) => edit({ channel: event.target.value })}>
                <option value="web">web</option><option value="app">app</option>
              </Select>
            </Field>
            <Field id="sim-coupon" label={s.rejectReason}>
              <Input value={inputs.coupon} dir="ltr" data-testid="promotion-preview-sim-coupon" onChange={(event) => edit({ coupon: event.target.value.toUpperCase() })} />
            </Field>
            <div className="flex items-end pb-1">
              <Checkbox label={m.combinable} checked={comboEnabled} onChange={(event) => onComboChange(event.target.checked)} />
            </div>
          </div>
          <div className="mt-2 flex flex-wrap gap-x-3 gap-y-1">
            {["firstPurchase", "membershipTier", "couponCode", "paymentMethod"].map((field) => (
              <Checkbox key={field} label={`${s.unknownFacts}: ${field}`} checked={inputs.unknownFacts.includes(field)}
                onChange={(event) => edit({ unknownFacts: event.target.checked ? [...inputs.unknownFacts, field] : inputs.unknownFacts.filter((item) => item !== field) })} />
            ))}
          </div>
        </Card>

        <Card className="!p-3" data-testid="promotion-preview-sim-basket">
          <div className="flex flex-wrap items-center justify-between gap-2">
            <p className="text-[11px] font-bold text-foreground">{s.basket}{edition === "marketplace-platform" && new Set(inputs.basket.map((line) => line.sellerId)).size > 1 ? " · " + s.multiSeller : ""}</p>
            <Field id="sim-add-offer" label={s.addLine}>
              <Select value="" onChange={(event) => { if (event.target.value) addLine(event.target.value); }}>
                <option value="">{m.add}</option>
                {PREVIEW_OFFERS.filter((offer) => !inputs.basket.some((line) => line.offerId === offer.id)).map((offer) => (
                  <option key={offer.id} value={offer.id}>{resolveRegistryFixtureLabel(offer.labels, registry, offer.id)}</option>
                ))}
              </Select>
            </Field>
          </div>
          {inputs.basket.map((line, index) => (
            <div key={`${line.offerId}-${index}`} className="mt-1 grid gap-1 sm:grid-cols-[1.5fr_5rem_5rem_auto]" data-testid={`promotion-preview-sim-line-${index}`}>
              <div className="min-w-0">
                <p className="truncate text-[11px] font-bold">{line.offerId} · {line.variantId}</p>
                <p className="text-[10px] text-muted">{s.lineSeller}: {line.sellerId} · {fmtMoney(line.unitPriceMinor)}</p>
              </div>
              <Input type="number" inputMode="decimal" min={1} step={1} dir="ltr" data-testid={`promotion-preview-sim-line-qty-${index}`} value={String(line.quantity)}
                onChange={(event) => editLine(index, { quantity: Math.max(1, Math.round(Number(event.target.value) || 1)) })} />
              <Select value={line.unit} onChange={(event) => editLine(index, { unit: event.target.value as "piece" | "kg" })}>
                <option value="piece">{m.unitPiece}</option><option value="kg">{m.unitKg}</option>
              </Select>
              <Button type="button" tone="ghost" className="px-2 text-[10px] text-danger" onClick={() => edit({ basket: inputs.basket.filter((_, itemIndex) => itemIndex !== index) })}>{s.removeLine}</Button>
            </div>
          ))}
          <div className="mt-2 grid gap-2 sm:grid-cols-3">
            <Field id="sim-ship-method" label={s.shippingQuote}>
              <Select value={inputs.shipping.method} onChange={(event) => edit({ shipping: { ...inputs.shipping, method: event.target.value } })}>
                <option value="standard">standard</option><option value="express">express</option><option value="pickup">pickup</option>
              </Select>
            </Field>
            <Field id="sim-ship-cost" label={s.shippingQuote}>
              <Input type="number" inputMode="numeric" min={0} step={10000} dir="ltr" data-testid="promotion-preview-sim-ship-cost" value={String(inputs.shipping.costMinor)}
                onChange={(event) => edit({ shipping: { ...inputs.shipping, costMinor: Math.max(0, Number(event.target.value) || 0) } })} />
            </Field>
            <Field id="sim-ship-quote" label={s.shippingUnknown}>
              <Select value={inputs.shipping.quote} onChange={(event) => edit({ shipping: { ...inputs.shipping, quote: event.target.value as "known" | "unknown" } })}>
                <option value="known">{m.agreementApproved}</option><option value="unknown">{s.shippingUnknown}</option>
              </Select>
            </Field>
          </div>
        </Card>
      </div>

      {stale ? (
        <Card className="!p-3" data-testid="promotion-preview-sim-stale">
          <p className="text-sm font-black text-warning">{s.stale}</p>
          <p className="mt-1 text-[11px] text-muted">{s.staleHint}</p>
        </Card>
      ) : (
        <>
          <Card className="!p-3" data-testid="promotion-preview-sim-conditions">
            <p className="text-[11px] font-bold text-foreground">{s.conditionsMatched} / {s.conditionsUnmatched} / {s.conditionsUnknown}</p>
            <div className="mt-1 grid gap-1 sm:grid-cols-3">
              {(["true", "false", "unknown"] as ScenarioTruth[]).map((truth) => (
                <div key={truth} className="rounded-lg border border-border p-1.5" data-testid={`sim-conditions-${truth}`}>
                  <Badge tone={TRUTH_TONE[truth]}>{text(TRUTH_KEY[truth])}</Badge>
                  <ul className="mt-1 space-y-0.5 text-[11px] text-muted">
                    {result.conditions.filter((condition) => condition.state === truth).map((condition) => <li key={condition.key}>• {text(condition.key)}</li>)}
                  </ul>
                </div>
              ))}
            </div>
          </Card>

          <div className="grid gap-2 lg:grid-cols-2">
            <Card className="!p-3" data-testid="promotion-preview-sim-applied">
              <p className="text-[11px] font-bold text-foreground">{s.appliedBenefits}</p>
              {result.applied.length === 0 ? <p className="mt-1 text-[11px] text-muted">{s.rejectedBenefits}</p> : null}
              {result.applied.map((row) => (
                <div key={row.key} className="mt-1 flex items-center justify-between gap-2 text-[11px]">
                  <span className="text-foreground">{text(row.key)}{row.detailKey ? " · " + text(row.detailKey) : ""}</span>
                  <span className="tabular-nums text-muted">{row.kind === "payable" || row.kind === "direct" || row.kind === "special" || row.kind === "shipping" ? fmtMoney(row.amountMinor) : row.kind === "gift" ? s.giftSelection : row.kind === "cashback" ? s.cashbackDeferred : s.pointsDeferred}</span>
                </div>
              ))}
              <p className="mt-2 text-[11px] font-bold text-foreground">{s.rejectedBenefits}</p>
              {result.rejected.length === 0 ? <p className="text-[11px] text-muted">{m.dash}</p> : null}
              {result.rejected.map((row) => (
                <p key={row.key} className="mt-0.5 text-[11px] text-muted">{text(row.key)} — {s.rejectReason}: {text(row.reasonKey)}</p>
              ))}
              {result.gift ? (
                <p className="mt-1 text-[11px] text-muted" data-testid="promotion-preview-sim-gift">{s.giftSelection}: {result.gift.selected} · {s.giftUnavailable}: {result.gift.unavailable}</p>
              ) : null}
            </Card>

            <Card className="!p-3" data-testid="promotion-preview-sim-limits-funding">
              <p className="text-[11px] font-bold text-foreground">{s.limitsApplied}</p>
              {result.limits.length === 0 ? <p className="text-[11px] text-muted">{m.dash}</p> : null}
              {result.limits.map((row) => <p key={row.key} className="mt-0.5 text-[11px] text-muted">{text(row.key)} — {text(row.stateKey)}</p>)}
              <p className="mt-2 text-[11px] font-bold text-foreground">{s.fundingDistribution}</p>
              {result.funding.length === 0 ? <p className="text-[11px] text-muted">{m.dash}</p> : null}
              {result.funding.map((row, index) => <p key={`${row.partyType}-${index}`} className="mt-0.5 text-[11px] text-muted">{row.partyType} — <span className="tabular-nums text-foreground">{fmtMoney(row.amountMinor)}</span></p>)}
              {result.pendingNote ? <p className="mt-1 text-[11px] text-warning">{text(result.pendingNote)}</p> : null}

              {campaign && liveFunding ? (
                <div className="mt-2 border-t border-border pt-2" data-testid="promotion-preview-sim-live-funding">
                  <p className="text-[11px] font-bold text-foreground">{m.fundingSimLiveDraft}</p>
                  {liveFunding.blocker ? (
                    <p className="mt-0.5 text-[11px] font-bold text-danger" data-testid="promotion-preview-sim-live-blocked">{m.fundingSimLiveBlocked}</p>
                  ) : !liveFunding.authored ? (
                    <p className="mt-0.5 text-[11px] text-muted">{m.fundingSimLiveNone}</p>
                  ) : liveFunding.rows.length === 0 ? (
                    <p className="mt-0.5 text-[11px] text-muted">{m.dash}</p>
                  ) : (
                    liveFunding.rows.map((row) => (
                      <p key={row.id} className="mt-0.5 text-[11px] text-muted" data-testid={`promotion-preview-sim-live-row-${row.id}`}>
                        {text(row.titleKey)} — {row.effective.ok && row.effective.split
                          ? [
                              row.effective.split.platformBps > 0 ? `${m.fundingModePlatform} ${pct(row.effective.split.platformBps)}` : null,
                              row.effective.split.sellerBps > 0 ? `${m.fundingModeSeller} ${pct(row.effective.split.sellerBps)}` : null,
                              ...row.effective.partners.map((partner) => `${fundingPartnerLabel(partner.partnerId, registry, m)} ${pct(partner.bps)}`),
                              row.effective.partners.length === 0 && row.effective.split.partnerBps > 0 ? `${m.fundingModePartner} ${pct(row.effective.split.partnerBps)}` : null,
                            ].filter(Boolean).join(" · ")
                          : m.fundingSimLiveBlocked}
                      </p>
                    ))
                  )}
                </div>
              ) : null}
            </Card>
          </div>

          {campaign && limitsInvalid ? (
            <Card className="!p-3" data-testid="promotion-preview-sim-limits-invalid">
              <p className="text-[11px] font-bold text-danger">{lm.invalidLimits}</p>
              <p className="mt-0.5 text-[11px] text-muted">{lm.limitsInvalidSimNote}</p>
            </Card>
          ) : null}

          {campaign && liveSimulation ? (
            <Card className="!p-3" data-testid="promotion-preview-sim-actual-money">
              <p className="text-[11px] font-bold text-foreground">{s.simMoneyTitle}</p>
              <p className="mt-0.5 text-[11px] text-muted tabular-nums">
                {s.simMoneyBenefit}: <span className="font-bold text-foreground">{fmtMoney(liveSimulation.summary.benefitMinor)}</span>
                {liveSimulation.firedCount === 0 ? ` · ${m.fundingSimLiveBlocked}` : ""}
              </p>
              {liveSimulation.firedCount > 0 && liveSimulation.summary.reconciled ? (
                <div className="mt-1 space-y-0.5 text-[11px]">
                  {([
                    { key: "platform", label: m.fundingPayerPlatform, amountMinor: liveSimulation.summary.platformMinor },
                    { key: "seller", label: m.fundingPayerSeller, amountMinor: liveSimulation.summary.sellerMinor },
                    ...liveSimulation.summary.partners.map((partner) => ({
                      key: `partner-${partner.partnerId}`,
                      label: fundingPartnerLabel(partner.partnerId, registry, m),
                      amountMinor: partner.amountMinor,
                      partnerId: partner.partnerId,
                    })),
                  ] as Array<{ key: string; label: string; amountMinor: number; partnerId?: string }>)
                    .filter((row) => row.amountMinor > 0)
                    .map((row) => (
                    <p key={row.key} className="flex items-center justify-between gap-2" data-testid={row.partnerId ? `sim-money-partner-${row.partnerId}` : `sim-money-${row.key}`}>
                      <span className="text-muted">{row.label}</span>
                      <span className="tabular-nums text-foreground">
                        {liveSimulation.summary.benefitMinor > 0 ? `${pct(Math.round((row.amountMinor * 10_000) / liveSimulation.summary.benefitMinor))} · ` : ""}{fmtMoney(row.amountMinor)}
                      </span>
                    </p>
                  ))}
                  {liveSimulation.summary.partners.length === 0 && liveSimulation.summary.partnerMinor > 0 ? (
                    <p className="flex items-center justify-between gap-2">
                      <span className="text-muted">{m.fundingPayerPartner}</span>
                      <span className="tabular-nums text-foreground">{fmtMoney(liveSimulation.summary.partnerMinor)}</span>
                    </p>
                  ) : null}
                  <p className="pt-0.5 text-[10px] text-muted">{s.simMoneyReconciled}</p>
                </div>
              ) : liveSimulation.firedCount > 0 ? (
                <p className="mt-1 text-[11px] text-warning" data-testid="sim-money-unreconciled">{s.simMoneyUnreconciled}</p>
              ) : (
                <p className="mt-1 text-[11px] text-muted" data-testid="sim-money-unavailable">{s.simMoneyUnavailable}</p>
              )}
            </Card>
          ) : null}

          <Card className="!p-3" data-testid="promotion-preview-sim-financial">
            <p className="text-[11px] font-bold text-foreground">{s.payableBeforeTax}</p>
            <dl className="mt-1 grid gap-1 text-[11px] sm:grid-cols-2 lg:grid-cols-3">
              <div className="flex justify-between gap-2"><dt className="text-muted">{s.subtotal}</dt><dd className="tabular-nums">{fmtMoney(result.financial.subtotalMinor)}</dd></div>
              <div className="flex justify-between gap-2"><dt className="text-muted">{s.specialReduction}</dt><dd className="tabular-nums">−{fmtMoney(result.financial.specialReductionMinor)}</dd></div>
              <div className="flex justify-between gap-2"><dt className="text-muted">{s.directDiscount}</dt><dd className="tabular-nums">−{fmtMoney(result.financial.directDiscountMinor)}</dd></div>
              <div className="flex justify-between gap-2"><dt className="text-muted">{s.shippingBase}</dt><dd className="tabular-nums">{fmtMoney(result.financial.shippingBaseMinor)}</dd></div>
              <div className="flex justify-between gap-2"><dt className="text-muted">{s.shippingDiscount}</dt><dd className="tabular-nums">−{fmtMoney(result.financial.shippingDiscountMinor)}</dd></div>
              <div className="flex justify-between gap-2 font-black text-foreground"><dt>{s.payableBeforeTax}</dt><dd className="tabular-nums" data-testid="promotion-preview-sim-payable">{fmtMoney(result.financial.payableBeforeTaxMinor)}</dd></div>
            </dl>
            <p className="mt-1 text-[11px] text-warning" data-testid="promotion-preview-sim-tax">{s.taxNotCalculated} — {s.taxPending}</p>
            <div className="mt-1 grid gap-1 text-[11px] text-muted sm:grid-cols-2">
              <p>{s.cashbackDeferred}: {result.cashback ? `${fmtMoney(result.cashback.amountMinor)} · ${result.cashback.state === "pending" ? s.cashbackDeferred : s.cashbackReleased}` : m.dash}</p>
              <p>{s.pointsDeferred}: {result.points ?? m.dash}</p>
            </div>
            <p className="mt-1 text-[10px] text-muted">{s.sampleNote}</p>
          </Card>
        </>
      )}
    </section>
  );
}
