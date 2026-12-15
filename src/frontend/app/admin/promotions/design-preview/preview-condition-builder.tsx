"use client";

/**
 * TOOBA-PROMOTION-P0 — سازندهٔ درخت شرط (پیش‌نمایش طراحی).
 *
 * قرارداد چیدمان: درخت همیشه عمودی و پشته‌ای است. تورفتگی با `ps-*` منطقی و خط `border-s`
 * انجام می‌شود، هیچ عرض ثابتی وجود ندارد و هیچ اسکرول افقی ساخته نمی‌شود — در ۳۹۰ پیکسل هم
 * ویرایشگر هر برگ کامل و قابل‌استفاده می‌ماند.
 *
 * برگ‌ها نوع‌دار و بسته‌اند (بدون عبارت/اسکریپت): انتخاب فیلد، عملگر و مقدار از مجموعهٔ ثابت.
 */

import { createContext, useContext, useEffect, useState } from "react";
import { loadPaymentMethods, type PaymentMethodRow } from "../../../../features/admin-payment-methods";
import { useRegistryLocale } from "../../../../lib/i18n/locale-context";
import { AppConditionBuilder, AppConditionOperator, Badge, Button, Input, Select, SearchableSelect, type AppConditionTreeGroup, type AppConditionTreeNode } from "../../../../design-system";
import {
  PREVIEW_TREE_MAX_DEPTH,
  PREVIEW_TREE_MAX_NODES,
  previewFieldMeta,
  previewFindNode,
  previewNextNodeId,
  previewOperatorsFor,
  previewTreeIssues,
  previewTreeStats,
  type PreviewCampaign,
  type PreviewConditionGroup,
  type PreviewConditionNode,
  type PreviewEvalScope,
  type PreviewFactField,
  type PreviewLocale,
  type PreviewPredicate,
  type PreviewTreeIssueCode,
} from "./preview-model.ts";
import { previewFieldOptions } from "./preview-fixtures.ts";
import { PreviewCampaignCurrencyContext, PreviewInheritedCurrency, usePreviewCampaignCurrency } from "./preview-currency-context.tsx";
import { previewNewConditionInCurrency, previewConditionCurrencyMismatch } from "./preview-currency-model.ts";
import { OwnerConditionEditor, OwnerConditionSelect } from "./preview-owner-condition-editor.tsx";
import { OwnerOperatorSelect } from "./preview-owner-condition-controls.tsx";
import { OwnerOfferMatchOperator } from "./preview-owner-offer-selector.tsx";
import { ownerNewPredicate, ownerConditionLabel, ownerSelectorStats, ownerOperators, ownerIsSingle } from "./preview-owner-conditions.ts";
import type { PreviewOwnerContext } from "./preview-basic.tsx";
import { previewFactLabel, previewOperatorLabel, previewOptionLabel, type PreviewMessages } from "./preview-i18n.ts";
import { promotionPreviewMessagesFor } from "../../../../lib/i18n/promotion-preview-messages.ts";
import { previewConditionIsItemPredicate } from "./preview-model-rules.ts";
import { previewQuantityConditionAvailable } from "./preview-quantity-condition.ts";
import type { ItemScopeResolutionState } from "./preview-item-scope-resolution.ts";

const PaymentReferenceContext = createContext<{ rows: PaymentMethodRow[]; ready: boolean; languageId?: string }>({ rows: [], ready: false });

const ISSUE_LABEL_KEYS = {
  "empty-group": "issueEmptyGroup",
  "not-arity": "issueNotArity",
  "depth-exceeded": "issueDepth",
  "node-limit": "issueNodeLimit",
  "missing-value": "issueMissingValue",
  "invalid-range": "issueInvalidRange",
} as const satisfies Record<PreviewTreeIssueCode, keyof PreviewMessages>;

const EVAL_SCOPE_KEYS = {
  cart: "scopeCart",
  line: "scopeLine",
  lineAny: "scopeLineAny",
  lineAll: "scopeLineAll",
  shippingGroup: "scopeShippingGroup",
  giftSet: "scopeGiftSet",
} as const satisfies Record<PreviewEvalScope, keyof PreviewMessages>;

const EVAL_SCOPES: readonly PreviewEvalScope[] = ["cart", "line", "lineAny", "lineAll", "shippingGroup", "giftSet"];

/** چک‌لیست گزینه‌های یک فیلد؛ در فهرست پاداش‌ها هم برای انتخاب هدف خط استفاده می‌شود. */
export function PreviewOptionChecks({
  field,
  values,
  locale,
  messages,
  onChange,
}: {
  field: PreviewFactField;
  values: readonly string[];
  locale: PreviewLocale;
  messages: PreviewMessages;
  onChange: (values: string[]) => void;
}) {
  const options = previewFieldOptions(field);
  if (options.length === 0) {
    return <p className="text-[11px] text-muted">{messages.leafNoValues}</p>;
  }
  const fa=locale==="fa";
  return <div className="min-w-0 space-y-2">
    <SearchableSelect label={messages.leafValues} placeholder={fa?"جستجو و افزودن":"Search and add"} searchLabel={fa?"جستجوی نام یا کد":"Search name or code"} emptyLabel={fa?"موردی یافت نشد":"No results"} fitViewport value="" options={options.filter(o=>!values.includes(o.id)).map(o=>({value:o.id,label:previewOptionLabel(o.labels,locale),searchText:previewOptionLabel(o.labels,locale)+" "+o.id}))} onChange={id=>{if(id&&!values.includes(id))onChange([...values,id]);}}/>
    <div className="flex flex-wrap gap-1">{values.map(id=><Button key={id} type="button" tone="secondary" className="px-2 text-xs" onClick={()=>onChange(values.filter(v=>v!==id))}>{options.find(o=>o.id===id)?previewOptionLabel(options.find(o=>o.id===id)!.labels,locale):id} ×</Button>)}</div>
    {values.length>0?<Button type="button" tone="ghost" className="px-2 text-xs" onClick={()=>onChange([])}>{messages.leafClear}</Button>:null}
    <p className="text-xs text-muted">{fa?"گزینه‌های نمونه محدود؛ انتخاب انبوه سمت سرور هنوز متصل نیست.":"Bounded sample options; server bulk selection is not connected."}</p>
  </div>;
}

function NumberBounds({
  predicate,
  locale,
  messages,
  onChange,
}: {
  predicate: PreviewPredicate;
  locale: PreviewLocale;
  messages: PreviewMessages;
  onChange: (predicate: PreviewPredicate) => void;
}) {
  const value = predicate.value.kind === "number" ? predicate.value : { kind: "number" as const, from: null, to: null };
  const meta = previewFieldMeta(predicate.field);
  const parse = (text: string): number | null => {
    const trimmed = text.trim();
    if (trimmed.length === 0) return null;
    const parsed = Number(trimmed);
    return Number.isFinite(parsed) ? parsed : null;
  };
  const hint = meta.unit === "money" ? messages.leafNumberHintMoney : messages.leafNumberHintCount;
  return (
    <div className="grid gap-2 sm:grid-cols-2">
      {predicate.operator !== "lte" ? (
        <label className="block text-[11px]">
          <span className="font-bold text-muted">{messages.leafFrom}</span>
          <Input
            type="number"
            inputMode="numeric"
            className="mt-1"
            dir="ltr"
            value={value.from === null ? "" : String(value.from)}
            onChange={(event) => onChange({ ...predicate, value: { kind: "number", from: parse(event.target.value), to: value.to } })}
          />
        </label>
      ) : null}
      {predicate.operator !== "gte" ? (
        <label className="block text-[11px]">
          <span className="font-bold text-muted">{messages.leafTo}</span>
          <Input
            type="number"
            inputMode="numeric"
            className="mt-1"
            dir="ltr"
            value={value.to === null ? "" : String(value.to)}
            onChange={(event) => onChange({ ...predicate, value: { kind: "number", from: value.from, to: parse(event.target.value) } })}
          />
        </label>
      ) : null}
      <p className="text-[11px] text-muted sm:col-span-2">{hint}</p>
    </div>
  );
}

function PredicateEditor({
  predicate,
  locale,
  messages,
  onChange,
}: {
  predicate: PreviewPredicate;
  locale: PreviewLocale;
  messages: PreviewMessages;
  onChange: (predicate: PreviewPredicate) => void;
}) {
  const meta = previewFieldMeta(predicate.field);
  const paymentReference = useContext(PaymentReferenceContext);
  const paymentOptions = paymentReference.rows.map(row => {
    const name = row.translations.find(t => t.languageId === paymentReference.languageId)?.name ?? row.name;
    return { id: row.code, labels: { "lang-fa": name, "lang-en": name } };
  });
  const options = predicate.field === "paymentMethod" ? paymentOptions : previewFieldOptions(predicate.field);
  return (
    <div className="grid gap-2">

      <label className="block text-[11px]">
        <span className="font-bold text-muted">{messages.scopeEvalLabel}</span>
        <Select
          className="mt-1 w-full"
          aria-label={messages.scopeEvalLabel}
          value={predicate.scope ?? "cart"}
          onChange={(event) => onChange({ ...predicate, scope: event.target.value as PreviewEvalScope })}
        >
          {EVAL_SCOPES.map((scope) => (
            <option key={scope} value={scope}>
              {messages[EVAL_SCOPE_KEYS[scope]]}
            </option>
          ))}
        </Select>
      </label>

      {meta.valueType === "set" ? (
        <div className="grid gap-1">
          <span className="text-[11px] font-bold text-muted">{messages.leafValues}</span>
          {predicate.value.kind === "set" || options.length > 0 ? (
            <PreviewOptionChecks
              field={predicate.field}
              values={predicate.value.kind === "set" ? predicate.value.values : []}
              locale={locale}
              messages={messages}
              onChange={(values) => onChange({ ...predicate, value: { kind: "set", values } })}
            />
          ) : null}
        </div>
      ) : null}

      {meta.valueType === "number" ? (
        <NumberBounds predicate={predicate} locale={locale} messages={messages} onChange={onChange} />
      ) : null}

      {meta.valueType === "enum" ? (
        <label className="block text-[11px]">
          <span className="font-bold text-muted">{messages.leafValues}</span>
          <Select
            className="mt-1 w-full"
            aria-label={messages.leafValues}
            disabled={predicate.field === "paymentMethod" && !paymentReference.ready}
            value={predicate.value.kind === "enum" ? predicate.value.value : ""}
            onChange={(event) => onChange({ ...predicate, value: { kind: "enum", value: event.target.value } })}
          >
            <option value="">{messages.dash}</option>
            {predicate.field === "paymentMethod" && predicate.value.kind === "enum" && predicate.value.value && !options.some(row => row.id === (predicate.value.kind === "enum" ? predicate.value.value : "")) ? <option value={predicate.value.value} disabled>{predicate.value.value} ({locale === "fa" ? "قدیمی یا غیرفعال" : "Legacy or inactive"})</option> : null}
            {options.map((option) => (
              <option key={option.id} value={option.id}>
                {previewOptionLabel(option.labels, locale)}
              </option>
            ))}
          </Select>
        </label>
      ) : null}

      {meta.valueType === "boolean" ? (
        <p className="text-[11px] text-muted">{messages.leafBooleanValue}: {predicate.operator === "isFalse" ? messages.no : messages.yes}</p>
      ) : null}
    </div>
  );
}

function previewNodeToApp(node: PreviewConditionNode): AppConditionTreeNode<PreviewPredicate> {
  if (node.kind === "group") {
    return {
      kind: "group",
      id: node.id,
      operator: node.operator,
      children: node.children.map(previewNodeToApp),
    };
  }
  return { kind: "condition", id: node.id, value: node };
}

function previewRootToApp(root: PreviewConditionNode): AppConditionTreeGroup<PreviewPredicate> {
  return previewNodeToApp(root) as AppConditionTreeGroup<PreviewPredicate>;
}

function appNodeToPreview(node: AppConditionTreeNode<PreviewPredicate>): PreviewConditionNode {
  if (node.kind === "group") {
    return {
      kind: "group",
      id: node.id,
      operator: node.operator,
      children: node.children.map(appNodeToPreview),
    };
  }
  return node.value;
}

function previewNestedSelectorMetrics(node: PreviewConditionNode): { nodeCount: number; depth: number } {
  if (node.kind === "group") {
    const children = node.children.map(previewNestedSelectorMetrics);
    return {
      nodeCount: children.reduce((total, item) => total + item.nodeCount, 0),
      depth: Math.max(0, ...children.map((item) => item.depth)),
    };
  }
  const condition = node.ownerCondition;
  if (condition?.mode !== "dynamic" || (condition.type !== "offer" && condition.type !== "variant")) {
    return { nodeCount: 0, depth: 0 };
  }
  const stats = ownerSelectorStats(condition.selector);
  return { nodeCount: stats.count, depth: stats.depth };
}

function RuleConditionEditor({
  predicate,
  root,
  depth,
  locale,
  messages,
  ownerContext,
  onChange,
  quantityState,
  onRepairQuantity,
}: {
  predicate: PreviewPredicate;
  root: PreviewConditionNode;
  depth: number;
  locale: PreviewLocale;
  messages: PreviewMessages;
  ownerContext: PreviewOwnerContext;
  onChange: (next: PreviewPredicate) => void;
  quantityState?: ItemScopeResolutionState;
  onRepairQuantity?: () => void;
}) {
  const currency=usePreviewCampaignCurrency()??"";
  const registry = useRegistryLocale();
  const pm = promotionPreviewMessagesFor(registry.locale.culture);
  const fa = locale === "fa";
  const stats = previewTreeStats(root);
  const issues = previewTreeIssues(root, ownerContext.kind === "single-store")
    .filter((issue) => issue.nodeId === predicate.id);

  return (
    <div className="min-w-0 space-y-3">
      {previewConditionIsItemPredicate(predicate) ? (
        <div className="min-w-0 space-y-1 rounded-lg border border-warning/40 bg-warning/5 p-2" data-testid={"legacy-item-predicate-" + predicate.id}>
          <p className="text-xs font-bold text-foreground">
            {predicate.ownerCondition ? ownerConditionLabel(predicate.ownerCondition.type, locale) : previewFactLabel(predicate.field, locale)}
          </p>
          <p className="text-[11px] text-warning">{pm.conditionsLegacyItemNote}</p>
        </div>
      ) : predicate.ownerCondition ? (
        <div className="min-w-0">
          <OwnerConditionEditor
            value={predicate.ownerCondition}
            locale={locale}
            ownerContext={ownerContext}
            maxDepth={Math.max(0, PREVIEW_TREE_MAX_DEPTH - depth)}
            remaining={Math.max(0, PREVIEW_TREE_MAX_NODES - stats.nodeCount)}
            quantityState={quantityState}
            onRepairQuantity={onRepairQuantity}
            onChange={(value) => onChange({
              ...ownerNewPredicate(value.type, predicate.id),
              ownerCondition: value,
            })}
          />
        </div>
      ) : (
        <div className="space-y-2">
          <p className="text-xs text-muted">
            {fa
              ? "این شرط از نسخه قبلی با نوع ثابت حفظ شده است؛ برای تغییر نوع، آن را حذف و شرط جدید اضافه کنید."
              : "This condition is preserved from an earlier version with a fixed type; delete it and add a new condition to change the type."}
          </p>
          {predicate.field==="currency"?<PreviewInheritedCurrency code={currency} mismatch={previewConditionCurrencyMismatch(predicate,currency)} repair={()=>onChange({...predicate,operator:"eq",value:{kind:"enum",value:currency}})}/>:<PredicateEditor
            predicate={predicate}
            locale={locale}
            messages={messages}
            onChange={onChange}
          />}
        </div>
      )}

      {issues.length > 0 ? (
        <p role="alert" className="text-xs font-semibold text-danger">
          {messages[ISSUE_LABEL_KEYS[issues[0]!.code]]}
        </p>
      ) : null}
    </div>
  );
}

export function PreviewConditionBuilder({
  campaign,
  locale,
  messages,
  ownerContext = { kind: "marketplace-admin" },
  onChange,
  quantityState,
  onRepairQuantity,
}: {
  campaign: PreviewCampaign;
  locale: PreviewLocale;
  messages: PreviewMessages;
  ownerContext?: PreviewOwnerContext;
  onChange: (condition: PreviewConditionNode) => void;
  quantityState?: ItemScopeResolutionState;
  onRepairQuantity?: (predicateId: string) => void;
}) {
  const registry = useRegistryLocale();
  const [paymentRows, setPaymentRows] = useState<PaymentMethodRow[]>([]);
  const [paymentReady, setPaymentReady] = useState(false);
  useEffect(() => {
    let alive = true;
    void loadPaymentMethods(false).then((result) => {
      if (alive) {
        setPaymentRows(result.ok ? result.data : []);
        setPaymentReady(result.ok);
      }
    });
    return () => { alive = false; };
  }, []);

  const root = campaign.condition;
  const currency=campaign.currencyCode??"IRR";
  const stats = previewTreeStats(root);
  const nestedSelectorMetrics = previewNestedSelectorMetrics(root);
  const issues = previewTreeIssues(root, ownerContext.kind === "single-store");
  const fa = locale === "fa";
  const pm = promotionPreviewMessagesFor(registry.locale.culture);

  return (
    <PreviewCampaignCurrencyContext.Provider value={currency}><section className="min-w-0 space-y-3" data-testid="promotion-preview-condition-builder">
      <header className="flex min-w-0 flex-wrap items-center justify-between gap-2">
        <div className="min-w-0">
          <h2 className="text-lg font-semibold text-foreground">{fa ? "شرایط دریافت" : "Receiving conditions"}</h2>
          <p className="mt-1 text-xs text-muted">
            {fa
              ? "شرط‌ها برای قانون فعال تعریف می‌شوند؛ کالاها در زبانهٔ کالاها انتخاب می‌شوند."
              : "Conditions belong to the active rule; items are selected in the Items tab."}
          </p>
          <p className="mt-1 text-xs text-muted" data-testid="conditions-item-scope-note">{pm.conditionsItemScopeNote}</p>
        </div>
        <div className="flex flex-wrap items-center gap-2">
          <Badge tone="neutral">{stats.predicateCount.toLocaleString(fa ? "fa-IR" : "en-US")} {fa ? "شرط" : "conditions"}</Badge>
          <Badge tone={issues.length === 0 ? "success" : "warning"}>
            {issues.length === 0 ? (fa ? "ساختار کامل" : "Structure complete") : (fa ? "نیازمند تکمیل" : "Needs completion")}
          </Badge>
        </div>
      </header>

      <PaymentReferenceContext.Provider value={{ rows: paymentRows, ready: paymentReady, languageId: registry.locale.languageId }}>
        <AppConditionBuilder<PreviewPredicate>
          value={previewRootToApp(root)}
          onChange={(next) => onChange(appNodeToPreview(next))}
          locale={locale}
          culture={registry.locale.culture}
          direction={registry.locale.direction}
          testId="promotion-preview-campaign-condition-tree"
          maxDepth={Math.max(1, PREVIEW_TREE_MAX_DEPTH - nestedSelectorMetrics.depth)}
          maxNodes={Math.max(1, PREVIEW_TREE_MAX_NODES - nestedSelectorMetrics.nodeCount)}
          createGroupId={() => previewNextNodeId(root, "group")}
          renderConditionLabel={(predicate) => predicate.ownerCondition
            ? ownerConditionLabel(predicate.ownerCondition.type, locale)
            : previewFactLabel(predicate.field, locale)}
          renderConditionOperator={({ value: predicate, onChange: update, disabled }) => {
            if (previewConditionIsItemPredicate(predicate)) return null;
            const condition = predicate.ownerCondition;
            if (condition) {
              if (condition.type === "currency") return null;
              const change = (next: typeof condition) => update({ ...ownerNewPredicate(next.type, predicate.id), ownerCondition: next });
              if (condition.type === "offer") return condition.mode === "direct"
                ? <OwnerOfferMatchOperator value={condition} locale={locale} disabled={disabled} onChange={change}/> : null;
              return <OwnerOperatorSelect value={condition.operator} options={ownerOperators(condition.type)} locale={locale}
                disabled={disabled} onChange={operator => change({...condition,operator,refs:ownerIsSingle(operator)&&condition.refs.length>1?[]:condition.refs})}/>;
            }
            if (predicate.field === "currency") return null;
            return <AppConditionOperator label={messages.leafOperator} value={predicate.operator} disabled={disabled}
              options={previewOperatorsFor(predicate.field).map(operator=>({value:operator,label:previewOperatorLabel(operator,locale)}))}
              onChange={operator=>update({...predicate,operator,value:previewFieldMeta(predicate.field).valueType==="boolean"?{kind:"boolean",value:operator!=="isFalse"}:predicate.value})}/>;
          }}
          renderConditionEditor={({ value, onChange: update, depth }) => (
            <RuleConditionEditor
              predicate={value}
              root={root}
              depth={depth}
              locale={locale}
              messages={messages}
              ownerContext={ownerContext}
              onChange={update}
              quantityState={quantityState}
              onRepairQuantity={() => onRepairQuantity?.(value.id)}
            />
          )}
          renderAddCondition={({ onAdd, disabled }) => (
            <div className={disabled ? "pointer-events-none opacity-50" : ""}>
              <OwnerConditionSelect
                value=""
                locale={locale}
                allowQuantityCondition={previewQuantityConditionAvailable(quantityState ?? null)}
                onChange={(type) => {
                  const id = previewNextNodeId(root, "condition");
                  const baseCondition = previewNewConditionInCurrency(type, currency);
                  const products = quantityState?.status === "ready" && quantityState.result.status === "valid" ? quantityState.result.products : [];
                  const nextCondition = type === "qualifyingQuantity"
                    ? {...baseCondition, operator: "gte" as const, from: "1", usesItemScope: false, refs: [], productQuantities: products.slice(0,20).map(row => ({ productId: row.productId, productName: row.name, quantity: null }))}
                    : baseCondition;
                  onAdd({ kind: "condition", id, value: {...ownerNewPredicate(type, id), ownerCondition: nextCondition} });
                }}
              />
            </div>
          )}
          labels={{
            all: messages.opAll,
            allShort: fa ? "همه" : "All",
            any: messages.opAny,
            anyShort: fa ? "حداقل یکی" : "Any",
            not: messages.opNot,
            notToggle: fa ? "نتیجه برعکس شود" : "Invert result",
            condition: fa ? "شرط" : "Condition",
            addGroup: fa ? "افزودن مجموعه" : "Add set",
            removeGroup: fa ? "حذف مجموعه" : "Remove set",
            removeCondition: fa ? "حذف شرط" : "Remove condition",
            emptyGroupTitle: fa ? "هنوز شرطی اضافه نشده است" : "No conditions added yet",
            emptyGroupHint: fa ? "نوع شرط را انتخاب کنید تا ردیف آن فوراً اضافه شود." : "Choose a condition type to add its row immediately.",
            connectorAll: fa ? "و" : "and",
            connectorAny: fa ? "یا" : "or",
            limitReached: messages.notAddBlocked,
            itemCount: (count) => count.toLocaleString(fa ? "fa-IR" : "en-US") + (fa ? " مورد" : " items"),
          }}
        />
      </PaymentReferenceContext.Provider>

      {issues.length > 0 ? (
        <ul className="space-y-1 rounded-lg border border-danger/40 bg-danger/5 p-3">
          {issues.map((issue, index) => (
            <li key={issue.nodeId + "-" + issue.code} className="text-xs text-danger">
              <span className="font-semibold">#{index + 1}</span> — {messages[ISSUE_LABEL_KEYS[issue.code]]}
            </li>
          ))}
        </ul>
      ) : null}
    </section></PreviewCampaignCurrencyContext.Provider>
  );
}

export function previewConditionLeafCount(node: PreviewConditionNode): number {
  return previewTreeStats(node).predicateCount;
}

/** فقط برای بررسی وجود یک گره در والد؛ در زبانهٔ تخفیف پیشنهاد استفاده می‌شود. */
export function previewConditionHasNode(root: PreviewConditionNode, nodeId: string): boolean {
  return previewFindNode(root, nodeId) !== null;
}

/** نوع گروه برای مصرف بیرونی (مثلاً شمارش) بدون دسترسی به جزئیات پیاده‌سازی. */
export type PreviewGroupSummary = Pick<PreviewConditionGroup, "id" | "operator" | "children">;
