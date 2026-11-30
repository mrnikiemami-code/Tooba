"use client";

/**
 * TOOBA-PROMOTION-P0 — پوستهٔ پیش‌نمایش «مدیریت کمپین تخفیف».
 *
 * مرز پیش‌نمایش (Hard boundary):
 * - تنها منبع داده، fixture درون‌حافظه است؛ هیچ API client، هیچ POST/PUT/PATCH/DELETE،
 *   هیچ localStorage/sessionStorage/cookie و هیچ تغییر مسیر/کامپوننت تولیدی در این مسیر نیست.
 * - state فقط draft محلی است؛ پیام «اعمال در پیش‌نمایش» صریحاً می‌گوید چیزی ذخیره نشده است.
 * - زبان رابط (fa/en) مستقل از زبان محتواست؛ جهت از ردیف رجیستری زبان DB می‌آید.
 * - هشت صفحه از همین پوسته در دسترس‌اند: کمپین‌ها، سازندهٔ قاعده، پاداش‌ها، پله‌ها، شبیه‌ساز،
 *   تأمین و سقف‌ها، ۳۵ الگو و زبانهٔ تخفیف پیشنهاد.
 */

import { useCallback, useMemo, useRef, useState } from "react";
import { Badge, Button, Select } from "../../../../design-system";
import {
  PREVIEW_PATTERNS,
  previewCampaignFromTemplate,
  previewDirection,
  previewCloneCampaign,
  previewEmptyLimits,
  previewLocaleLanguageId,
  previewNewReward,
  previewTextFor,
  type PreviewCampaign,
  type PreviewCampaignStatus,
  type PreviewConditionNode,
  type PreviewLimits,
  type PreviewLocale,
  type PreviewReward,
} from "./preview-model.ts";
import { PREVIEW_CAMPAIGNS, previewCart, previewTemplateSeed } from "./preview-fixtures.ts";
import { previewMessages, previewStatusLabel, type PreviewMessages } from "./preview-i18n.ts";
import { PreviewCampaignList } from "./preview-campaign-list.tsx";
import { PreviewRuleBuilder } from "./preview-rule-builder.tsx";
import { PreviewRewardEditor } from "./preview-reward-editor.tsx";
import { PreviewTierEditor } from "./preview-tier-editor.tsx";
import { PreviewSimulator } from "./preview-simulator.tsx";
import { PreviewFunding } from "./preview-funding.tsx";
import { PreviewTemplates } from "./preview-templates.tsx";
import { PreviewOfferDiscountsTab } from "./preview-offer-discounts-tab.tsx";

type PreviewScreenId =
  | "campaigns"
  | "rule-builder"
  | "rewards"
  | "tiers"
  | "simulator"
  | "funding"
  | "templates"
  | "offer-discounts";

const SCREEN_KEYS = {
  campaigns: "navCampaigns",
  "rule-builder": "navRuleBuilder",
  rewards: "navRewards",
  tiers: "navTiers",
  simulator: "navSimulator",
  funding: "navFunding",
  templates: "navTemplates",
  "offer-discounts": "navOfferDiscounts",
} as const satisfies Record<PreviewScreenId, keyof PreviewMessages>;

const SCREENS: readonly PreviewScreenId[] = [
  "campaigns",
  "rule-builder",
  "rewards",
  "tiers",
  "simulator",
  "funding",
  "templates",
  "offer-discounts",
];

export function PromotionDesignPreviewScreen() {
  const [locale, setLocale] = useState<PreviewLocale>("fa");
  const [screen, setScreen] = useState<PreviewScreenId>("campaigns");
  const [campaigns, setCampaigns] = useState<PreviewCampaign[]>(() => PREVIEW_CAMPAIGNS.map(previewCloneCampaign));
  const [selectedId, setSelectedId] = useState<string>(PREVIEW_CAMPAIGNS[0]!.id);
  const [cartId, setCartId] = useState<string>("cart-basket");
  const [couponCode, setCouponCode] = useState<string>("");
  const [notice, setNotice] = useState<string | undefined>(undefined);
  const seedCounter = useRef(1);

  const messages = useMemo(() => previewMessages(locale), [locale]);
  const direction = previewDirection(locale);
  const contentLanguageId = previewLocaleLanguageId(locale);
  const selected = campaigns.find((campaign) => campaign.id === selectedId) ?? campaigns[0];

  const replaceCampaign = useCallback((next: PreviewCampaign) => {
    setCampaigns((current) => current.map((campaign) => (campaign.id === next.id ? next : campaign)));
  }, []);

  const patchSelected = useCallback(
    (patch: Partial<PreviewCampaign>) => {
      if (!selected) return;
      replaceCampaign({ ...selected, ...patch });
    },
    [replaceCampaign, selected],
  );

  const onChangeCondition = useCallback(
    (condition: PreviewConditionNode) => patchSelected({ condition }),
    [patchSelected],
  );
  const onChangeRewards = useCallback(
    (rewards: PreviewReward[]) => patchSelected({ rewards }),
    [patchSelected],
  );
  const onChangeLimits = useCallback(
    (limits: PreviewLimits) => patchSelected({ limits }),
    [patchSelected],
  );

  const onChangeStatus = useCallback(
    (campaignId: string, status: PreviewCampaignStatus) => {
      setCampaigns((current) =>
        current.map((campaign) => (campaign.id === campaignId ? { ...campaign, status } : campaign)),
      );
      setNotice(messages.appliedToPreview);
    },
    [messages.appliedToPreview],
  );

  const resetAll = useCallback(() => {
    setCampaigns(PREVIEW_CAMPAIGNS.map(previewCloneCampaign));
    setSelectedId(PREVIEW_CAMPAIGNS[0]!.id);
    setNotice(messages.resetDone);
  }, [messages.resetDone]);

  /** ساخت پیش‌نویس از الگو؛ شناسه قطعی و نام الگو از فهرست ۳۵گانه. */
  const applyTemplate = useCallback(
    (patternId: string): string | null => {
      const id = `campaign-seed-${seedCounter.current}`;
      const seeded = previewTemplateSeed(patternId, id);
      if (!seeded) return null;
      seedCounter.current += 1;
      setCampaigns((current) => [...current, seeded]);
      setSelectedId(id);
      setScreen("rule-builder");
      const note = messages.templateApplied
        .replace("{name}", previewTextFor(seeded.names, contentLanguageId))
        .replace("{pattern}", patternId);
      setNotice(note);
      return note;
    },
    [contentLanguageId, messages.templateApplied],
  );

  /** پیش‌نویس تخفیف برای همان پیشنهاد؛ فقط در حافظه و با شرط هدفِ خودِ پیشنهاد. */
  const newOfferDiscount = useCallback(
    (offerId: string) => {
      const id = `campaign-offer-draft-${seedCounter.current}`;
      seedCounter.current += 1;
      const reward = previewNewReward("line-percentage", "r-1");
      const targeted: PreviewReward = {
        ...reward,
        target: { kind: "offer", ids: [offerId] },
      } as PreviewReward;
      const draft = previewCampaignFromTemplate(
        id,
        {
          "lang-fa": `${messages.offerNewDiscount} — ${offerId}`,
          "lang-en": `${messages.offerNewDiscount} — ${offerId}`,
        },
        "P0-01",
        {
          condition: {
            kind: "group",
            id: "g-1",
            operator: "all",
            children: [
              { kind: "predicate", id: "p-1", field: "offerId", operator: "in", value: { kind: "set", values: [offerId] } },
            ],
          },
          rewards: [targeted],
          stacking: "stackable",
          priority: 100,
          exclusiveGroup: null,
          limits: previewEmptyLimits(),
          claimPolicy: "auto",
          couponCode: null,
        },
      );
      setCampaigns((current) => [...current, draft]);
      setSelectedId(id);
      setScreen("rule-builder");
      setNotice(messages.appliedToPreview);
    },
    [messages.appliedToPreview, messages.offerNewDiscount],
  );

  const needsCampaign: PreviewScreenId[] = ["rule-builder", "rewards", "tiers", "funding"];

  return (
    <div dir={direction} lang={locale} className="space-y-4" data-testid="promotion-design-preview">
      <header className="space-y-2">
        <div className="flex flex-wrap items-center justify-between gap-2">
          <div className="flex flex-wrap items-center gap-2">
            <h1 className="text-xl font-black text-foreground">{messages.pageTitle}</h1>
            <Badge tone="info">{messages.previewBadge}</Badge>
            <Badge tone="neutral">{messages.sampleBadge}</Badge>
          </div>
          <div className="flex items-center gap-2" data-testid="promotion-preview-interface-language">
            <span className="text-[11px] font-bold text-muted">{messages.interfaceLanguage}</span>
            <div role="group" aria-label={messages.interfaceLanguage} className="inline-flex overflow-hidden rounded-lg border border-border">
              {(["fa", "en"] as PreviewLocale[]).map((option) => (
                <Button
                  key={option}
                  type="button"
                  tone={locale === option ? "primary" : "ghost"}
                  aria-pressed={locale === option}
                  className="rounded-none px-3 text-xs"
                  data-testid={`promotion-preview-iface-${option}`}
                  onClick={() => setLocale(option)}
                >
                  {option === "fa" ? "فارسی" : "EN"}
                </Button>
              ))}
            </div>
          </div>
        </div>

        <p role="note" className="rounded-xl border border-amber-200 bg-amber-50 px-3 py-2 text-xs font-semibold text-amber-800" data-testid="promotion-preview-banner">
          {messages.previewBanner}
        </p>
        <p className="text-[11px] text-muted" data-testid="promotion-preview-boundary">
          {messages.boundaryNote}
        </p>

        <div className="flex flex-col gap-2 rounded-xl border border-border bg-surface px-3 py-2 sm:flex-row sm:items-end sm:justify-between">
          <label className="w-full text-xs sm:max-w-sm">
            <span className="block font-bold text-foreground">{messages.workingCampaign}</span>
            <Select
              className="mt-1"
              value={selected?.id ?? ""}
              aria-label={messages.workingCampaign}
              data-testid="promotion-preview-campaign-picker"
              onChange={(event) => {
                setSelectedId(event.target.value);
                setNotice(undefined);
              }}
            >
              {campaigns.map((campaign) => (
                <option key={campaign.id} value={campaign.id}>
                  {previewTextFor(campaign.names, contentLanguageId) || campaign.id} · {campaign.patternId} ·{" "}
                  {previewStatusLabel(campaign.status, locale)}
                </option>
              ))}
            </Select>
          </label>
          <div className="flex flex-wrap items-center justify-between gap-2 pb-1 text-[11px] text-muted sm:justify-end">
            <span className="whitespace-nowrap">{messages.contentLanguage}: {locale === "fa" ? "فارسی" : "English"}</span>
            <Button type="button" tone="ghost" className="px-2 text-[11px]" onClick={resetAll} data-testid="promotion-preview-reset-all">
              {messages.resetPreview}
            </Button>
          </div>
        </div>
      </header>

      {notice ? (
        <p role="status" className="rounded-xl border border-emerald-200 bg-emerald-50 px-3 py-2 text-xs font-semibold text-emerald-800" data-testid="promotion-preview-notice">
          {notice}
        </p>
      ) : null}

      <nav aria-label={messages.screenNavLabel}>
        <div role="tablist" aria-label={messages.screenNavLabel} className="grid grid-cols-2 gap-1 sm:grid-cols-4">
          {SCREENS.map((id) => (
            <Button
              key={id}
              type="button"
              role="tab"
              aria-selected={screen === id}
              tone={screen === id ? "primary" : "secondary"}
              className="justify-center px-1.5 text-center text-[11px] leading-tight sm:text-xs"
              data-testid={`promotion-preview-nav-${id}`}
              onClick={() => setScreen(id)}
            >
              {messages[SCREEN_KEYS[id]]}
            </Button>
          ))}
        </div>
      </nav>

      <div role="tabpanel" aria-label={messages[SCREEN_KEYS[screen]]}>
        {screen === "campaigns" ? (
          <PreviewCampaignList
            campaigns={campaigns}
            locale={locale}
            messages={messages}
            selectedId={selected?.id ?? ""}
            onSelect={(campaignId) => {
              setSelectedId(campaignId);
              setScreen("rule-builder");
            }}
            onOpen={(campaignId, target) => {
              setSelectedId(campaignId);
              setScreen(target);
            }}
            onChangeStatus={onChangeStatus}
          />
        ) : null}

        {screen === "simulator" ? (
          <PreviewSimulator
            campaigns={campaigns}
            locale={locale}
            messages={messages}
            cartId={cartId}
            couponCode={couponCode}
            onCartChange={setCartId}
            onCouponChange={setCouponCode}
          />
        ) : null}

        {screen === "templates" ? (
          <PreviewTemplates patterns={PREVIEW_PATTERNS} locale={locale} messages={messages} onApply={applyTemplate} />
        ) : null}

        {screen === "offer-discounts" ? (
          <PreviewOfferDiscountsTab
            campaigns={campaigns}
            locale={locale}
            messages={messages}
            offerId="offer-1"
            onNewDiscount={newOfferDiscount}
          />
        ) : null}

        {needsCampaign.includes(screen) && !selected ? (
          <p className="rounded-xl border border-border bg-surface p-4 text-sm text-muted">{messages.noCampaignSelected}</p>
        ) : null}

        {screen === "rule-builder" && selected ? (
          <PreviewRuleBuilder campaign={selected} locale={locale} messages={messages} onChange={onChangeCondition} />
        ) : null}

        {screen === "rewards" && selected ? (
          <PreviewRewardEditor campaign={selected} locale={locale} messages={messages} onChange={onChangeRewards} />
        ) : null}

        {screen === "tiers" && selected ? (
          <PreviewTierEditor
            campaign={selected}
            cart={previewCart(cartId)}
            locale={locale}
            messages={messages}
            onChange={onChangeRewards}
          />
        ) : null}

        {screen === "funding" && selected ? (
          <PreviewFunding
            campaign={selected}
            locale={locale}
            messages={messages}
            onChangeLimits={onChangeLimits}
            onChangeStacking={(patch) => patchSelected(patch)}
            onChangeRewards={onChangeRewards}
          />
        ) : null}
      </div>

      <footer className="flex flex-wrap items-center justify-between gap-2 border-t border-border pt-2 text-[11px] text-muted">
        <span>{messages.nothingSaved}</span>
        <span>{messages.inMemoryBadge}</span>
      </footer>
    </div>
  );
}
