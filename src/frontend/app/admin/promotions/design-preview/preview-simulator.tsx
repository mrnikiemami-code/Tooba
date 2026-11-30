"use client";

/**
 * TOOBA-PROMOTION-P0 — شبیه‌ساز سبد (پیش‌نمایش طراحی).
 *
 * یک سبد نمونه انتخاب می‌شود و همان تابع ناب `previewSimulate` در حافظه اجرا می‌شود:
 * کدام کمپین اعمال شد، هر پاداش چه مزیتی داد، سهم هر تأمین‌کننده چقدر بود، به کدام خط
 * تخصیص یافت و کدام کمپین با چه دلیلی رد شد. هیچ سفارش/رزرو/درخواستی ساخته نمی‌شود.
 */

import { useMemo } from "react";
import { Badge, Button, Card, Field, Input, MoneyDisplay } from "../../../../design-system";
import {
  PREVIEW_STORE_CURRENCY,
  previewCartSubtotal,
  previewLocaleLanguageId,
  previewPattern,
  previewSimulate,
  previewSimulationIsConsistent,
  previewTextFor,
  type PreviewCampaign,
  type PreviewCartFixture,
  type PreviewLocale,
  type PreviewSimulationResult,
} from "./preview-model.ts";
import { PREVIEW_CARTS } from "./preview-fixtures.ts";
import {
  formatPreviewMoney,
  formatPreviewNumber,
  previewEvidenceLabel,
  previewRejectionLabel,
  previewRewardKindLabel,
  type PreviewMessages,
} from "./preview-i18n.ts";

function FundingBars({
  result,
  messages,
  locale,
}: {
  result: PreviewSimulationResult;
  messages: PreviewMessages;
  locale: PreviewLocale;
}) {
  const rows: Array<{ label: string; value: number; className: string }> = [
    { label: messages.platform, value: result.funding.platformMinor, className: "bg-primary" },
    { label: messages.seller, value: result.funding.sellerMinor, className: "bg-info" },
    { label: messages.partner, value: result.funding.partnerMinor, className: "bg-warning" },
  ];
  const total = Math.max(1, result.funding.benefitMinor);
  return (
    <div className="space-y-1">
      <div className="flex h-2.5 w-full overflow-hidden rounded-full bg-secondary" role="img" aria-label={messages.fundingTotalLabel}>
        {rows.map((row) =>
          row.value > 0 ? <div key={row.label} className={`h-full ${row.className}`} style={{ width: `${(row.value / total) * 100}%` }} /> : null,
        )}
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

export function PreviewSimulator({
  campaigns,
  locale,
  messages,
  cartId,
  couponCode,
  onCartChange,
  onCouponChange,
}: {
  campaigns: readonly PreviewCampaign[];
  locale: PreviewLocale;
  messages: PreviewMessages;
  cartId: string;
  couponCode: string;
  onCartChange: (cartId: string) => void;
  onCouponChange: (code: string) => void;
}) {
  const languageId = previewLocaleLanguageId(locale);
  const cart = useMemo<PreviewCartFixture>(
    () => PREVIEW_CARTS.find((row) => row.id === cartId) ?? PREVIEW_CARTS[0]!,
    [cartId],
  );
  const result = useMemo(
    () => previewSimulate({ campaigns, cart, couponCode: couponCode.trim() || null }),
    [campaigns, cart, couponCode],
  );
  const consistent = previewSimulationIsConsistent(result);
  const campaignName = (id: string): string => {
    const campaign = campaigns.find((row) => row.id === id);
    return campaign ? previewTextFor(campaign.names, languageId) || campaign.id : id;
  };
  const lineName = (lineId: string): string => {
    const line = cart.lines.find((row) => row.id === lineId);
    return line ? previewTextFor(line.titles, languageId) : lineId;
  };

  return (
    <section className="space-y-3" data-testid="promotion-preview-simulator">
      <div>
        <h2 className="text-lg font-black text-foreground">{messages.simulatorTitle}</h2>
        <p className="mt-1 max-w-3xl text-xs text-muted">{messages.simulatorSubtitle}</p>
      </div>

      <Card className="!p-3">
        <p className="text-[11px] font-black text-foreground">{messages.cartFixture}</p>
        <div role="group" aria-label={messages.cartFixture} className="mt-2 grid gap-2 sm:grid-cols-3">
          {PREVIEW_CARTS.map((fixture) => {
            const active = fixture.id === cart.id;
            return (
              <Button
                key={fixture.id}
                type="button"
                tone={active ? "primary" : "secondary"}
                aria-pressed={active}
                className="h-auto min-h-11 py-2 text-start"
                data-testid={`promotion-preview-cart-${fixture.id}`}
                onClick={() => onCartChange(fixture.id)}
              >
                <span className="text-xs font-black">{previewTextFor(fixture.titles, languageId)}</span>
                <span className="text-[11px] opacity-80">
                  {messages.lineCountLabel
                    .replace("{count}", formatPreviewNumber(fixture.lines.length, locale))
                    .replace("{quantity}", formatPreviewNumber(fixture.lines.reduce((sum, line) => sum + line.quantity, 0), locale))}
                  {" · "}
                  {formatPreviewMoney(previewCartSubtotal(fixture), locale)}
                </span>
              </Button>
            );
          })}
        </div>
        <div className="mt-2 grid gap-2 sm:grid-cols-2">
          <Field id="sim-coupon" label={messages.couponCodeLabel} hint={messages.couponHint}>
            <Input
              value={couponCode}
              placeholder={messages.couponPlaceholder}
              dir="ltr"
              onChange={(event) => onCouponChange(event.target.value.toUpperCase())}
            />
          </Field>
          <p className="self-end pb-2 text-[11px] text-muted">{messages.simulationNote}</p>
        </div>
      </Card>

      <div className="grid gap-3 lg:grid-cols-2">
        <Card className="!p-3">
          <div className="flex flex-wrap items-center justify-between gap-2">
            <h3 className="text-sm font-black text-foreground">{messages.orderSummary}</h3>
            <Badge tone={consistent ? "success" : "danger"}>
              {consistent ? messages.consistencyOk : messages.consistencyBad}
            </Badge>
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
                <MoneyDisplay
                  amount={String(result.order.payableMinor)}
                  currency={PREVIEW_STORE_CURRENCY}
                  locale={locale === "fa" ? "fa-IR" : "en-US"}
                />
              </dd>
            </div>
          </dl>
          <div className="mt-2 border-t border-border pt-2">
            <p className="mb-1 text-[11px] font-bold text-muted">{messages.fundingTotalLabel}</p>
            <FundingBars result={result} messages={messages} locale={locale} />
          </div>
          {result.budgetRemainingMinor !== null ? (
            <p className="mt-2 text-[11px] text-muted">
              {messages.budgetRemainingLabel}: {formatPreviewMoney(result.budgetRemainingMinor, locale)}
            </p>
          ) : null}
          <p className="mt-1 text-[11px] text-muted">
            {messages.summaryCounts
              .replace("{fired}", formatPreviewNumber(result.fired.length, locale))
              .replace("{rejected}", formatPreviewNumber(result.rejected.length, locale))}
          </p>
        </Card>

        <Card className="!p-3">
          <h3 className="text-sm font-black text-foreground">{messages.perLineTitle}</h3>
          <ul className="mt-2 space-y-2">
            {result.lineResults.map((line) => (
              <li key={line.lineId} className="rounded-lg border border-border p-2">
                <p className="text-xs font-bold text-foreground">{lineName(line.lineId)}</p>
                <p className="mt-0.5 text-[11px] text-muted">
                  {messages.lineSubtotal}: {formatPreviewMoney(line.subtotalMinor, locale)}
                  {" · "}
                  {messages.lineDiscountCol}: {formatPreviewMoney(line.discountMinor, locale)}
                </p>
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
                    <span className="font-mono text-[10px] text-muted" dir="ltr">
                      {pattern?.id ?? row.campaignId} · v{row.campaignVersion}
                    </span>
                    <Badge tone="success">{previewRewardKindLabel(row.kind, locale)}</Badge>
                    <span className="ms-auto text-xs font-black tabular-nums text-foreground">
                      {formatPreviewMoney(row.benefitMinor, locale)}
                    </span>
                  </div>
                  <div className="mt-1 grid gap-1 text-[11px] text-muted sm:grid-cols-2">
                    <p>
                      {messages.platform}: {formatPreviewMoney(row.funding.platformMinor, locale)}
                      {" · "}
                      {messages.seller}: {formatPreviewMoney(row.funding.sellerMinor, locale)}
                      {row.funding.partnerMinor > 0 ? ` · ${messages.partner}: ${formatPreviewMoney(row.funding.partnerMinor, locale)}` : ""}
                    </p>
                    <p>
                      {row.kind === "shipping" ? messages.shippingDiscount : row.payableBenefitMinor > 0 ? messages.lineDiscount : messages.rewardPostOrder}
                      {": "}
                      {row.kind === "gift-line"
                        ? messages.giftLineEffect
                        : row.points !== null
                          ? messages.pointsEffect.replace("{points}", formatPreviewNumber(row.points, locale))
                          : row.kind === "deferred-credit"
                            ? messages.deferredEffect.replace("{amount}", formatPreviewMoney(row.benefitMinor, locale))
                            : formatPreviewMoney(row.payableBenefitMinor, locale)}
                    </p>
                  </div>
                  {row.allocations.length > 0 ? (
                    <p className="mt-1 text-[11px] text-muted">
                      <span className="font-bold text-foreground">{messages.allocationTitle}: </span>
                      {row.allocations
                        .map((allocation) => `${lineName(allocation.lineId)} (${formatPreviewMoney(allocation.amountMinor, locale)})`)
                        .join(" · ")}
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
                {row.detail ? (
                  <span className="font-mono text-[10px] text-muted" dir="ltr">
                    {row.detail}
                  </span>
                ) : null}
              </li>
            ))}
          </ul>
        )}
        <p className="mt-2 text-[11px] text-muted">{messages.nothingSaved}</p>
      </Card>
    </section>
  );
}
