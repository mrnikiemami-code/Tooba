"use client";

/**
 * TOOBA-PROMOTION-P0 — شبیه‌ساز سبد قابل‌ویرایش (پیش‌نمایش طراحی).
 *
 * سبد واقعی ساخته نمی‌شود: اقلام/تعداد/مشتری/ارسال/زمان/کد در حافظه ویرایش می‌شوند و
 * همان `previewSimulate` ناب اجرا می‌شود. برچسب «سناریوی فرضی» همیشه دیده می‌شود.
 * واقعیت‌های نامعلوم هرگز صلاحیت نمی‌سازند و فقط ارزیابی سه‌مقداری شرط را نشان می‌دهند.
 */

import { useMemo, useState } from "react";
import { Badge, Button, Card, Checkbox, Field, Input, MoneyDisplay, SearchableSelect, Select } from "../../../../design-system";
import {
  PREVIEW_NOW_ISO,
  PREVIEW_STORE_CURRENCY,
  previewCartFacts,
  previewCampaignRules,
  previewEvaluateTree,
  previewLocaleLanguageId,
  previewPattern,
  previewSimulate,
  previewSimulationIsConsistent,
  previewTextFor,
  type PreviewCampaign,
  type PreviewCartFixture,
  type PreviewCartLine,
  type PreviewFactField,
  type PreviewLocale,
  type PreviewSimulationResult,
  type PreviewTruth,
} from "./preview-model.ts";
import { PREVIEW_CARTS, PREVIEW_OFFERS, previewCart, previewFieldOptions } from "./preview-fixtures.ts";
import { previewChoiceOptions } from "./preview-choice.tsx";
import {
  formatPreviewMoney,
  formatPreviewNumber,
  previewEvidenceLabel,
  previewOptionLabel,
  previewRejectionLabel,
  previewRewardKindLabel,
  type PreviewMessages,
} from "./preview-i18n.ts";

const UNKNOWN_FIELDS: readonly PreviewFactField[] = [
  "customerSegment",
  "membershipTier",
  "firstPurchase",
  "lifetimeOrderCount",
  "lifetimeSpend",
  "market",
  "salesChannel",
  "paymentMethod",
  "shippingMethod",
  "couponCode",
  "dayOfWeek",
];

const TRUTH_KEYS = { true: "simTruthTrue", false: "simTruthFalse", unknown: "simTruthUnknown" } as const satisfies Record<PreviewTruth, keyof PreviewMessages>;

function cloneCart(cart: PreviewCartFixture): PreviewCartFixture {
  return {
    ...cart,
    lines: cart.lines.map((line) => ({ ...line, titles: { ...line.titles } })),
    organizationPartyIds: [...cart.organizationPartyIds],
  };
}

function FundingBars({ result, messages, locale }: { result: PreviewSimulationResult; messages: PreviewMessages; locale: PreviewLocale }) {
  const rows: Array<{ label: string; value: number; className: string }> = [
    { label: messages.platform, value: result.funding.platformMinor, className: "bg-primary" },
    { label: messages.seller, value: result.funding.sellerMinor, className: "bg-info" },
    { label: messages.partner, value: result.funding.partnerMinor, className: "bg-warning" },
  ];
  const total = Math.max(1, result.funding.benefitMinor);
  return (
    <div className="space-y-1">
      <div className="flex h-2.5 w-full overflow-hidden rounded-full bg-secondary" role="img" aria-label={messages.fundingTotalLabel}>
        {rows.map((row) => (row.value > 0 ? <div key={row.label} className={`h-full ${row.className}`} style={{ width: `${(row.value / total) * 100}%` }} /> : null))}
      </div>
      <div className="flex flex-wrap gap-x-3 gap-y-1 text-[11px] text-muted">
        {rows.map((row) => (
          <span key={row.label}>
            {row.label}: <span className="tabular-nums text-foreground">{formatPreviewMoney(row.value, locale)}</span>
          </span>
        ))}
      </div>
    </div>
  );
}

function NumericField({ id, label, value, step = 1, onChange }: { id: string; label: string; value: number; step?: number; onChange: (value: number) => void }) {
  return (
    <Field id={id} label={label}>
      <Input
        type="number"
        inputMode="numeric"
        min={0}
        step={step}
        dir="ltr"
        value={String(value)}
        onChange={(event) => {
          const parsed = Number(event.target.value);
          onChange(Number.isFinite(parsed) && parsed >= 0 ? parsed : 0);
        }}
      />
    </Field>
  );
}

function ChoiceField({ id, label, field, value, locale, onChange }: { id: string; label: string; field: PreviewFactField; value: string; locale: PreviewLocale; onChange: (value: string) => void }) {
  return (
    <Field id={id} label={label}>
      <Select value={value} onChange={(event) => onChange(event.target.value)}>
        <option value="">—</option>
        {previewFieldOptions(field).map((option) => (
          <option key={option.id} value={option.id}>
            {previewOptionLabel(option.labels, locale)}
          </option>
        ))}
      </Select>
    </Field>
  );
}

export function PreviewSimulator({
  campaigns,
  cart,
  locale,
  messages,
  couponCode,
  unknownFields,
  onCartChange,
  onCouponChange,
  onUnknownFieldsChange,
}: {
  campaigns: readonly PreviewCampaign[];
  cart: PreviewCartFixture;
  locale: PreviewLocale;
  messages: PreviewMessages;
  couponCode: string;
  unknownFields: readonly PreviewFactField[];
  onCartChange: (cart: PreviewCartFixture) => void;
  onCouponChange: (code: string) => void;
  onUnknownFieldsChange: (fields: PreviewFactField[]) => void;
}) {
  const languageId = previewLocaleLanguageId(locale);
  const fa = locale === "fa";
  const [nowIso, setNowIso] = useState(PREVIEW_NOW_ISO);
  const result = useMemo(() => previewSimulate({ campaigns, cart, couponCode: couponCode.trim() || null, nowIso, unknownFields }), [campaigns, cart, couponCode, nowIso, unknownFields]);
  const consistent = previewSimulationIsConsistent(result);
  const facts = useMemo(() => previewCartFacts(cart, couponCode.trim() || null), [cart, couponCode]);
  const factsWithUnknown = useMemo(() => ({ ...facts, unknownFields }), [facts, unknownFields]);

  const campaignName = (id: string): string => {
    const campaign = campaigns.find((row) => row.id === id);
    return campaign ? previewTextFor(campaign.names, languageId) || campaign.id : id;
  };
  const lineName = (lineId: string): string => {
    const line = cart.lines.find((row) => row.id === lineId);
    return line ? previewTextFor(line.titles, languageId) : lineId;
  };

  const update = (patch: Partial<PreviewCartFixture>) => onCartChange({ ...cart, ...patch });
  const updateLine = (lineId: string, patch: Partial<PreviewCartLine>) => onCartChange({ ...cart, lines: cart.lines.map((line) => (line.id === lineId ? { ...line, ...patch } : line)) });
  const removeLine = (lineId: string) => onCartChange({ ...cart, lines: cart.lines.filter((line) => line.id !== lineId) });
  const addLine = (offerId: string) => {
    const offer = PREVIEW_OFFERS.find((row) => row.id === offerId);
    if (!offer || cart.lines.some((line) => line.offerId === offerId)) return;
    let nextIndex = cart.lines.length + 1;
    while (cart.lines.some(line => line.id === `line-${nextIndex}`)) nextIndex++;
    const line: PreviewCartLine = {
      id: `line-${nextIndex}`,
      offerId: offer.id,
      variantId: "variant-1",
      categoryId: offer.categoryId,
      brandId: offer.brandId,
      sellerPartyId: offer.sellerPartyId,
      unitPriceMinor: offer.unitPriceMinor,
      quantity: 1,
      titles: { ...offer.labels },
    };
    onCartChange({ ...cart, lines: [...cart.lines, line] });
  };

  return (
    <section className="space-y-3" data-testid="promotion-preview-simulator">
      <div className="flex flex-wrap items-start justify-between gap-2">
        <div>
          <h2 className="text-lg font-black text-foreground">{messages.simulatorTitle}</h2>
          <p className="mt-1 max-w-3xl text-xs text-muted">{messages.simulatorSubtitle}</p>
        </div>
        <Badge tone="warning">{messages.simHypothetical}</Badge>
      </div>
      <p role="note" className="text-[11px] text-muted">{messages.simHypotheticalNote}</p>

      <Card className="!p-3">
        <div className="flex flex-wrap items-center justify-between gap-2">
          <p className="text-[11px] font-black text-foreground">{messages.simEditCart}</p>
          <div role="group" aria-label={messages.simLoadPreset} className="flex flex-wrap gap-1">
            {PREVIEW_CARTS.map((fixture) => (
              <Button key={fixture.id} type="button" tone={fixture.id === cart.id ? "primary" : "secondary"} className="px-2 text-[11px]" onClick={() => onCartChange(cloneCart(previewCart(fixture.id)))}>
                {previewTextFor(fixture.titles, languageId)}
              </Button>
            ))}
          </div>
        </div>

        <div className="mt-2 space-y-2">
          <div className="flex flex-wrap items-end gap-2">
            <div className="min-w-0 flex-1">
              <p className="mb-1 text-[11px] font-bold text-muted">{messages.simItemsTitle}</p>
              <SearchableSelect label={messages.simAddItem} placeholder={messages.simAddItem} searchLabel={messages.choiceSearch} emptyLabel={messages.choiceEmpty} fitViewport value="" options={previewChoiceOptions(PREVIEW_OFFERS.filter(offer => !cart.lines.some(line => line.offerId === offer.id)), locale)} onChange={addLine} testId="promotion-preview-sim-offer" />
            </div>
          </div>
          {cart.lines.length === 0 ? <p className="text-[11px] text-muted">{messages.simNoItems}</p> : null}
          {cart.lines.map((line) => (
            <div key={line.id} className="grid gap-1.5 rounded-lg border border-border p-2 sm:grid-cols-[1fr_8rem_auto] sm:items-end">
              <div>
                <p className="text-xs font-bold text-foreground">{previewTextFor(line.titles, languageId)}</p>
                <p className="text-[11px] text-muted">{formatPreviewMoney(line.unitPriceMinor, locale)} · {formatPreviewMoney(line.unitPriceMinor * line.quantity, locale)}</p>
              </div>
              <Field id={`sim-line-${line.id}-qty`} label={messages.simQty}>
                <Input type="number" inputMode="decimal" min={0.5} step={0.5} dir="ltr" value={String(line.quantity)} onChange={(event) => updateLine(line.id, { quantity: Math.max(0.5, Number(event.target.value) || 0.5) })} />
              </Field>
              <Button type="button" tone="ghost" className="px-2 text-[11px] text-danger" onClick={() => removeLine(line.id)}>
                {messages.simRemoveItem}
              </Button>
            </div>
          ))}
        </div>

        <div className="mt-3 grid gap-2 sm:grid-cols-2 lg:grid-cols-4">
          <ChoiceField id="sim-segment" label={messages.simCustomerSegment} field="customerSegment" value={cart.customerSegment} locale={locale} onChange={(customerSegment) => update({ customerSegment })} />
          <ChoiceField id="sim-membership" label={messages.simMembership} field="membershipTier" value={cart.membershipTier} locale={locale} onChange={(membershipTier) => update({ membershipTier })} />
          <NumericField id="sim-orders" label={messages.simOrderCount} value={cart.lifetimeOrderCount} onChange={(lifetimeOrderCount) => update({ lifetimeOrderCount })} />
          <NumericField id="sim-lifetime" label={messages.simLifetimeSpend} value={cart.lifetimeSpendMinor} step={100000} onChange={(lifetimeSpendMinor) => update({ lifetimeSpendMinor })} />
          <ChoiceField id="sim-shipping" label={messages.simShippingMethod} field="shippingMethod" value={cart.shippingMethod} locale={locale} onChange={(shippingMethod) => update({ shippingMethod })} />
          <NumericField id="sim-shipping-cost" label={messages.simShippingCost} value={cart.shippingCostMinor} step={10000} onChange={(shippingCostMinor) => update({ shippingCostMinor })} />
          <ChoiceField id="sim-payment" label={messages.simPaymentMethod} field="paymentMethod" value={cart.paymentMethod} locale={locale} onChange={(paymentMethod) => update({ paymentMethod })} />
          <ChoiceField id="sim-day" label={messages.simDay} field="dayOfWeek" value={cart.dayOfWeek} locale={locale} onChange={(dayOfWeek) => update({ dayOfWeek })} />
          <ChoiceField id="sim-market" label={messages.simMarket} field="market" value={cart.market} locale={locale} onChange={(market) => update({ market })} />
          <ChoiceField id="sim-channel" label={messages.simChannel} field="salesChannel" value={cart.salesChannel} locale={locale} onChange={(salesChannel) => update({ salesChannel })} />
          <Field id="sim-now" label={messages.timezoneLabel} hint={messages.simulationNote}>
            <Input
              type="datetime-local"
              dir="ltr"
              value={nowIso.slice(0, 16)}
              onChange={(event) => setNowIso(event.target.value ? `${event.target.value}:00.000Z` : PREVIEW_NOW_ISO)}
            />
          </Field>
          <Field id="sim-coupon" label={messages.couponCodeLabel} hint={messages.couponHint}>
            <Input value={couponCode} placeholder={messages.couponPlaceholder} dir="ltr" onChange={(event) => onCouponChange(event.target.value.toUpperCase())} />
          </Field>
          <div className="flex items-end pb-2">
            <Checkbox label={messages.simFirstPurchase} checked={cart.firstPurchase} onChange={(event) => update({ firstPurchase: event.target.checked })} />
          </div>
        </div>
      </Card>

      <Card className="!p-3">
        <h3 className="text-sm font-black text-foreground">{messages.simUnknownTitle}</h3>
        <p className="mt-1 text-[11px] text-muted">{messages.simUnknownHint}</p>
        <div className="mt-2 flex flex-wrap gap-x-3 gap-y-1">
          {UNKNOWN_FIELDS.map((field) => (
            <Checkbox
              key={field}
              label={messages[`fact${field.charAt(0).toUpperCase()}${field.slice(1)}` as keyof PreviewMessages] ?? field}
              checked={unknownFields.includes(field)}
              onChange={(event) =>
                onUnknownFieldsChange(event.target.checked ? [...unknownFields, field] : unknownFields.filter((item) => item !== field))
              }
            />
          ))}
        </div>
        <div className="mt-2 space-y-1">
          <p className="text-[11px] font-bold text-muted">{messages.simConditionTruth}</p>
          {campaigns.map((campaign) =>
            previewCampaignRules(campaign).map((rule) => {
              const evaluation = previewEvaluateTree(rule.condition, factsWithUnknown);
              return (
                <div key={`${campaign.id}-${rule.id}`} className="flex flex-wrap items-center gap-1 text-[11px]">
                  <span className="font-bold text-foreground">{campaignName(campaign.id)}</span>
                  <Badge tone={evaluation.truth === "true" ? "success" : evaluation.truth === "unknown" ? "warning" : "neutral"}>{messages[TRUTH_KEYS[evaluation.truth]]}</Badge>
                </div>
              );
            }),
          )}
        </div>
      </Card>

      <div className="grid gap-3 lg:grid-cols-2">
        <Card className="!p-3">
          <div className="flex flex-wrap items-center justify-between gap-2">
            <h3 className="text-sm font-black text-foreground">{messages.orderSummary}</h3>
            <Badge tone={consistent ? "success" : "danger"}>{consistent ? messages.consistencyOk : messages.consistencyBad}</Badge>
          </div>
          <dl className="mt-2 space-y-1 text-xs">
            <div className="flex items-baseline justify-between gap-2">
              <dt className="text-muted">{messages.subtotal}</dt>
              <dd className="tabular-nums">{formatPreviewMoney(result.order.subtotalMinor, locale)}</dd>
            </div>
            <div className="flex items-baseline justify-between gap-2">
              <dt className="text-muted">{messages.lineDiscount}</dt>
              <dd className="tabular-nums text-success">−{formatPreviewMoney(result.order.lineDiscountMinor, locale)}</dd>
            </div>
            <div className="flex items-baseline justify-between gap-2">
              <dt className="text-muted">{messages.shippingBase}</dt>
              <dd className="tabular-nums">{formatPreviewMoney(result.order.shippingBaseMinor, locale)}</dd>
            </div>
            <div className="flex items-baseline justify-between gap-2">
              <dt className="text-muted">{messages.shippingDiscount}</dt>
              <dd className="tabular-nums text-success">−{formatPreviewMoney(result.order.shippingDiscountMinor, locale)}</dd>
            </div>
            <div className="mt-1 flex items-baseline justify-between gap-2 border-t border-border pt-1 text-sm font-black">
              <dt>{messages.payable}</dt>
              <dd>
                <MoneyDisplay amount={String(result.order.payableMinor)} currency={PREVIEW_STORE_CURRENCY} locale={fa ? "fa-IR" : "en-US"} />
              </dd>
            </div>
          </dl>
          <div className="mt-2 border-t border-border pt-2">
            <p className="mb-1 text-[11px] font-bold text-muted">{messages.fundingTotalLabel}</p>
            <FundingBars result={result} messages={messages} locale={locale} />
          </div>
          {result.budgetRemainingMinor !== null ? (
            <p className="mt-2 text-[11px] text-muted">{messages.budgetRemainingLabel}: {formatPreviewMoney(result.budgetRemainingMinor, locale)}</p>
          ) : null}
          <p className="mt-1 text-[11px] text-muted">{messages.summaryCounts.replace("{fired}", formatPreviewNumber(result.fired.length, locale)).replace("{rejected}", formatPreviewNumber(result.rejected.length, locale))}</p>
        </Card>

        <Card className="!p-3">
          <h3 className="text-sm font-black text-foreground">{messages.perLineTitle}</h3>
          <ul className="mt-2 space-y-2">
            {result.lineResults.map((line) => (
              <li key={line.lineId} className="rounded-lg border border-border p-2">
                <p className="text-xs font-bold text-foreground">{lineName(line.lineId)}</p>
                <p className="mt-0.5 text-[11px] text-muted">{messages.lineSubtotal}: {formatPreviewMoney(line.subtotalMinor, locale)} · {messages.lineDiscountCol}: {formatPreviewMoney(line.discountMinor, locale)}</p>
                <p className="text-[11px] text-foreground">{messages.linePayable}: {formatPreviewMoney(line.payableMinor, locale)}</p>
              </li>
            ))}
          </ul>
        </Card>
      </div>

      <Card className="!p-3">
        <h3 className="text-sm font-black text-foreground">{messages.firedTitle}</h3>
        {result.fired.length === 0 ? (
          <p className="mt-1 text-xs text-muted">{messages.noFired}</p>
        ) : (
          <ul className="mt-2 space-y-2">
            {result.fired.map((row) => {
              const campaign = campaigns.find((item) => item.id === row.campaignId);
              const pattern = campaign ? previewPattern(campaign.patternId) : undefined;
              return (
                <li key={`${row.campaignId}-${row.rewardId}`} className="rounded-lg border border-border p-2">
                  <div className="flex flex-wrap items-center gap-1.5">
                    <span className="text-xs font-black text-foreground">{campaignName(row.campaignId)}</span>
                    <span className="text-[10px] text-muted">{pattern ? previewTextFor(pattern.titles, languageId) : messages.dash}</span>
                    <Badge tone="success">{previewRewardKindLabel(row.kind, locale)}</Badge>
                    <span className="ms-auto text-xs font-black tabular-nums text-foreground">{formatPreviewMoney(row.benefitMinor, locale)}</span>
                  </div>
                  <div className="mt-1 grid gap-1 text-[11px] text-muted sm:grid-cols-2">
                    <p>
                      {messages.platform}: {formatPreviewMoney(row.funding.platformMinor, locale)} · {messages.seller}: {formatPreviewMoney(row.funding.sellerMinor, locale)}
                      {row.funding.partnerMinor > 0 ? ` · ${messages.partner}: ${formatPreviewMoney(row.funding.partnerMinor, locale)}` : ""}
                    </p>
                    <p>
                      {row.kind === "shipping" ? messages.shippingDiscount : row.payableBenefitMinor > 0 ? messages.lineDiscount : messages.rewardPostOrder}
                      {": "}
                      {row.kind === "gift-line" ? messages.giftLineEffect : row.points !== null ? messages.pointsEffect.replace("{points}", formatPreviewNumber(row.points, locale)) : row.kind === "deferred-credit" ? messages.deferredEffect.replace("{amount}", formatPreviewMoney(row.benefitMinor, locale)) : formatPreviewMoney(row.payableBenefitMinor, locale)}
                    </p>
                  </div>
                  {row.allocations.length > 0 ? (
                    <p className="mt-1 text-[11px] text-muted">
                      <span className="font-bold text-foreground">{messages.allocationTitle}: </span>
                      {row.allocations.map((allocation) => `${lineName(allocation.lineId)} (${formatPreviewMoney(allocation.amountMinor, locale)})`).join(" · ")}
                    </p>
                  ) : null}
                  {row.evidence.length > 0 ? (
                    <div className="mt-1 flex flex-wrap gap-1">
                      {row.evidence.map((code, index) => (
                        <span key={`${code}-${index}`} className="rounded-full bg-secondary px-2 py-0.5 text-[10px] text-muted">
                          {previewEvidenceLabel(code, locale)}
                        </span>
                      ))}
                    </div>
                  ) : null}
                </li>
              );
            })}
          </ul>
        )}
      </Card>

      <Card className="!p-3">
        <h3 className="text-sm font-black text-foreground">{messages.rejectedTitle}</h3>
        {result.rejected.length === 0 ? (
          <p className="mt-1 text-xs text-muted">{messages.noRejected}</p>
        ) : (
          <ul className="mt-2 space-y-1">
            {result.rejected.map((row) => (
              <li key={`${row.campaignId}-${row.reason}`} className="flex flex-wrap items-center gap-1 rounded-lg bg-secondary/40 px-2 py-1">
                <span className="text-xs font-bold text-foreground">{campaignName(row.campaignId)}</span>
                <Badge tone="warning">{previewRejectionLabel(row.reason, locale)}</Badge>
                {row.detail && campaigns.some((campaign) => campaign.id === row.detail) ? <span className="text-[10px] text-muted">{campaignName(row.detail)}</span> : null}
              </li>
            ))}
          </ul>
        )}
        <p className="mt-2 text-[11px] text-muted">{messages.nothingSaved}</p>
      </Card>
    </section>
  );
}
