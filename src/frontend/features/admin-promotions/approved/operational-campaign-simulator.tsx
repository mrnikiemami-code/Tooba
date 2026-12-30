"use client";

import { useEffect, useRef, useState } from "react";
import { Button, Card, Field, Input } from "../../../design-system";
import { useRegistryLocale } from "../../../lib/i18n/locale-context.tsx";
import { promotionPreviewOwnerText } from "../../../lib/i18n/promotion-preview-owner-messages.ts";
import { validSimulatorCart, validSimulatorScenario, type SimulatorMode, type SimulatorScenarioInput, type SimulatorCartInput, type SimulatorGiftSelection, type SimulatorResult, type SimulatorStatus } from "../api/campaign-simulator-api.ts";
import { giftReferenceLabel } from "../api/gift-replacement-reference-labels.ts";
import { parsePreviewTierInteger } from "./preview-numeric-input.ts";
import type { PromotionWorkspaceController } from "./workspace-controller.ts";

const statusKeys = {
  "evaluated": "simActualEvaluated", "not-selected": "simActualNotSelected", "no-eligible": "simActualNoEligible",
  "choice-required": "simActualChoiceRequired", "incomplete-facts": "simActualIncomplete", "policy-blocked": "simActualPolicyBlocked",
  "resource-limit": "simActualLimited", "reprice-required": "simActualStale", "scenario-unavailable": "simActualUnavailable",
} as const satisfies Record<SimulatorStatus, Parameters<typeof promotionPreviewOwnerText>[1]>;

// Keep full minor-unit precision. Convert only the small fractional suffix to a number.
function money(minor: string, scale: number, culture: string) {
  const digits = minor.padStart(scale + 1, "0");
  const whole = scale === 0 ? digits : digits.slice(0, -scale);
  const integer = new Intl.NumberFormat(culture, { maximumFractionDigits: 0 }).format(BigInt(whole));
  if (!scale) return integer;
  const decimal = new Intl.NumberFormat(culture).formatToParts(1.1).find(p => p.type === "decimal")?.value ?? ".";
  const fraction = new Intl.NumberFormat(culture, { useGrouping: false, minimumIntegerDigits: scale }).format(Number(digits.slice(-scale)));
  return integer + decimal + fraction;
}

export function OperationalCampaignSimulator({ campaignId, editToken, controller, currency, disabled, actualAllowed = true }: {
  campaignId: string; editToken: string | null; controller: PromotionWorkspaceController;
  currency?: string; disabled: boolean; actualAllowed?: boolean;
}) {
  const { locale } = useRegistryLocale();
  const t = (key: Parameters<typeof promotionPreviewOwnerText>[1]) => promotionPreviewOwnerText(locale.culture, key);
  const [selectedMode, setSelectedMode] = useState<SimulatorMode>(actualAllowed ? "actual-cart" : "hypothetical");
  const [scenarioId, setScenarioId] = useState("");
  const [scenarioTime, setScenarioTime] = useState("");
  const mode = actualAllowed ? selectedMode : "hypothetical";
  const [cartId, setCartId] = useState("");
  const [version, setVersion] = useState("");
  const [shippingRevision, setShippingRevision] = useState("");
  const [paymentId, setPaymentId] = useState("");
  const [couponRef, setCouponRef] = useState("");
  const [gifts, setGifts] = useState<SimulatorGiftSelection[]>([]);
  const [result, setResult] = useState<SimulatorResult | null>(null);
  const [busy, setBusy] = useState(false);
  const [failed, setFailed] = useState(false);
  const generation = useRef(0);
  const simulate = controller.simulateCampaign;
  const simulateHypothetical = controller.simulateHypothetical;
  useEffect(() => () => { generation.current += 1; }, []);
  useEffect(() => {
    if (disabled) { generation.current += 1; setResult(null); setBusy(false); setFailed(false); setGifts([]); }
  }, [disabled]);
  const invalidate = () => { generation.current += 1; setResult(null); setFailed(false); setBusy(false); setGifts([]); };
  const parsedShippingRevision = parsePreviewTierInteger(shippingRevision);
  const cart: SimulatorCartInput = {
    cartId: cartId.trim(), expectedCartVersion: parsePreviewTierInteger(version) ?? 0, shippingSelectionRevision: parsedShippingRevision === undefined ? 0 : parsedShippingRevision,
    payment: paymentId.trim() ? { currency: currency ?? "", methodId: paymentId.trim() } : null,
    protectedCouponReference: couponRef.trim() || null, giftSelections: gifts,
  };
  const scenario: SimulatorScenarioInput = { scenarioId: scenarioId.trim(), evaluatedAt: scenarioTime.trim() };
  const available = Boolean(editToken && !disabled && (mode === "actual-cart" ? simulate : simulateHypothetical));
  const valid = mode === "actual-cart" ? validSimulatorCart(cart) : validSimulatorScenario(scenario);
  const run = async () => {
    if (!editToken || !available || busy || !valid) return;
    if (mode === "actual-cart" ? !simulate : !simulateHypothetical) return;
    const token = ++generation.current;
    setBusy(true); setResult(null); setFailed(false);
    try {
      const response = mode === "actual-cart"
        ? await simulate!(campaignId, editToken, cart)
        : await simulateHypothetical!(campaignId, editToken, scenario);
      if (generation.current === token) setResult(response);
    } catch { if (generation.current === token) setFailed(true); }
    finally { if (generation.current === token) setBusy(false); }
  };
  const selectGift = (choice: SimulatorGiftSelection) => setGifts(old => [
    ...old.filter(g => g.revisionId !== choice.revisionId || g.benefitId !== choice.benefitId), choice,
  ]);
  const visibleResult = available && result?.mode === mode ? result : null;
  const economics = visibleResult?.status === "evaluated" ? visibleResult.economics : null;
  const price = (value: string) => economics ? money(value, economics.currencyScale, locale.culture) : value;
  const referenceName = (offerId: string | null | undefined, bundleId: string | null | undefined, revision: number | null | undefined) =>
    giftReferenceLabel({ rowKind: bundleId ? "bundle" : "offer", referenceOfferId: offerId ?? "",
      bundleId: bundleId ?? null, bundleRevision: revision ?? null }, visibleResult?.referenceNames ?? {},
      t("simActualReferenceUnavailable"), locale.culture, t("simActualBundleRevision"));
  const number = (value: number) => new Intl.NumberFormat(locale.culture).format(value);
  return <div className="space-y-3" data-testid="promotion-operational-simulator">
    <Card className="!p-3">
      <h3 className="text-sm font-semibold">{t(mode === "actual-cart" ? "simActualTitle" : "simScenarioTitle")}</h3>
      {actualAllowed && simulate && simulateHypothetical ? <div className="mt-2 flex flex-wrap gap-2" role="group" aria-label={t("simScenarioMode")}>
        <Button type="button" tone={mode === "actual-cart" ? "primary" : "secondary"} disabled={busy || disabled} aria-pressed={mode === "actual-cart"}
          onClick={() => { if (mode !== "actual-cart") { invalidate(); setSelectedMode("actual-cart"); } }}>{t("simActualTitle")}</Button>
        <Button type="button" tone={mode === "hypothetical" ? "primary" : "secondary"} disabled={busy || disabled} aria-pressed={mode === "hypothetical"}
          onClick={() => { if (mode !== "hypothetical") { invalidate(); setSelectedMode("hypothetical"); } }}>{t("simScenarioTitle")}</Button>
      </div> : null}
      <p className="mt-1 text-xs text-muted">{t(mode === "actual-cart" ? "simActualNote" : "simScenarioNote")}</p>
      {!available ? <p role="status" className="mt-2 text-sm text-muted">{t("simActualUnavailable")}</p> : <>
        {mode === "actual-cart" ? <div className="mt-3 grid gap-3 sm:grid-cols-2 lg:grid-cols-3">
          <Field id="sim-real-cart" label={t("simActualCartId")}><Input id="sim-real-cart" dir="ltr" value={cartId} disabled={busy} onChange={e => { invalidate(); setCartId(e.target.value); }} /></Field>
          <Field id="sim-real-version" label={t("simActualCartVersion")}><Input id="sim-real-version" inputMode="numeric" dir="ltr" value={version} disabled={busy} onChange={e => { invalidate(); setVersion(e.target.value); }} /></Field>
          <Field id="sim-real-shipping" label={t("simActualShippingRevision")}><Input id="sim-real-shipping" inputMode="numeric" dir="ltr" value={shippingRevision} disabled={busy} onChange={e => { invalidate(); setShippingRevision(e.target.value); }} /></Field>
          <Field id="sim-real-payment" label={t("simActualPaymentId")}><Input id="sim-real-payment" dir="ltr" value={paymentId} disabled={busy} onChange={e => { invalidate(); setPaymentId(e.target.value); }} /></Field>
          <Field id="sim-real-coupon" label={t("simActualCouponReference")}><Input id="sim-real-coupon" dir="ltr" value={couponRef} disabled={busy} onChange={e => { invalidate(); setCouponRef(e.target.value); }} /></Field>
        </div> : <div className="mt-3 grid gap-3 sm:grid-cols-2">
          <Field id="sim-scenario-ref" label={t("simScenarioReference")}><Input id="sim-scenario-ref" dir="ltr" value={scenarioId} disabled={busy}
            onChange={e => { invalidate(); setScenarioId(e.target.value); }} /></Field>
          <Field id="sim-scenario-time" label={t("simScenarioTime")}><Input id="sim-scenario-time" dir="ltr" placeholder="YYYY-MM-DDTHH:mm:ssZ" value={scenarioTime} disabled={busy}
            onChange={e => { invalidate(); setScenarioTime(e.target.value); }} /></Field>
        </div>}
        <div className="mt-3"><Button type="button" disabled={busy || !valid} onClick={() => void run()}>{t(busy ? "simActualRunning" : "simActualRun")}</Button></div>
      </>}
    </Card>
    {failed && available ? <p role="alert" className="text-sm text-danger">{t("simActualFailed")}</p> : null}
    {visibleResult ? <p role="status" className="text-sm text-foreground">{t(visibleResult.mode === "hypothetical" && visibleResult.status === "evaluated" ? "simScenarioEvaluated" : statusKeys[visibleResult.status])}</p> : null}
    {visibleResult?.status === "choice-required" ? <Card className="!p-3">
      {visibleResult.giftChoices?.map(group => <div key={group.options[0]?.selection.benefitId} className="mb-2 flex flex-wrap gap-2">
        {group.options.map(option => {
          const chosen = gifts.some(g => g.benefitId === option.selection.benefitId && g.rowId === option.selection.rowId);
          return <Button type="button" key={option.selection.rowId} tone={chosen ? "primary" : "secondary"} disabled={busy} onClick={() => selectGift(option.selection)}>
            <span>{referenceName(option.offerId, option.bundleId, option.bundleRevision)}</span>
          </Button>;
        })}
      </div>)}
    </Card> : null}
    {economics ? <Card className="!p-3">
      <div className="grid grid-cols-2 gap-3 sm:grid-cols-4">
        {([["simActualMerchandiseBefore", economics.merchandiseOriginalMinor], ["simActualMerchandiseAfter", economics.merchandiseNetMinor],
          ["simActualShippingBefore", economics.shippingOriginalMinor], ["simActualShippingAfter", economics.shippingNetMinor]] as const).map(([key, amount]) =>
          <div key={key}><p className="text-xs text-muted">{t(key)}</p><p className="text-sm font-semibold">{price(amount)} <span dir="ltr">{economics.currency}</span></p></div>)}
      </div>
      <div className="mt-3 overflow-x-auto"><table className="w-full text-sm">
        <thead><tr className="border-b border-border">{(["simActualLine", "simActualBefore", "simActualAfter"] as const).map(k => <th key={k} className="px-2 py-2 text-start">{t(k)}</th>)}</tr></thead>
        <tbody>{economics.lines.map(l => <tr key={l.lineId} className="border-b border-border"><td className="px-2 py-2">{referenceName(l.referenceOfferId, l.bundleId, l.bundleRevision)} · {number(l.quantity)}</td><td className="px-2 py-2">{price(l.originalMinor)}</td><td className="px-2 py-2">{price(l.remainingMinor)}</td></tr>)}</tbody>
      </table></div>
      {economics.shippingGroups.length ? <div className="mt-3 overflow-x-auto"><table className="w-full text-sm">
        <thead><tr className="border-b border-border">{(["simActualGroup", "simActualBefore", "simActualAfter"] as const).map(k => <th key={k} className="px-2 py-2 text-start">{t(k)}</th>)}</tr></thead>
        <tbody>{economics.shippingGroups.map((g, i) => <tr key={g.groupId} className="border-b border-border"><td className="px-2 py-2">{t("simActualGroup")} {number(i + 1)} · {number(g.paidLineIds.length)} {t("simActualLine")}</td><td className="px-2 py-2">{price(g.originalMinor)}</td><td className="px-2 py-2">{price(g.remainingMinor)}</td></tr>)}</tbody>
      </table></div> : null}
      {economics.gifts.length ? <div className="mt-3"><p className="text-xs font-medium">{t("simActualGifts")}</p><ul className="space-y-1 text-sm">{economics.gifts.map(g => <li key={g.benefitId + ":" + g.rowId}><span>{referenceName(g.referenceOfferId, g.bundleId, g.bundleRevision)}</span> · {number(g.quantity)}</li>)}</ul></div> : null}
      {economics.deferredAwards.length ? <div className="mt-3"><p className="text-xs font-medium">{t("simActualDeferred")}</p><ul className="space-y-1 text-sm">{economics.deferredAwards.map((a, i) => <li key={a.benefitId + i}>{a.creditMinor != null ? price(a.creditMinor) : new Intl.NumberFormat(locale.culture).format(BigInt(a.loyaltyPoints!)) + " " + t("simActualPoints")}</li>)}</ul></div> : null}
    </Card> : null}
    {visibleResult?.shadow ? <Card className="!p-3"><p className="text-sm font-medium">{t(visibleResult.shadow.status === "compared" ? "simActualShadowCompared" : "simActualShadowUnavailable")}</p>
      {visibleResult.shadow.status === "compared" ? <><ul className="mt-1 list-disc ps-5 text-xs text-muted">{([[1, "simActualShadowDecision"], [2, "simActualShadowAmount"], [4, "simActualShadowAttribution"], [8, "simActualShadowRejection"], [16, "simActualShadowExtra"]] as const).filter(([flag]) => (visibleResult.shadow!.differences & flag) !== 0).map(([, key]) => <li key={key}>{t(key)}</li>)}</ul><p className="mt-1 text-xs text-muted">{t("simActualShadowFunding")}</p></> : null}
    </Card> : null}
  </div>;
}
