"use client";

/**
 * TOOBA-PROMOTION-P0 — زبانهٔ «اطلاعات پایه» (پیش‌نمایش طراحی).
 *
 * فیلدهای معنادار کمپین (نام/مالک/ارز/بازه/فعال‌سازی/توضیح) و فهرست قوانین مستقل.
 * مالک از فروشندهٔ مجاز انتخاب می‌شود (به‌صورت scope) و ارز از پیکربندی فروشگاه خوانده
 * می‌شود. هیچ مقدار پیش‌فرض تجاری حدس زده نمی‌شود؛ فیلد عددی خالی null می‌ماند.
 */

import { Badge, Button, Card, Field, Input, SearchableSelect, Select, Textarea } from "../../../../design-system";
import {
  PREVIEW_STORE_CURRENCY,
  previewCampaignRules,
  previewLocaleLanguageId,
  previewPattern,
  previewTextFor,
  previewTreeStats,
  type PreviewCampaign,
  type PreviewLocale,
  type PreviewRule,
} from "./preview-model.ts";
import { PREVIEW_SELLERS } from "./preview-fixtures.ts";
import { previewChoiceOptions } from "./preview-choice.tsx";
import { previewOptionLabel, previewStatusLabel, type PreviewMessages } from "./preview-i18n.ts";

function toInputValue(iso: string): string {
  return iso ? iso.slice(0, 16) : "";
}

function fromInputValue(value: string): string {
  return value ? `${value}:00.000Z` : "";
}

export function PreviewBasic({
  campaign,
  selectedRuleId,
  description,
  locale,
  messages,
  errors,
  onPatch,
  onDescriptionChange,
  onSelectRule,
  onAddRule,
  onRemoveRule,
  onDuplicateRule,
  onRenameRule,
}: {
  campaign: PreviewCampaign;
  selectedRuleId: string | null;
  description: string;
  locale: PreviewLocale;
  messages: PreviewMessages;
  errors: readonly string[];
  onPatch: (patch: Partial<PreviewCampaign>) => void;
  onDescriptionChange: (value: string) => void;
  onSelectRule: (id: string) => void;
  onAddRule: () => void;
  onRemoveRule: (id: string) => void;
  onDuplicateRule: (id: string) => void;
  onRenameRule: (id: string, value: string) => void;
}) {
  const fa = locale === "fa";
  const lang = previewLocaleLanguageId(locale);
  const rules = previewCampaignRules(campaign);
  const sellerId = campaign.scope?.sellerIds[0] ?? "";

  const setOwner = (nextSellerId: string) => {
    onPatch({
      scope: {
        sellerScoped: nextSellerId.length > 0,
        sellerIds: nextSellerId ? [nextSellerId] : [],
        protectedFromOtherDiscounts: campaign.scope?.protectedFromOtherDiscounts ?? false,
        excludedOfferIds: campaign.scope?.excludedOfferIds ?? [],
      },
    });
  };

  return (
    <section className="min-w-0 space-y-3" data-testid="promotion-preview-basic">
      <Card className="!p-3">
        <div className="grid gap-2 sm:grid-cols-2">
          <Field id="preview-name" label={fa ? "نام کمپین" : "Campaign name"}>
            <Input value={campaign.names[lang] ?? ""} onChange={(event) => onPatch({ names: { ...campaign.names, [lang]: event.target.value } })} />
          </Field>
          <div>
            <span className="mb-1 block text-sm font-medium">{messages.ownerLabel}</span>
            <SearchableSelect
              label={messages.ownerLabel}
              placeholder={fa ? "جستجوی مالک" : "Search owner"}
              searchLabel={fa ? "جستجوی فروشنده" : "Search seller"}
              emptyLabel={messages.choiceEmpty}
              fitViewport
              value={sellerId}
              options={[{ value: "", label: messages.listOwnerAll }, ...previewChoiceOptions(PREVIEW_SELLERS, locale)]}
              onChange={setOwner}
              testId="promotion-preview-owner"
            />
            <p className="mt-1 text-[11px] text-muted">{messages.ownerHint}</p>
          </div>
          <Field id="preview-currency" label={messages.currencyLabel} hint={fa ? "فقط ارز داده نمونه: ریال؛ ارزهای دیگر پس از اتصال به مرجع واقعی ارز." : "Sample data in IRR only; other currencies require the real currency authority."}>
            <Input value={PREVIEW_STORE_CURRENCY} readOnly dir="ltr" />
          </Field>
          <div className="grid gap-2 sm:grid-cols-2">
            <div>
              <span className="mb-1 block text-sm font-medium">{messages.statusVersionLabel}</span>
              <div className="rounded-ds border border-border bg-secondary/40 px-3 py-2 text-sm">
                {previewStatusLabel(campaign.status, locale)} · v{campaign.version}
              </div>
            </div>
            <Field id="preview-activation" label={messages.activationLabel}>
              <Select value={campaign.claimPolicy} onChange={(event) => onPatch({ claimPolicy: event.target.value as PreviewCampaign["claimPolicy"] })}>
                <option value="auto">{messages.activationAuto}</option>
                <option value="code">{messages.activationCoupon}</option>
              </Select>
            </Field>
          </div>
          <Field id="preview-start" label={messages.startLabel} hint={messages.timezoneLabel}>
            <Input type="datetime-local" value={toInputValue(campaign.validFrom)} onChange={(event) => onPatch({ validFrom: fromInputValue(event.target.value) })} />
          </Field>
          <Field id="preview-end" label={messages.endLabel} hint={messages.timezoneLabel}>
            <Input type="datetime-local" value={toInputValue(campaign.validTo)} onChange={(event) => onPatch({ validTo: fromInputValue(event.target.value) })} />
          </Field>
          {campaign.claimPolicy === "code" ? (
            <Field id="preview-coupon" label={messages.couponBinding} hint={messages.couponNormalized}>
              <Input value={campaign.couponCode ?? ""} dir="ltr" placeholder={messages.couponBindingPlaceholder} onChange={(event) => onPatch({ couponCode: event.target.value.trim().toUpperCase() || null })} />
            </Field>
          ) : null}
          <Field id="preview-description" label={messages.descriptionLabel} hint={messages.descriptionHint}>
            <Textarea value={description} onChange={(event) => onDescriptionChange(event.target.value)} />
          </Field>
        </div>
        {errors.length > 0 ? (
          <ul className="mt-2 space-y-0.5" role="alert">
            {errors.map((error) => (
              <li key={error} className="text-[11px] font-bold text-danger">
                {error}
              </li>
            ))}
          </ul>
        ) : null}
      </Card>

      <Card className="!p-3">
        <div className="flex flex-wrap items-center justify-between gap-2">
          <div>
            <h3 className="text-sm font-black text-foreground">{messages.rulesTitle}</h3>
            <p className="mt-0.5 text-[11px] text-muted">{messages.rulesSubtitle}</p>
          </div>
          <div className="flex flex-wrap items-center gap-1">
            <Badge tone="neutral">{messages.ruleCount.replace("{count}", String(rules.length))}</Badge>
            <Button type="button" onClick={onAddRule} data-testid="promotion-preview-add-rule">
              {messages.addRule}
            </Button>
          </div>
        </div>
        {rules.length === 0 ? <p className="mt-2 text-[11px] text-muted">{messages.noRules}</p> : null}
        <ul className="mt-2 space-y-1.5">
          {rules.map((rule: PreviewRule, index) => {
            const stats = previewTreeStats(rule.condition);
            const pattern = previewPattern(campaign.patternId);
            const selected = rule.id === selectedRuleId;
            return (
              <li key={rule.id} className={`rounded-lg border p-2 ${selected ? "border-primary bg-primary/5" : "border-border"}`}>
                <div className="grid gap-1.5 sm:grid-cols-[1fr_auto] sm:items-end">
                  <Field id={`rule-name-${rule.id}`} label={`${messages.ruleNameLabel} ${index + 1}`}>
                    <Input value={rule.names ? previewTextFor(rule.names, lang) : ""} placeholder={fa ? "نام قانون" : "Rule name"} onChange={(event) => onRenameRule(rule.id, event.target.value)} />
                  </Field>
                  <div className="flex flex-wrap items-center gap-1">
                    <Button type="button" tone={selected ? "primary" : "secondary"} className="px-2 text-[11px]" aria-pressed={selected} onClick={() => onSelectRule(rule.id)}>
                      {messages.selectRule}
                    </Button>
                    <Button type="button" tone="ghost" className="px-2 text-[11px]" onClick={() => onDuplicateRule(rule.id)}>
                      {messages.duplicateRule}
                    </Button>
                    <Button type="button" tone="ghost" className="px-2 text-[11px] text-danger" disabled={rules.length <= 1} onClick={() => onRemoveRule(rule.id)}>
                      {messages.removeRule}
                    </Button>
                  </div>
                </div>
                <p className="mt-1 text-[11px] text-muted">
                  {pattern ? previewTextFor(pattern.titles, lang) : fa ? "سفارشی" : "Custom"}
                  {" · "}
                  {fa ? `${stats.predicateCount} شرط` : `${stats.predicateCount} conditions`}
                  {" · "}
                  {fa ? `${rule.rewards.length} پاداش` : `${rule.rewards.length} rewards`}
                  {" · "}
                  {selected ? messages.activeRule : ""}
                </p>
              </li>
            );
          })}
        </ul>
        {sellerId ? <p className="mt-2 text-[11px] text-muted">{messages.ownerLabel}: {previewOptionLabel(PREVIEW_SELLERS.find((row) => row.id === sellerId)?.labels ?? {}, locale)}</p> : null}
      </Card>
    </section>
  );
}
