"use client";

import { useCallback, useEffect, useRef, useState } from "react";
import { Badge, Button, Card, Field, Input } from "../../../../design-system";
import {
  PREVIEW_PATTERNS,
  previewCampaignFromTemplate,
  previewCampaignRules,
  previewCloneCampaign,
  previewCloneCondition,
  previewCloneReward,
  previewDirection,
  previewEmptyLimits,
  previewLocaleLanguageId,
  previewNewGroup,
  previewNewReward,
  previewTextFor,
  previewRegistryCampaignName,
  previewRegistryNameValue,
  previewTreeIssues,
  type PreviewCampaign,
  type PreviewCampaignStatus,
  type PreviewCartFixture,
  type PreviewConditionNode,
  type PreviewFactField,
  type PreviewLocale,
  type PreviewReward,
  type PreviewRule,
} from "./preview-model.ts";
import { PREVIEW_CAMPAIGNS, previewCart, previewTemplateSeed } from "./preview-fixtures.ts";
import { previewMessages, previewStatusLabel, previewStatusTone, type PreviewMessages } from "./preview-i18n.ts";
import { PreviewCampaignList } from "./preview-campaign-list.tsx";
import { previewCampaignCurrencyLocked, previewCampaignCurrencyMismatch } from "./preview-currency-model.ts";
import { promotionPreviewMessagesFor } from "../../../../lib/i18n/promotion-preview-messages.ts";
import { PreviewBasic, type PreviewOwnerContext } from "./preview-basic.tsx";
import { PreviewRuleManagement } from "./preview-rule-management.tsx";
import { loadAdminOfferCurrencies, type AdminOfferCurrencyOption } from "../../offers/admin-offer-api";
import { PreviewTargetCustomers } from "./preview-target-customers.tsx";
import { PreviewRuleBuilder } from "./preview-rule-builder.tsx";
import { PreviewRewardEditor } from "./preview-reward-editor.tsx";
import { PreviewTierEditor } from "./preview-tier-editor.tsx";
import { PreviewBenefitStatus } from "./preview-benefit-status.tsx";
import { useRegistryLocale } from "../../../../lib/i18n/locale-context.tsx";
import { PreviewSimulator } from "./preview-simulator.tsx";
import { PreviewFunding } from "./preview-funding.tsx";
import { PreviewLimits } from "./preview-limits.tsx";
import { previewEditionOf, previewRuleSelectsItems } from "./preview-model-final-preview.ts";
import { PreviewTemplates } from "./preview-templates.tsx";
import { PreviewOfferDiscountsTab } from "./preview-offer-discounts-tab.tsx";
import { PreviewReadOnly } from "./preview-readonly.tsx";

type Tab = "basic" | "customers" | "rule-builder" | "rewards" | "funding" | "limits" | "simulator";
type Screen = "campaigns" | "templates" | "offer-discounts" | Tab;

const TABS: readonly Tab[] = ["basic", "customers", "rule-builder", "rewards", "funding", "limits", "simulator"];
const TAB_KEYS = {
  basic: "navBasic",
  customers: "navCustomers",
  "rule-builder": "navRuleBuilder",
  rewards: "navRewards",
  funding: "navFunding",
  limits: "navLimits",
  simulator: "navSimulator",
} as const satisfies Record<Tab, keyof PreviewMessages>;

function blankRule(id: string): PreviewRule {
  return { id, condition: previewNewGroup(`g-${id}`), rewards: [] };
}

function blankCampaign(id: string, nameFa: string, nameEn: string, patternId: string): PreviewCampaign {
  const rule = blankRule(`rule-${id}`);
  const row = previewCampaignFromTemplate(id, { "lang-fa": nameFa, "lang-en": nameEn }, patternId, {
    condition: rule.condition,
    rewards: rule.rewards,
    stacking: "stackable",
    priority: 100,
    exclusiveGroup: null,
    limits: previewEmptyLimits(),
    claimPolicy: "auto",
    couponCode: null,
  });
  return { ...row, currencyCode: "", validFrom: "", validTo: "", rules: [rule] };
}

export function PromotionDesignPreviewScreen({ownerContext = {kind:"marketplace-admin"}}: {ownerContext?:PreviewOwnerContext} = {}) {
  useEffect(()=>{const root=document.documentElement;const previous=root.style.scrollbarGutter;root.style.scrollbarGutter="stable";return()=>{root.style.scrollbarGutter=previous;};},[]);
  const [currencies,setCurrencies]=useState<AdminOfferCurrencyOption[]>([]);
  const [currencyStatus,setCurrencyStatus]=useState<"loading"|"ready"|"unavailable">("loading");
  const [currencyAttempt,setCurrencyAttempt]=useState(0);
  useEffect(()=>{let current=true;setCurrencyStatus("loading");void loadAdminOfferCurrencies().then(rows=>{if(current){setCurrencies(rows);setCurrencyStatus(rows.length?"ready":"unavailable");}}).catch(()=>{if(current){setCurrencies([]);setCurrencyStatus("unavailable");}});return()=>{current=false;};},[currencyAttempt]);
  // The active registry is the interface-language authority; the legacy fa/en dictionaries are fallback text only.
  const registry = useRegistryLocale();
  const locale: PreviewLocale = registry.locale.culture.toLowerCase().startsWith("fa") ? "fa" : "en";
  const [screen, setScreen] = useState<Screen>("campaigns");
  const [campaigns, setCampaigns] = useState<PreviewCampaign[]>(() => PREVIEW_CAMPAIGNS.map(previewCloneCampaign));
  const [draft, setDraft] = useState<PreviewCampaign | null>(null);
  const [mode, setMode] = useState<"edit" | "view">("edit");
  const [selectedRuleId, setSelectedRuleId] = useState<string | null>(null);
  const [description, setDescription] = useState("");
  const [notice, setNotice] = useState("");
  const [simCart, setSimCart] = useState<PreviewCartFixture>(() => previewCart("cart-basket"));
  const [simCoupon, setSimCoupon] = useState("");
  const [simUnknown, setSimUnknown] = useState<PreviewFactField[]>([]);
  const serial = useRef(1);
  const initial = useRef("");
  const fa = locale === "fa";
  const m = previewMessages(locale);
  const lang = previewLocaleLanguageId(locale);
  const edition = previewEditionOf(ownerContext.kind === "marketplace-admin" && draft?.ownerSellerId ? {kind:"marketplace-seller"} : ownerContext);

  const open = useCallback((row: PreviewCampaign, nextMode: "edit" | "view") => {
    const copy = previewCloneCampaign(row);
    if (ownerContext.kind !== "marketplace-admin") copy.ownerSellerId = ownerContext.kind === "marketplace-seller" ? ownerContext.sellerId : null;
    const rules = previewCampaignRules(copy);
    initial.current = JSON.stringify(copy);
    setDraft(copy);
    setSelectedRuleId(rules[0]?.id ?? null);
    setMode(nextMode);
    setScreen("basic");
    setDescription(copy.description ?? "");
    setNotice("");
    setSimCart(previewCart("cart-basket"));
    setSimCoupon("");
    setSimUnknown([]);
  }, [ownerContext]);

  const mutate = (fn: (current: PreviewCampaign) => PreviewCampaign) => {
    if (mode !== "edit") return;
    setDraft((current) => (current ? fn(current) : current));
  };
  const patch = (next: Partial<PreviewCampaign>) => mutate((current) => next.currencyCode !== undefined && next.currencyCode !== current.currencyCode && previewCampaignCurrencyLocked(current) ? current : ({ ...current, ...next }));

  const rules = draft ? previewCampaignRules(draft) : [];
  const activeRule = rules.find((rule) => rule.id === selectedRuleId) ?? rules[0];

  const applyRules = (nextRules: PreviewRule[]) =>
    mutate((current) => {
      const active = nextRules.find((rule) => rule.id === selectedRuleId) ?? nextRules[0];
      return {
        ...current,
        rules: nextRules,
        condition: active?.condition ?? current.condition,
        rewards: active?.rewards ?? current.rewards,
      };
    });

  const setActiveCondition = (condition: PreviewConditionNode) => {
    if (!activeRule || mode !== "edit" || screen !== "rule-builder") return;
    applyRules(rules.map((rule) => (rule.id === activeRule.id ? { ...rule, condition } : rule)));
  };
  const setActiveRewards = (rewards: PreviewReward[]) => {
    if (!activeRule) return;
    applyRules(rules.map((rule) => (rule.id === activeRule.id ? { ...rule, rewards } : rule)));
  };
  const renameRule = (id: string, value: string) => {
    if(mode !== "edit" || screen !== "rule-builder") return;
    applyRules(rules.map((rule) => (rule.id === id ? { ...rule, names: { ...(rule.names ?? {}), [lang]: value } } : rule)));
  };
  const canCreateRule = rules.every(rule => previewTreeIssues(rule.condition, ownerContext.kind === "single-store").length === 0);
  const addRule = () => {
    if (mode !== "edit" || screen !== "rule-builder" || !canCreateRule) return;
    const id = `rule-${serial.current++}`;
    applyRules([...rules, blankRule(id)]);
    setSelectedRuleId(id);
  };
  const duplicateRule = (id: string) => {
    if (mode !== "edit" || screen !== "rule-builder" || !canCreateRule) return;
    const source = rules.find((rule) => rule.id === id);
    if (!source) return;
    const nextId = `rule-${serial.current++}`;
    applyRules([
      ...rules,
      {
        id: nextId,
        names: source.names ? { ...source.names } : undefined,
        condition: previewCloneCondition(source.condition),
        rewards: source.rewards.map((reward, index) => ({ ...previewCloneReward(reward), id: `${nextId}-r${index + 1}` })),
      },
    ]);
    setSelectedRuleId(nextId);
  };
  const removeRule = (id: string) => {
    if (mode !== "edit" || screen !== "rule-builder" || rules.length <= 1 || rules.some(rule => rule.id === id && rule.rewards.length > 0)) return;
    const next = rules.filter((rule) => rule.id !== id);
    applyRules(next);
    setSelectedRuleId(next[0]?.id ?? null);
  };

  const edit = (id: string) => {
    const row = campaigns.find((item) => item.id === id);
    if (row?.status === "draft") open(row, "edit");
  };
  const view = (id: string) => {
    const row = campaigns.find((item) => item.id === id);
    if (row) open(row, "view");
  };
  const duplicate = (id: string) => {
    const row = campaigns.find((item) => item.id === id);
    if (!row) return;
    const copy = previewCloneCampaign(row);
    const sourceRules = previewCampaignRules(copy);
    const nextRules = sourceRules.map((rule, index) => {
      const ruleId = `rule-${serial.current++}`;
      return {
        id: ruleId,
        names: rule.names ? { ...rule.names } : undefined,
        condition: previewCloneCondition(rule.condition),
        rewards: rule.rewards.map((reward, rewardIndex) => ({ ...previewCloneReward(reward), id: `${ruleId}-r${rewardIndex + 1}` })),
      };
    });
    const next: PreviewCampaign = {
      ...copy,
      id: `campaign-copy-${serial.current++}`,
      version: 1,
      status: "draft",
      names: { ...copy.names, "lang-fa": `${previewTextFor(copy.names, "lang-fa")} (کپی)`, "lang-en": `${previewTextFor(copy.names, "lang-en")} (copy)` },
      rules: nextRules,
      condition: nextRules[0]?.condition ?? copy.condition,
      rewards: nextRules[0]?.rewards ?? copy.rewards,
      limits: { ...copy.limits, usedTotal: 0, usedByCustomer: 0, consumedMinor: 0 },
    };
    open(next, "edit");
    setNotice(fa ? "کپی مستقل با هویت تازه ساخته شد؛ مصرف صفر شد." : "Independent copy with a fresh identity; usage reset.");
  };
  const makeNew = () => {
    const row = blankCampaign(`campaign-new-${serial.current++}`, "", "", "custom");
    open(row, "edit");
  };
  const makeStandalone = () => {
    const row = blankCampaign(`campaign-standalone-${serial.current++}`, fa ? "قانون مستقل" : "Standalone rule", fa ? "قانون مستقل" : "Standalone rule", "custom");
    open(row, "edit");
    setNotice(fa ? "قانون مستقل بدون کمپین مادر؛ پیش‌نویس تازه." : "Standalone rule without a parent campaign; fresh draft.");
  };
  const back = () => {
    if (mode === "edit" && draft && (JSON.stringify(draft) !== initial.current || description !== (draft.description ?? "")) && !window.confirm(m.discardConfirm)) return;
    setDraft(null);
    setSelectedRuleId(null);
    setScreen("campaigns");
    setNotice("");
  };
  const validation = (): string[] => {
    if (!draft) return [m.basicValidationName];
    const errors: string[] = [];
    if (!registry.languages.filter(row=>row.active).some(row=>previewRegistryNameValue(draft.names,row).trim())) errors.push(m.basicValidationName);
    const from = Date.parse(draft.validFrom);
    const to = Date.parse(draft.validTo);
    if (!Number.isFinite(from) || !Number.isFinite(to) || from > to) errors.push(m.basicValidationDates);
    const currency = draft.currencyCode ?? "IRR";
    if (!currency || (currencyStatus === "ready" && !currencies.some(row=>row.code===currency))) errors.push(fa?"ارز معتبر انتخاب کنید.":"Select a valid currency.");
    if (previewCampaignCurrencyMismatch(draft)) errors.push(promotionPreviewMessagesFor(registry.locale.culture).basicCurrencyConflict);
    return errors;
  };
  const errors = draft && mode === "edit" ? validation() : [];
  const save = () => {
    if (!draft || mode !== "edit") return;
    setCampaigns((rows) => (rows.some((row) => row.id === draft.id) ? rows.map((row) => (row.id === draft.id ? previewCloneCampaign({ ...draft, description }) : row)) : [...rows, previewCloneCampaign({ ...draft, description })]));
    setDraft(null);
    setSelectedRuleId(null);
    setScreen("campaigns");
    setNotice(m.savedPreview);
  };
  const template = (id: string) => {
    const row = previewTemplateSeed(id, `campaign-template-${serial.current++}`);
    if (!row) return null;
    open(row, "edit");
    return m.templateApplied.replace("{name}", previewTextFor(row.names, lang)).replace("{pattern}", id);
  };
  const newOffer = (offerId: string) => {
    const ruleId = `rule-${serial.current++}`;
    const condition: PreviewConditionNode = {
      kind: "group",
      id: `g-${ruleId}`,
      operator: "all",
      children: [{ kind: "predicate", id: `p-${ruleId}`, field: "offerId", operator: "in", value: { kind: "set", values: [offerId] } }],
    };
    const reward = { ...previewNewReward("line-percentage", `${ruleId}-r1`), target: { kind: "offer", ids: [offerId] } } as PreviewReward;
    const row = previewCampaignFromTemplate(
      `campaign-offer-${serial.current++}`,
      { "lang-fa": "تخفیف پیشنهاد", "lang-en": "Offer promotion" },
      "P01",
      { condition, rewards: [reward], stacking: "stackable", priority: 100, exclusiveGroup: null, limits: previewEmptyLimits(), claimPolicy: "auto", couponCode: null },
    );
    open({ ...row, rules: [{ id: ruleId, condition, rewards: [reward] }] }, "edit");
  };
  const lifecycle = (id: string, status: PreviewCampaignStatus) => {
    setCampaigns((rows) => rows.map((row) => (row.id === id ? { ...row, status } : row)));
    setNotice(m.lifecyclePreviewNote);
  };
  const removeCampaign = (id: string) => {
    setCampaigns((rows) => rows.filter((row) => row.id !== id));
    setNotice(fa ? "پیش‌نویس از حافظهٔ پیش‌نمایش حذف شد." : "Draft removed from preview memory.");
  };

  const workspace = draft !== null;
  const ruleCampaign: PreviewCampaign | null = draft && activeRule ? { ...draft, rewards: activeRule.rewards, condition: activeRule.condition } : draft;

  return (
    <div dir={registry.locale.direction} lang={registry.locale.culture} className="min-w-0 space-y-3" data-testid="promotion-design-preview">
      <header className="flex flex-wrap items-center justify-between gap-2">
        <h1 className="text-lg font-semibold">{m.pageTitle}</h1>
      </header>
      <p role="note" className="rounded-ds border border-border bg-secondary/50 px-3 py-2 text-xs text-muted" data-testid="promotion-preview-banner">
        {fa ? "پیش‌نمایش طراحی با داده نمونه؛ هیچ تغییری در فروشگاه ذخیره نمی‌شود." : "Design preview with sample data; no store changes are saved."}
      </p>
      {notice ? (
        <p role="status" className="text-sm text-foreground" data-testid="promotion-preview-notice">
          {notice}
        </p>
      ) : null}

      {!workspace && screen === "campaigns" ? (
        <>
          <PreviewCampaignList
            campaigns={campaigns}
            locale={locale}
            messages={m}
            onView={view}
            onEdit={edit}
            onDuplicate={duplicate}
            onNew={makeNew}
            onStandalone={makeStandalone}
            onTemplates={() => setScreen("templates")}
            onLifecycle={lifecycle}
            onDelete={removeCampaign}
          />
          <div className="flex flex-wrap gap-2">
            <Button type="button" tone="ghost" onClick={() => setScreen("offer-discounts")}>{m.navOfferDiscounts}</Button>
            <Button type="button" tone="ghost" onClick={() => { setCampaigns(PREVIEW_CAMPAIGNS.map(previewCloneCampaign)); setNotice(m.resetDone); }}>{m.resetPreview}</Button>
          </div>
        </>
      ) : null}

      {!workspace && screen === "templates" ? (
        <>
          <Button type="button" tone="ghost" onClick={back}>{fa ? "بازگشت" : "Back"}</Button>
          <PreviewTemplates patterns={PREVIEW_PATTERNS} locale={locale} messages={m} onApply={template} />
        </>
      ) : null}

      {!workspace && screen === "offer-discounts" ? (
        <>
          <Button type="button" tone="ghost" onClick={back}>{fa ? "بازگشت" : "Back"}</Button>
          <PreviewOfferDiscountsTab campaigns={campaigns} locale={locale} messages={m} offerId="offer-1" onNewDiscount={newOffer} onView={view} />
        </>
      ) : null}

      {draft ? (
        <section className="min-w-0 space-y-3" data-testid="promotion-preview-workspace">
          <div className="flex flex-wrap items-center justify-between gap-2 border-b border-border pb-2">
            <div className="flex flex-wrap items-center gap-2">
              <h2 className="text-base font-semibold">{previewRegistryCampaignName(draft.names, registry.locale, registry.languages) || (fa ? "کمپین جدید" : "New campaign")}</h2>
              <Badge tone={previewStatusTone(draft.status)}>{previewStatusLabel(draft.status, locale)}</Badge>
              {mode === "view" ? <Badge tone="neutral">{m.readOnlyBadge}</Badge> : null}
            </div>
            <div className="flex flex-wrap gap-2">
              <Button type="button" tone="secondary" onClick={back}>{fa ? "بازگشت" : "Back"}</Button>
              {mode === "edit" ? (
                <>
                  <Button type="button" onClick={save} data-testid="promotion-preview-save-draft">{fa ? "ذخیره در پیش‌نمایش" : "Save preview draft"}</Button>
                  <Button type="button" tone="secondary" onClick={() => { if(errors.length){setScreen("basic");setNotice(errors.join(" • "));}else setNotice(m.reviewGate); }} data-testid="promotion-preview-review">{m.reviewPublish}</Button>
                </>
              ) : null}
            </div>
          </div>

          {mode === "view" ? <PreviewReadOnly campaign={draft} locale={locale} messages={m} /> : null}

          {mode === "edit" ? (
            <>
              <div role="tablist" className="flex max-w-full flex-wrap gap-1" aria-label={m.screenNavLabel}>
                {TABS.map((id) => (
                  <Button key={id} type="button" role="tab" aria-selected={screen === id} tone={screen === id ? "primary" : "ghost"} className="px-2 text-xs" onClick={() => setScreen(id)} data-testid={"promotion-preview-nav-" + id}>
                    {m[TAB_KEYS[id]]}
                  </Button>
                ))}
              </div>

              {screen === "basic" ? (
                <PreviewBasic
                  campaign={draft}
                  description={description}
                  locale={locale}
                  messages={m}
                  errors={errors}
                  onPatch={patch}
                  onDescriptionChange={setDescription}
                  ownerContext={ownerContext}
                  currencies={currencies}
                  currencyStatus={currencyStatus}
                  onRetryCurrencies={()=>setCurrencyAttempt(value=>value+1)}
                />
              ) : null}

              {screen === "customers" ? (
                <PreviewTargetCustomers
                  campaign={draft}
                  locale={locale}
                  messages={m}
                  onChange={(targetCustomers) => patch({ targetCustomers })}
                />
              ) : null}



              {screen === "rule-builder" ? (
                <>
                  {draft.claimPolicy==="code"?<Card className="!p-3"><Field id="preview-coupon" label={m.couponBinding} hint={m.couponNormalized}><Input value={draft.couponCode??""} dir="ltr" placeholder={m.couponBindingPlaceholder} onChange={event=>patch({couponCode:event.target.value.trim().toUpperCase()||null})}/></Field></Card>:null}
                  <PreviewRuleManagement singleStore={ownerContext.kind === "single-store"} campaign={draft} selectedRuleId={activeRule?.id??null} locale={locale} messages={m} onSelectRule={setSelectedRuleId} onAddRule={addRule} onRemoveRule={removeRule} onDuplicateRule={duplicateRule} onRenameRule={renameRule}>
                    {activeRule ? <PreviewRuleBuilder key={activeRule.id} campaign={{ ...draft, condition: activeRule.condition }} locale={locale} messages={m} ownerContext={ownerContext} onChange={setActiveCondition} /> : null}
                  </PreviewRuleManagement>
                </>
              ) : null}
              {["rewards","funding","limits"].includes(screen) ? (
                <PreviewRuleManagement singleStore={ownerContext.kind === "single-store"} campaign={draft} selectedRuleId={activeRule?.id??null} locale={locale} messages={m} onSelectRule={setSelectedRuleId}/>
              ) : null}

              {screen === "rewards" && activeRule ? (
                <>
                  <PreviewBenefitStatus ruleId={activeRule.id} rewards={activeRule.rewards} />
                  <PreviewRewardEditor rewards={activeRule.rewards} locale={locale} messages={m}
                    currency={draft.currencyCode ?? "IRR"} edition={edition}
                    matchedAvailable={previewRuleSelectsItems(activeRule.condition)} onChange={setActiveRewards} />
                  {ruleCampaign ? <PreviewTierEditor campaign={ruleCampaign} cart={simCart} locale={locale} messages={m} onChange={setActiveRewards} /> : null}
                </>
              ) : null}

              {screen === "funding" ? (
                <PreviewFunding campaign={draft} edition={edition} currency={draft.currencyCode ?? "IRR"} onPatch={patch} />
              ) : null}

              {screen === "limits" ? (
                <PreviewLimits campaign={draft} currency={draft.currencyCode ?? "IRR"} locale={locale} messages={m}
                  onLimits={(finalLimits) => patch({ finalLimits })} onClaim={patch} />
              ) : null}

              {screen === "simulator" ? (
                <PreviewSimulator
                  currency={draft.currencyCode ?? "IRR"}
                  edition={edition}
                  comboEnabled={draft.combinableWithCampaigns === true}
                  onComboChange={(enabled) => patch({ combinableWithCampaigns: enabled })}
                />
              ) : null}
            </>
          ) : null}
        </section>
      ) : null}
    </div>
  );
}

