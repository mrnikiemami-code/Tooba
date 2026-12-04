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
import { Badge, Button, Checkbox, Input, Select, SearchableSelect, MessageBox } from "../../../../design-system";
import {
  PREVIEW_TREE_MAX_DEPTH,
  PREVIEW_TREE_MAX_NODES,
  previewAddChild,
  previewFieldMeta,
  previewFindNode,
  previewNewGroup,
  previewNextNodeId,
  previewOperatorsFor,
  previewRemoveNode,
  previewReplaceNode,
  previewTreeIssues,
  previewTreeStats,
  previewUnwrapNode,
  previewWrapNode,
  type PreviewCampaign,
  type PreviewConditionGroup,
  type PreviewConditionNode,
  type PreviewConditionOperator,
  type PreviewEvalScope,
  type PreviewFactField,
  type PreviewLocale,
  type PreviewPredicate,
  type PreviewTreeIssueCode,
} from "./preview-model.ts";
import { previewFieldOptions } from "./preview-fixtures.ts";
import { OwnerConditionEditor, OwnerConditionSelect } from "./preview-owner-condition-editor.tsx";
import { ownerNewPredicate, ownerConditionLabel, ownerConditionSummary, type OwnerConditionType } from "./preview-owner-conditions.ts";
import type { PreviewOwnerContext } from "./preview-basic.tsx";
import { previewFactLabel, previewOperatorLabel, previewOptionLabel, type PreviewMessages } from "./preview-i18n.ts";

const PaymentReferenceContext = createContext<{ rows: PaymentMethodRow[]; ready: boolean; languageId?: string }>({ rows: [], ready: false });

const OPERATORS: readonly PreviewConditionOperator[] = ["all", "any", "not"];

const OPERATOR_LABEL_KEYS = {
  all: "opAll",
  any: "opAny",
  not: "opNot",
} as const satisfies Record<PreviewConditionOperator, keyof PreviewMessages>;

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
  const operators = previewOperatorsFor(predicate.field);
  const paymentReference = useContext(PaymentReferenceContext);
  const paymentOptions = paymentReference.rows.map(row => {
    const name = row.translations.find(t => t.languageId === paymentReference.languageId)?.name ?? row.name;
    return { id: row.code, labels: { "lang-fa": name, "lang-en": name } };
  });
  const options = predicate.field === "paymentMethod" ? paymentOptions : previewFieldOptions(predicate.field);
  return (
    <div className="grid gap-2">
      <div className="grid gap-2 sm:grid-cols-2">
        <div className="space-y-1 text-xs">
          <span className="block text-muted">{messages.leafField}</span>
          <p className="min-h-11 rounded-ds border border-border px-3 py-2 text-sm">{previewFactLabel(predicate.field,locale)}</p>
        </div>
        <label className="block text-[11px]">
          <span className="font-bold text-muted">{messages.leafOperator}</span>
          <Select
            className="mt-1 w-full"
            aria-label={messages.leafOperator}
            value={predicate.operator}
            onChange={(event) => {
              const operator = event.target.value as PreviewPredicate["operator"];
              const nextValue =
                meta.valueType === "boolean"
                  ? ({ kind: "boolean", value: operator !== "isFalse" } as const)
                  : predicate.value;
              onChange({ ...predicate, operator, value: nextValue });
            }}
          >
            {operators.map((operator) => (
              <option key={operator} value={operator}>
                {previewOperatorLabel(operator, locale)}
              </option>
            ))}
          </Select>
        </label>
      </div>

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

type NodeViewProps = {
  node: PreviewConditionNode;
  root: PreviewConditionNode;
  depth: number;
  isRoot: boolean;
  locale: PreviewLocale;
  messages: PreviewMessages;
  ownerContext: PreviewOwnerContext;
  onChange: (next: PreviewConditionNode) => void;
};

function NodeView({ node, root, depth, isRoot, locale, messages, ownerContext, onChange }: NodeViewProps) {
  const [addField, setAddField] = useState<OwnerConditionType>("offer");
  const [conversion, setConversion] = useState<OwnerConditionType | null>(null);
  const issues = previewTreeIssues(root, ownerContext.kind === "single-store").filter((issue) => issue.nodeId === node.id);
  const atDepthLimit = depth >= PREVIEW_TREE_MAX_DEPTH;
  const atNodeLimit = previewTreeStats(root).nodeCount >= PREVIEW_TREE_MAX_NODES;
  const canWrap = !atNodeLimit && depth + previewTreeStats(node).depth <= PREVIEW_TREE_MAX_DEPTH;

  const actions = (
    <div className="mt-2 flex flex-wrap items-center gap-1 border-t border-border pt-2">
      {!isRoot ? (
        <>
          <Button
            type="button"
            tone="ghost"
            className="px-2 text-[11px]"
            disabled={!canWrap}
            onClick={() => onChange(previewWrapNode(root, node.id, "all", previewNextNodeId(root, "g-nest")))}
          >
            {messages.nestInGroup}
          </Button>
          {node.kind !== "group" || node.operator !== "not" ? (
            <Button
              type="button"
              tone="ghost"
              className="px-2 text-[11px]"
              disabled={!canWrap}
              onClick={() => onChange(previewWrapNode(root, node.id, "not", previewNextNodeId(root, "g-not")))}
            >
              {messages.wrapInNot}
            </Button>
          ) : null}
          {node.kind === "group" && node.operator !== "not" && node.children.length === 1 ? (
            <Button
              type="button"
              tone="ghost"
              className="px-2 text-[11px]"
              onClick={() => onChange(previewUnwrapNode(root, node.id))}
            >
              {messages.unwrapGroup}
            </Button>
          ) : null}
          <Button
            type="button"
            tone="ghost"
            className="px-2 text-[11px] text-danger"
            onClick={() => onChange(previewRemoveNode(root, node.id))}
          >
            {messages.removeNode}
          </Button>
        </>
      ) : (
        <span className="text-[11px] text-muted">{messages.rootCannotDelete}</span>
      )}
    </div>
  );

  if (node.kind === "predicate") {
    return (
      <div className="min-w-0 rounded-xl border border-border bg-surface p-2" data-testid={`promotion-preview-leaf-${node.id}`}>
        <div className="mb-1 flex flex-wrap items-center gap-1">
          <Badge tone="neutral">{messages.predicateLabel}</Badge>
          <span className="ms-auto text-xs text-muted">{node.ownerCondition ? ownerConditionSummary(node.ownerCondition,locale) : previewFactLabel(node.field, locale)}</span>
        </div>
        {node.ownerCondition ? <OwnerConditionEditor value={node.ownerCondition} locale={locale} ownerContext={ownerContext}
          maxDepth={PREVIEW_TREE_MAX_DEPTH-depth} remaining={PREVIEW_TREE_MAX_NODES-previewTreeStats(root).nodeCount}
          onChange={value=>onChange(previewReplaceNode(root,node.id,{...ownerNewPredicate(value.type,node.id),ownerCondition:value}))}/>
          : <div className="space-y-2">
            <p className="text-xs text-muted">{locale==="fa"?"شرط قبلی محفوظ است؛ برای تبدیل صریح نوع جدید را انتخاب کنید.":"Legacy condition preserved; choose a new type for explicit conversion."}</p>
            <PredicateEditor predicate={node} locale={locale} messages={messages} onChange={next=>onChange(previewReplaceNode(root,node.id,next))}/>
            <OwnerConditionSelect value="" locale={locale} onChange={setConversion}/>
            <MessageBox open={conversion!==null} title={locale==="fa"?"تبدیل شرط":"Convert condition"} text={locale==="fa"?"شرط قبلی با پیش‌نویس جدید جایگزین شود؟":"Replace the legacy condition with a new draft?"} onClose={()=>setConversion(null)}
              actions={<><Button type="button" tone="secondary" onClick={()=>setConversion(null)}>{locale==="fa"?"انصراف":"Cancel"}</Button><Button type="button" onClick={()=>{if(conversion)onChange(previewReplaceNode(root,node.id,ownerNewPredicate(conversion,node.id)));setConversion(null);}}>{locale==="fa"?"تأیید":"Confirm"}</Button></>}/>
          </div>}
        {issues.length > 0 ? (
          <p role="alert" className="mt-1 text-[11px] font-bold text-danger">
            {messages[ISSUE_LABEL_KEYS[issues[0]!.code]]}
          </p>
        ) : null}
        {actions}
      </div>
    );
  }

  const isNot = node.operator === "not";
  const addDisabled = atDepthLimit || atNodeLimit || (isNot && node.children.length >= 1);

  return (
    <div
      className="min-w-0 rounded-xl border border-border bg-surface-elevated p-2 sm:p-3"
      data-testid={`promotion-preview-group-${node.id}`}
    >
      <div className="flex min-w-0 flex-wrap items-center gap-1">
        <span className="text-[11px] font-black text-foreground">{messages.groupLabel}</span>
        <div role="group" aria-label={messages.groupOperator} className="flex flex-wrap gap-1">
          {OPERATORS.map((operator) => (
            <Button
              key={operator}
              type="button"
              tone={node.operator === operator ? "primary" : "secondary"}
              aria-pressed={node.operator === operator}
              className="px-2 text-[11px]"
              disabled={operator === "not" && node.children.length > 1}
              onClick={() => onChange(previewReplaceNode(root, node.id, { ...node, operator }))}
            >
              {messages[OPERATOR_LABEL_KEYS[operator]]}
            </Button>
          ))}
        </div>
        <span className="ms-auto text-[10px] text-muted">{messages.groupLabel} · {depth}</span>
      </div>

      {issues.length > 0 ? (
        <p role="alert" className="mt-1 text-[11px] font-bold text-danger">
          {messages[ISSUE_LABEL_KEYS[issues[0]!.code]]}
        </p>
      ) : null}

      <div className="mt-2 space-y-2 border-s-2 border-border ps-2">
        {node.children.length === 0 ? <p className="text-[11px] text-muted">{messages.issueEmptyGroup}</p> : null}
        {node.children.map((child) => (
          <NodeView
            key={child.id}
            node={child}
            root={root}
            depth={depth + 1}
            isRoot={false}
            locale={locale}
            messages={messages}
            ownerContext={ownerContext}
            onChange={onChange}
          />
        ))}
      </div>

      {isNot && node.children.length >= 1 ? (
        <p className="mt-1 text-[11px] text-muted">{messages.notSingleChildHint}</p>
      ) : null}

      <div className="mt-2 grid items-end gap-1.5 sm:grid-cols-[1fr_auto_auto]">
        <label className="grid gap-1 text-[11px]">
          <span className="font-bold text-muted">{messages.addConditionField}</span>
          <OwnerConditionSelect value={addField} locale={locale} onChange={setAddField}/>
        </label>
        <Button
          type="button"
          tone="secondary"
          className="px-2 text-xs"
          disabled={addDisabled}
          title={addDisabled ? messages.notAddBlocked : undefined}
          onClick={() => onChange(previewAddChild(root, node.id, ownerNewPredicate(addField, previewNextNodeId(root, "n"))))}
        >
          {messages.addCondition}
        </Button>
        <Button
          type="button"
          tone="ghost"
          className="px-2 text-xs"
          disabled={addDisabled}
          onClick={() =>
            onChange(
              previewAddChild(root, node.id, previewNewGroup(previewNextNodeId(root, "g"), "any", [])),
            )
          }
        >
          {messages.addSubgroup}
        </Button>
      </div>
      {addDisabled ? <p className="mt-1 text-[11px] text-muted">{messages.notAddBlocked}</p> : null}
      {actions}
    </div>
  );
}

/** خلاصهٔ خوانا و بازگشتی از درخت؛ پرانتزها دقیقاً ساختار را حفظ می‌کنند. */
function isSimpleConditionList(root: PreviewConditionNode): root is PreviewConditionGroup {
  return root.kind === "group" &&
    (root.operator === "all" || root.operator === "any") &&
    root.children.every((node) =>
      node.kind === "predicate" ||
      (node.kind === "group" && node.operator === "not" && node.children.length === 1 && node.children[0]?.kind === "predicate"),
    );
}

function SimpleConditionEntry({
  node,
  root,
  index,
  locale,
  messages,
  ownerContext,
  onChange,
}: {
  node: PreviewConditionNode;
  root: PreviewConditionGroup;
  index: number;
  locale: PreviewLocale;
  messages: PreviewMessages;
  ownerContext: PreviewOwnerContext;
  onChange: (condition: PreviewConditionNode) => void;
}) {
  const fa = locale === "fa";
  const negated = node.kind === "group";
  const predicate = negated ? node.children[0] : node;
  if (!predicate || predicate.kind !== "predicate") return null;

  const title = predicate.ownerCondition
    ? ownerConditionLabel(predicate.ownerCondition.type, locale)
    : previewFactLabel(predicate.field, locale);
  const issue = previewTreeIssues(root, ownerContext.kind === "single-store")
    .find((item) => item.nodeId === predicate.id || item.nodeId === node.id);

  const toggleNegation = (checked: boolean) => {
    if (checked && !negated) {
      onChange(previewReplaceNode(root, node.id, previewNewGroup(previewNextNodeId(root, "not"), "not", [node])));
    } else if (!checked && negated) {
      onChange(previewReplaceNode(root, node.id, predicate));
    }
  };

  const updatePredicate = (next: PreviewPredicate) => {
    onChange(previewReplaceNode(root, predicate.id, next));
  };

  return (
    <article className="min-w-0 rounded-xl border border-border bg-surface p-3 sm:p-4" data-testid={"promotion-rule-condition-" + predicate.id}>
      <header className="mb-3 flex min-w-0 flex-wrap items-center gap-2 border-b border-border pb-2">
        <span className="flex size-7 shrink-0 items-center justify-center rounded-full bg-secondary text-xs font-semibold tabular-nums">{(index + 1).toLocaleString(locale === "fa" ? "fa-IR" : "en-US")}</span>
        <h3 className="min-w-0 flex-1 text-sm font-semibold">{title}</h3>
        <Checkbox
          label={fa ? "شرط برقرار نباشد" : "Condition must not match"}
          checked={negated}
          onChange={(event) => toggleNegation(event.target.checked)}
        />
        <Button type="button" tone="ghost" className="min-h-8 px-2 text-xs text-danger" onClick={() => onChange(previewRemoveNode(root, node.id))}>
          {fa ? "حذف" : "Remove"}
        </Button>
      </header>

      {predicate.ownerCondition ? (
        <OwnerConditionEditor
          value={predicate.ownerCondition}
          locale={locale}
          ownerContext={ownerContext}
          maxDepth={PREVIEW_TREE_MAX_DEPTH - (negated ? 3 : 2)}
          remaining={PREVIEW_TREE_MAX_NODES - previewTreeStats(root).nodeCount}
          onChange={(value) => updatePredicate({ ...ownerNewPredicate(value.type, predicate.id), ownerCondition: value })}
        />
      ) : (
        <PredicateEditor predicate={predicate} locale={locale} messages={messages} onChange={updatePredicate} />
      )}

      {issue ? (
        <p role="alert" className="mt-3 text-xs font-semibold text-danger">{messages[ISSUE_LABEL_KEYS[issue.code]]}</p>
      ) : null}
    </article>
  );
}

/** New authors see a flat list of conditions. The persisted tree still supports legacy nested groups. */
export function PreviewRuleBuilder({
  campaign,
  locale,
  messages,
  ownerContext = { kind: "marketplace-admin" },
  onChange,
}: {
  campaign: PreviewCampaign;
  locale: PreviewLocale;
  messages: PreviewMessages;
  ownerContext?: PreviewOwnerContext;
  onChange: (condition: PreviewConditionNode) => void;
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
  const stats = previewTreeStats(root);
  const issues = previewTreeIssues(root, ownerContext.kind === "single-store");
  const simple = isSimpleConditionList(root);
  const fa = locale === "fa";

  const addCondition = (type: OwnerConditionType) => {
    if (!simple || stats.nodeCount >= PREVIEW_TREE_MAX_NODES) return;
    onChange(previewAddChild(root, root.id, ownerNewPredicate(type, previewNextNodeId(root, "condition"))));
  };

  return (
    <section className="min-w-0 space-y-3" data-testid="promotion-preview-rule-builder">
      <header className="flex flex-wrap items-center justify-between gap-2">
        <div className="min-w-0">
          <h2 className="text-lg font-semibold text-foreground">{fa ? "شرایط این قانون" : "Conditions for this Rule"}</h2>
          <p className="mt-1 text-xs text-muted">
            {fa
              ? "هر قانون مستقل ارزیابی می‌شود؛ تنظیم زیر فقط ارتباط شرط‌های همین قانون را مشخص می‌کند."
              : "Each Rule is evaluated independently; this setting only combines conditions inside this Rule."}
          </p>
        </div>
        <Badge tone={issues.length === 0 ? "success" : "warning"}>
          {issues.length === 0 ? (fa ? "شرایط کامل" : "Conditions complete") : (fa ? "نیازمند تکمیل" : "Needs completion")}
        </Badge>
      </header>

      <PaymentReferenceContext.Provider value={{ rows: paymentRows, ready: paymentReady, languageId: registry.locale.languageId }}>
        {simple ? (
          <>
            <div className="grid min-w-0 gap-3 rounded-xl border border-border bg-secondary/20 p-3 sm:grid-cols-[minmax(0,1fr)_minmax(0,1fr)] sm:items-end">
              <div className="min-w-0 space-y-1">
                <p className="text-sm font-semibold">{fa ? "نحوه بررسی شرط‌ها" : "How conditions are evaluated"}</p>
                <div className="inline-flex max-w-full flex-wrap gap-1 rounded-lg border border-border bg-surface p-1" role="group" aria-label={fa ? "نحوه بررسی شرط‌ها" : "Condition combination"}>
                  <Button type="button" tone={root.operator === "all" ? "primary" : "ghost"} className="min-h-9 px-3 text-xs" aria-pressed={root.operator === "all"} onClick={() => onChange({ ...root, operator: "all" })}>
                    {fa ? "همه شرط‌ها برقرار باشد" : "All conditions match"}
                  </Button>
                  <Button type="button" tone={root.operator === "any" ? "primary" : "ghost"} className="min-h-9 px-3 text-xs" aria-pressed={root.operator === "any"} onClick={() => onChange({ ...root, operator: "any" })}>
                    {fa ? "حداقل یک شرط برقرار باشد" : "At least one condition matches"}
                  </Button>
                </div>
              </div>
              <div className="min-w-0 space-y-1">
                <p className="text-sm font-semibold">{fa ? "افزودن شرط" : "Add a condition"}</p>
                <OwnerConditionSelect value="" locale={locale} onChange={addCondition} />
                <p className="text-[11px] text-muted">{fa ? "با انتخاب نوع شرط، کارت ویرایش آن فوراً اضافه می‌شود." : "Choosing a condition type adds its editable card immediately."}</p>
              </div>
            </div>

            {root.children.length === 0 ? (
              <div className="rounded-xl border border-dashed border-border px-4 py-7 text-center">
                <p className="text-sm font-semibold">{fa ? "هنوز شرطی اضافه نشده است" : "No conditions added yet"}</p>
                <p className="mt-1 text-xs text-muted">{fa ? "برای شروع، یک نوع شرط انتخاب کنید." : "Choose a condition type to get started."}</p>
              </div>
            ) : (
              <div className="space-y-3">
                {root.children.map((node, index) => (
                  <SimpleConditionEntry
                    key={node.id}
                    node={node}
                    root={root}
                    index={index}
                    locale={locale}
                    messages={messages}
                    ownerContext={ownerContext}
                    onChange={onChange}
                  />
                ))}
              </div>
            )}
            {stats.nodeCount >= PREVIEW_TREE_MAX_NODES ? (
              <p role="status" className="text-xs text-warning">{fa ? "به سقف تعداد شرط‌ها رسیده‌اید." : "The condition limit has been reached."}</p>
            ) : null}
          </>
        ) : (
          <div className="space-y-2">
            <p className="rounded-lg border border-warning/40 bg-warning/5 p-3 text-xs text-muted">
              {fa
                ? "این قانون ساختار ترکیبی قدیمی دارد. برای حفظ دقیق منطق آن، ویرایشگر سازگاری نمایش داده شده است."
                : "This Rule contains a legacy nested structure. Its compatibility editor is shown to preserve the exact logic."}
            </p>
            <NodeView node={root} root={root} depth={1} isRoot locale={locale} messages={messages} ownerContext={ownerContext} onChange={onChange} />
          </div>
        )}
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
    </section>
  );
}

/** خلاصهٔ ساختاری یک درخت برای نمایش در فهرست الگوها/کمپین‌ها؛ بدون متن هاردکد. */
export function previewConditionLeafCount(node: PreviewConditionNode): number {
  return previewTreeStats(node).predicateCount;
}

/** فقط برای بررسی وجود یک گره در والد؛ در زبانهٔ تخفیف پیشنهاد استفاده می‌شود. */
export function previewConditionHasNode(root: PreviewConditionNode, nodeId: string): boolean {
  return previewFindNode(root, nodeId) !== null;
}

/** نوع گروه برای مصرف بیرونی (مثلاً شمارش) بدون دسترسی به جزئیات پیاده‌سازی. */
export type PreviewGroupSummary = Pick<PreviewConditionGroup, "id" | "operator" | "children">;
