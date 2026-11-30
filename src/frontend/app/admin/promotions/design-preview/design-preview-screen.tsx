"use client";

import { useCallback, useRef, useState } from "react";
import { Badge, Button, Field, Input } from "../../../../design-system";
import { PREVIEW_PATTERNS, previewCampaignFromTemplate, previewDirection, previewCloneCampaign, previewEmptyLimits, previewLocaleLanguageId, previewNewGroup, previewNewReward, previewTextFor, type PreviewCampaign, type PreviewLocale, type PreviewReward } from "./preview-model.ts";
import { PREVIEW_CAMPAIGNS, previewCart, previewTemplateSeed } from "./preview-fixtures.ts";
import { previewMessages, previewStatusLabel, formatPreviewDateRange, type PreviewMessages } from "./preview-i18n.ts";
import { PreviewCampaignList } from "./preview-campaign-list.tsx";
import { PreviewRuleBuilder } from "./preview-rule-builder.tsx";
import { PreviewRewardEditor } from "./preview-reward-editor.tsx";
import { PreviewTierEditor } from "./preview-tier-editor.tsx";
import { PreviewSimulator } from "./preview-simulator.tsx";
import { PreviewFunding } from "./preview-funding.tsx";
import { PreviewTemplates } from "./preview-templates.tsx";
import { PreviewOfferDiscountsTab } from "./preview-offer-discounts-tab.tsx";
import { PreviewScope } from "./preview-scope.tsx";

type Screen = "campaigns" | "basic" | "scope" | "rule-builder" | "rewards" | "funding" | "limits" | "simulator" | "templates" | "offer-discounts";
const tabs = ["basic","scope","rule-builder","rewards","funding","limits","simulator"] as const;
const keys = { scope:"navScope", "rule-builder":"navRuleBuilder", rewards:"navRewards", funding:"navFunding", limits:"navLimits", simulator:"navSimulator" } as const satisfies Record<Exclude<typeof tabs[number],"basic">,keyof PreviewMessages>;

export function PromotionDesignPreviewScreen() {
  const [locale,setLocale] = useState<PreviewLocale>("fa");
  const [screen,setScreen] = useState<Screen>("campaigns");
  const [campaigns,setCampaigns] = useState<PreviewCampaign[]>(()=>PREVIEW_CAMPAIGNS.map(previewCloneCampaign));
  const [draft,setDraft] = useState<PreviewCampaign|null>(null);
  const [mode,setMode] = useState<"edit"|"view">("edit");
  const [cartId,setCartId] = useState("cart-basket");
  const [couponCode,setCouponCode] = useState("");
  const [notice,setNotice] = useState("");
  const serial = useRef(1);
  const initial = useRef("");
  const fa = locale==="fa";
  const m=previewMessages(locale);
  const lang=previewLocaleLanguageId(locale);
  const open = useCallback((row:PreviewCampaign, nextMode:"edit"|"view")=>{
    const copy=previewCloneCampaign(row);
    initial.current=JSON.stringify(copy);
    setDraft(copy);setMode(nextMode);setScreen("basic");setNotice("");setCartId("cart-basket");setCouponCode("");
  },[]);
  const patch=(p:Partial<PreviewCampaign>)=>{if(mode==="edit")setDraft(current=>current?{...current,...p}:current);};
  const edit = (id:string)=>{const row=campaigns.find(x=>x.id===id);if(row?.status==="draft")open(row,"edit");};
  const view = (id:string)=>{const row=campaigns.find(x=>x.id===id);if(row)open(row,"view");};
  const duplicate = (id:string)=>{const row=campaigns.find(x=>x.id===id);if(!row)return;const copy=previewCloneCampaign(row);open({...copy,id:"campaign-copy-"+serial.current++,version:1,status:"draft",limits:{...copy.limits,usedTotal:0,usedByCustomer:0,consumedMinor:0}},"edit");};
  const makeNew = ()=>{
    const row=previewCampaignFromTemplate("campaign-new-"+serial.current++,{"lang-fa":"","lang-en":""},"custom",{condition:previewNewGroup("g-1"),rewards:[],stacking:"stackable",priority:100,exclusiveGroup:null,limits:previewEmptyLimits(),claimPolicy:"auto",couponCode:null});
    open({...row,validFrom:"",validTo:""},"edit");
  };
  const back=()=>{
    if(mode==="edit"&&draft&&JSON.stringify(draft)!==initial.current&&!window.confirm(fa?"تغییرات پیش‌نمایش کنار گذاشته شود؟":"Discard preview changes?"))return;
    setDraft(null);setScreen("campaigns");setNotice("");
  };
  const save=()=>{
    if(!draft||mode!=="edit"||!previewTextFor(draft.names,lang).trim())return;
    setCampaigns(rows=>rows.some(x=>x.id===draft.id)?rows.map(x=>x.id===draft.id?previewCloneCampaign(draft):x):[...rows,previewCloneCampaign(draft)]);
    setDraft(null);setScreen("campaigns");setNotice(fa?"پیش‌نویس فقط در حافظه پیش‌نمایش ثبت شد.":"Draft saved in preview memory only.");
  };
  const template=(id:string)=>{
    const row=previewTemplateSeed(id,"campaign-template-"+serial.current++);
    if(!row)return null;
    open(row,"edit");return fa?"الگو در پیش‌نویس باز شد.":"Template opened in draft.";
  };
  const newOffer=(id:string)=>{
    const row=previewCampaignFromTemplate("campaign-offer-"+serial.current++,{"lang-fa":"تخفیف پیشنهاد","lang-en":"Offer promotion"},"P01",{condition:{kind:"group",id:"g-1",operator:"all",children:[{kind:"predicate",id:"p-1",field:"offerId",operator:"in",value:{kind:"set",values:[id]}}]},rewards:[{...previewNewReward("line-percentage","r-1"),target:{kind:"offer",ids:[id]}} as PreviewReward],stacking:"stackable",priority:100,exclusiveGroup:null,limits:previewEmptyLimits(),claimPolicy:"auto",couponCode:null});
    open(row,"edit");
  };
  const workspace=draft!==null;
  const tabLabel=(id:typeof tabs[number])=>id==="basic"?(fa?"اطلاعات پایه":"General"):m[keys[id]];
  return <div dir={previewDirection(locale)} lang={locale} className="min-w-0 space-y-3" data-testid="promotion-design-preview">
    <header className="flex flex-wrap items-center justify-between gap-2">
      <h1 className="text-lg font-semibold">{m.pageTitle}</h1>
      <div className="flex gap-1" data-testid="promotion-preview-interface-language">
        {(["fa","en"] as const).map(option=><Button key={option} type="button" tone={locale===option?"primary":"ghost"} aria-pressed={locale===option} onClick={()=>setLocale(option)} data-testid={"promotion-preview-iface-"+option}>{option==="fa"?"فارسی":"EN"}</Button>)}
      </div>
    </header>
    <p role="note" className="rounded-ds border border-border bg-secondary/50 px-3 py-2 text-xs text-muted" data-testid="promotion-preview-banner">{fa?"پیش‌نمایش طراحی با داده نمونه؛ هیچ تغییری در فروشگاه ذخیره نمی‌شود.":"Design preview with sample data; no store changes are saved."}</p>
    {notice?<p role="status" className="text-sm text-foreground" data-testid="promotion-preview-notice">{notice}</p>:null}
    {!workspace&&screen==="campaigns"? <>
      <PreviewCampaignList campaigns={campaigns} locale={locale} messages={m} onView={view} onEdit={edit} onDuplicate={duplicate} onNew={makeNew} onTemplates={()=>setScreen("templates")}/>
      <div className="flex flex-wrap gap-2"><Button type="button" tone="ghost" onClick={()=>setScreen("offer-discounts")}>{m.navOfferDiscounts}</Button><Button type="button" tone="ghost" onClick={()=>{setCampaigns(PREVIEW_CAMPAIGNS.map(previewCloneCampaign));setNotice(m.resetDone);}}>{m.resetPreview}</Button></div>
    </>:null}
    {!workspace&&screen==="templates"?<><Button type="button" tone="ghost" onClick={back}>{fa?"بازگشت":"Back"}</Button><PreviewTemplates patterns={PREVIEW_PATTERNS} locale={locale} messages={m} onApply={template}/></>:null}
    {!workspace&&screen==="offer-discounts"?<><Button type="button" tone="ghost" onClick={back}>{fa?"بازگشت":"Back"}</Button><PreviewOfferDiscountsTab campaigns={campaigns} locale={locale} messages={m} offerId="offer-1" onNewDiscount={newOffer}/></>:null}
    {draft?<section className="min-w-0 space-y-3" data-testid="promotion-preview-workspace">
      <div className="flex flex-wrap items-center justify-between gap-2 border-b border-border pb-2">
        <div className="flex flex-wrap items-center gap-2"><h2 className="text-base font-semibold">{previewTextFor(draft.names,lang)|| (fa?"کمپین جدید":"New campaign")}</h2><Badge tone="neutral">{previewStatusLabel(draft.status,locale)}</Badge></div>
        <div className="flex flex-wrap gap-2"><Button type="button" tone="secondary" onClick={back}>{fa?"بازگشت":"Back"}</Button>{mode==="edit"?<Button type="button" disabled={!previewTextFor(draft.names,lang).trim()} onClick={save} data-testid="promotion-preview-save-draft">{fa?"ذخیره در پیش‌نمایش":"Save preview draft"}</Button>:null}</div>
      </div>
      {mode==="view"?<div className="grid gap-3 rounded-ds border border-border p-3 sm:grid-cols-2" data-testid="promotion-preview-readonly">
        <div><span className="text-xs text-muted">{fa?"نام":"Name"}</span><p>{previewTextFor(draft.names,lang)}</p></div>
        <div><span className="text-xs text-muted">{m.validity}</span><p>{draft.validFrom&&draft.validTo?formatPreviewDateRange(draft.validFrom,draft.validTo,locale):"—"}</p></div>
        <div><span className="text-xs text-muted">{m.status}</span><p>{previewStatusLabel(draft.status,locale)}</p></div>
        <div><span className="text-xs text-muted">{fa?"تعداد پاداش‌ها":"Rewards"}</span><p>{draft.rewards.length}</p></div>
        <p className="text-xs text-muted sm:col-span-2">{fa?"حالت مشاهده؛ تغییرات مجاز نیست. جزئیات کامل مشاهده در اصلاح بعدی تکمیل می‌شود.":"Read-only; full view details are pending."}</p>
      </div>:<>
        <div role="tablist" className="flex max-w-full flex-wrap gap-1" aria-label={m.screenNavLabel}>{tabs.map(id=><Button key={id} type="button" role="tab" aria-selected={screen===id} tone={screen===id?"primary":"ghost"} className="px-2 text-xs" onClick={()=>setScreen(id)} data-testid={"promotion-preview-nav-"+id}>{tabLabel(id)}</Button>)}</div>
        {screen==="basic"?<div className="grid gap-3 rounded-ds border border-border p-3 sm:grid-cols-2">
          <Field id="preview-name" label={fa?"نام کمپین":"Campaign name"}><Input value={draft.names[lang]??""} onChange={e=>patch({names:{...draft.names,[lang]:e.target.value}})}/></Field>
          <div><p className="text-xs text-muted">{fa?"اعتبار":"Validity"}</p><p className="mt-2 text-sm">{draft.validFrom&&draft.validTo?formatPreviewDateRange(draft.validFrom,draft.validTo,locale):"—"}</p></div>
          <p className="text-xs text-muted sm:col-span-2">{fa?"فیلدهای مالک، ارز، زمان‌بندی و چند قانون در مرحله تکمیل فرم اضافه می‌شوند.":"Owner, currency, schedule and multiple rules remain pending."}</p>
        </div>:null}
        {screen==="scope"?<PreviewScope campaign={draft} locale={locale} messages={m} onChange={scope=>patch({scope})}/>:null}
        {screen==="rule-builder"?<PreviewRuleBuilder campaign={draft} locale={locale} messages={m} onChange={condition=>patch({condition})}/>:null}
        {screen==="rewards"?<><PreviewRewardEditor campaign={draft} locale={locale} messages={m} onChange={rewards=>patch({rewards})}/><PreviewTierEditor campaign={draft} cart={previewCart(cartId)} locale={locale} messages={m} onChange={rewards=>patch({rewards})}/></>:null}
        {screen==="funding"?<PreviewFunding section="funding" campaign={draft} locale={locale} messages={m} onChangeLimits={limits=>patch({limits})} onChangeStacking={patch} onChangeRewards={rewards=>patch({rewards})}/>:null}
        {screen==="limits"?<PreviewFunding section="limits" campaign={draft} locale={locale} messages={m} onChangeLimits={limits=>patch({limits})} onChangeStacking={patch} onChangeRewards={rewards=>patch({rewards})}/>:null}
        {screen==="simulator"?<><p role="note" className="text-xs text-muted">{fa?"شبیه‌سازی فرضی در صورت فعال شدن پیش‌نویس؛ داده نمونه محدود است و بازه چندپاداش یا وضعیت نامشخص هنوز اثبات نشده است.":"Hypothetical simulation if the draft were active; sample data does not yet prove multi-benefit ranges or unknown facts."}</p><PreviewSimulator campaigns={[{...draft,status:"active"}]} locale={locale} messages={m} cartId={cartId} couponCode={couponCode} onCartChange={setCartId} onCouponChange={setCouponCode}/></>:null}
      </>}
    </section>:null}
  </div>;
}
