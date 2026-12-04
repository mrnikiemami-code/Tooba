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

function ConditionConnector({ operator, locale }: { operator: "all" | "any"; locale: PreviewLocale }) {
  const fa = locale === "fa";
  const isAll = operator === "all";
  return (
    <div className="flex items-center gap-2 py-1 ps-3" aria-hidden="true">
      <span className={"inline-flex min-w-9 items-center justify-center rounded-full border px-2 py-0.5 text-[11px] font-bold " +
        (isAll ? "border-primary/30 bg-primary/10 text-primary" : "border-success/30 bg-success/10 text-success")}>
        {isAll ? (fa ? "و" : "and") : (fa ? "یا" : "or")}
      </span>
      <span className="h-px min-w-0 flex-1 bg-border/70" />
    </div>
  );
}

function NodeView({ node, root, depth, isRoot, locale, messages, ownerContext, onChange }: NodeViewProps) {
  const [conversion, setConversion] = useState<OwnerConditionType | null>(null);
  const fa = locale === "fa";
  const stats = previewTreeStats(root);
  const issues = previewTreeIssues(root, ownerContext.kind === "single-store").filter((issue) => issue.nodeId === node.id);
  const atDepthLimit = depth >= PREVIEW_TREE_MAX_DEPTH;
  const atNodeLimit = stats.nodeCount >= PREVIEW_TREE_MAX_NODES;
  const isNot = node.kind === "group" && node.operator === "not";
  const canAddChild = !atDepthLimit && !atNodeLimit && (!isNot || node.children.length === 0);
  const groupTone = node.kind === "group"
    ? node.operator === "all"
      ? "border-primary/40 bg-primary/5"
      : node.operator === "any"
        ? "border-success/40 bg-success/5"
        : "border-danger/40 bg-danger/5"
    : "border-border bg-surface";

  const toggleGroupNegation = (checked: boolean) => {
    if (node.kind !== "group") return;
    if (checked && node.operator !== "not") {
      const inner = node.children.length > 1
        ? previewNewGroup(previewNextNodeId(root, "g-inner"), node.operator, node.children)
        : node.children[0];
      onChange(previewReplaceNode(root, node.id, {
        ...node,
        operator: "not",
        children: inner ? [inner] : [],
      }));
      return;
    }
    if (!checked && node.operator === "not") {
      const only = node.children[0];
      if (only?.kind === "group" && only.operator !== "not") {
        onChange(previewReplaceNode(root, node.id, {
          ...node,
          operator: only.operator,
          children: only.children,
        }));
      } else {
        onChange(previewReplaceNode(root, node.id, {
          ...node,
          operator: "all",
          children: node.children,
        }));
      }
    }
  };

  if (node.kind === "predicate") {
    const title = node.ownerCondition
      ? ownerConditionLabel(node.ownerCondition.type, locale)
      : previewFactLabel(node.field, locale);
    return (
      <article
        className="min-w-0 rounded-xl border border-border bg-surface p-3 sm:p-4"
        data-testid={"promotion-preview-leaf-" + node.id}
      >
        <header className="mb-3 flex min-w-0 flex-wrap items-center gap-2 border-b border-border/70 pb-2">
          <span className="flex size-7 shrink-0 items-center justify-center rounded-full bg-primary/10 text-xs font-bold text-primary">•</span>
          <span className="min-w-0 flex-1 text-sm font-semibold">{title}</span>
          <Badge tone="neutral">{fa ? "شرط" : "Condition"}</Badge>
          {!isRoot ? (
            <Button
              type="button"
              tone="ghost"
              className="min-h-8 px-2 text-xs text-danger"
              aria-label={fa ? "حذف شرط" : "Remove condition"}
              onClick={() => onChange(previewRemoveNode(root, node.id))}
            >
              {fa ? "حذف" : "Remove"}
            </Button>
          ) : null}
        </header>

        {node.ownerCondition ? (
          <div className="min-w-0">
            <p className="mb-3 text-xs text-muted">{ownerConditionSummary(node.ownerCondition, locale)}</p>
            <OwnerConditionEditor
              value={node.ownerCondition}
              locale={locale}
              ownerContext={ownerContext}
              maxDepth={PREVIEW_TREE_MAX_DEPTH - depth}
              remaining={PREVIEW_TREE_MAX_NODES - stats.nodeCount}
              onChange={(value) => onChange(previewReplaceNode(root, node.id, {
                ...ownerNewPredicate(value.type, node.id),
                ownerCondition: value,
              }))}
            />
          </div>
        ) : (
          <div className="space-y-2">
            <p className="text-xs text-muted">
              {fa ? "این شرط از نسخه قبلی حفظ شده است. برای تغییر نوع آن، نوع جدید را انتخاب کنید." : "This condition is preserved from an earlier version. Choose a new type to convert it."}
            </p>
            <PredicateEditor
              predicate={node}
              locale={locale}
              messages={messages}
              onChange={(next) => onChange(previewReplaceNode(root, node.id, next))}
            />
            <OwnerConditionSelect value="" locale={locale} onChange={setConversion} />
            <MessageBox
              open={conversion !== null}
              title={fa ? "تبدیل شرط" : "Convert condition"}
              text={fa ? "شرط قبلی با نوع جدید جایگزین شود؟" : "Replace the existing condition with the new type?"}
              onClose={() => setConversion(null)}
              actions={
                <>
                  <Button type="button" tone="secondary" onClick={() => setConversion(null)}>{fa ? "انصراف" : "Cancel"}</Button>
                  <Button type="button" onClick={() => {
                    if (conversion) onChange(previewReplaceNode(root, node.id, ownerNewPredicate(conversion, node.id)));
                    setConversion(null);
                  }}>{fa ? "تأیید" : "Confirm"}</Button>
                </>
              }
            />
          </div>
        )}

        {issues.length > 0 ? (
          <p role="alert" className="mt-3 text-xs font-semibold text-danger">
            {messages[ISSUE_LABEL_KEYS[issues[0]!.code]]}
          </p>
        ) : null}
      </article>
    );
  }

  const setOperator = (operator: "all" | "any") => {
    if (node.operator === "not") {
      const only = node.children[0];
      if (only?.kind === "group" && only.operator !== "not") {
        onChange(previewReplaceNode(root, node.id, { ...node, operator, children: only.children }));
      } else {
        onChange(previewReplaceNode(root, node.id, { ...node, operator, children: node.children }));
      }
    } else {
      onChange(previewReplaceNode(root, node.id, { ...node, operator }));
    }
  };

  const addCondition = (type: OwnerConditionType) => {
    if (!canAddChild) return;
    onChange(previewAddChild(root, node.id, ownerNewPredicate(type, previewNextNodeId(root, "condition"))));
  };

  const addSubgroup = () => {
    if (!canAddChild) return;
    onChange(previewAddChild(root, node.id, previewNewGroup(previewNextNodeId(root, "group"), "all", [])));
  };

  const groupTitle = messages[OPERATOR_LABEL_KEYS[node.operator]];
  const groupCount = node.children.length.toLocaleString(fa ? "fa-IR" : "en-US");

  return (
    <section
      className={"min-w-0 rounded-xl border-s-4 border p-3 sm:p-4 " + groupTone}
      data-testid={"promotion-preview-group-" + node.id}
      data-condition-depth={depth}
    >
      <header className="flex min-w-0 flex-wrap items-center gap-2">
        <div className="min-w-0 flex-1">
          <div className="flex min-w-0 flex-wrap items-center gap-2">
            <span className={"inline-flex max-w-full items-center rounded-full border px-3 py-1 text-xs font-bold " +
              (node.operator === "all" ? "border-primary/30 bg-primary/10 text-primary" :
                node.operator === "any" ? "border-success/30 bg-success/10 text-success" :
                  "border-danger/30 bg-danger/10 text-danger")}>
              {groupTitle}
            </span>
            <span className="text-[11px] text-muted">{groupCount} {fa ? "مورد" : "items"}</span>
          </div>
          <p className="mt-1 text-xs text-muted">
            {node.operator === "not"
              ? (fa ? "نتیجه مجموعه زیر برعکس می‌شود." : "The result of the set below is inverted.")
              : node.operator === "all"
                ? (fa ? "برای برقرار شدن این مجموعه، همه موارد زیر باید درست باشند." : "Every item below must match for this set to pass.")
                : (fa ? "برای برقرار شدن این مجموعه، تطبیق حداقل یک مورد کافی است." : "At least one item below must match for this set to pass.")}
          </p>
        </div>

        <div className="flex min-w-0 flex-wrap items-center gap-2">
          {node.operator !== "not" ? (
            <div className="inline-flex max-w-full flex-wrap gap-1 rounded-lg border border-border/70 bg-surface/80 p-1" role="group" aria-label={messages.groupOperator}>
              <Button
                type="button"
                tone={node.operator === "all" ? "primary" : "ghost"}
                className="min-h-8 px-3 text-xs"
                aria-pressed={node.operator === "all"}
                onClick={() => setOperator("all")}
              >
                {messages.opAll}
              </Button>
              <Button
                type="button"
                tone={node.operator === "any" ? "primary" : "ghost"}
                className={"min-h-8 px-3 text-xs " + (node.operator === "any" ? "bg-success text-white" : "")}
                aria-pressed={node.operator === "any"}
                onClick={() => setOperator("any")}
              >
                {messages.opAny}
              </Button>
            </div>
          ) : null}
          <Checkbox
            label={fa ? "نتیجه این مجموعه برقرار نباشد" : "This set must not match"}
            checked={isNot}
            disabled={!isNot && node.children.length > 1 && (atNodeLimit || depth >= PREVIEW_TREE_MAX_DEPTH)}
            onChange={(event) => toggleGroupNegation(event.target.checked)}
          />
          {!isRoot ? (
            <Button
              type="button"
              tone="ghost"
              className="min-h-8 px-2 text-xs text-danger"
              onClick={() => onChange(previewRemoveNode(root, node.id))}
            >
              {fa ? "حذف مجموعه" : "Remove set"}
            </Button>
          ) : null}
        </div>
      </header>

      {issues.length > 0 ? (
        <ul role="alert" className="mt-3 space-y-1 rounded-lg border border-danger/30 bg-danger/5 p-2">
          {issues.map((issue) => (
            <li key={issue.nodeId + "-" + issue.code} className="text-xs font-medium text-danger">
              {messages[ISSUE_LABEL_KEYS[issue.code]]}
            </li>
          ))}
        </ul>
      ) : null}

      <div className="mt-3 min-w-0 space-y-2">
        {node.children.length === 0 ? (
          <div className="rounded-lg border border-dashed border-border bg-surface/70 px-3 py-5 text-center">
            <p className="text-sm font-medium">{fa ? "هنوز شرطی اضافه نشده است" : "No conditions added yet"}</p>
            <p className="mt-1 text-xs text-muted">{fa ? "نوع شرط را انتخاب کنید تا ردیف آن فوراً اضافه شود." : "Choose a condition type to add its row immediately."}</p>
          </div>
        ) : (
          node.children.map((child, index) => (
            <div key={child.id} className="min-w-0">
              {index > 0 && node.operator !== "not" ? (
                <ConditionConnector operator={node.operator} locale={locale} />
              ) : null}
              <NodeView
                node={child}
                root={root}
                depth={depth + 1}
                isRoot={false}
                locale={locale}
                messages={messages}
                ownerContext={ownerContext}
                onChange={onChange}
              />
            </div>
          ))
        )}
      </div>

      <div className="mt-3 flex min-w-0 flex-wrap items-end gap-2 border-t border-border/60 pt-3">
        <div className="min-w-0 flex-1">
          <OwnerConditionSelect value="" locale={locale} onChange={addCondition} />
        </div>
        <Button
          type="button"
          tone="secondary"
          className="min-h-10"
          disabled={!canAddChild}
          onClick={addSubgroup}
        >
          {fa ? "افزودن مجموعه شرط" : "Add condition set"}
        </Button>
      </div>
      {isNot && node.children.length > 0 ? (
        <p className="mt-2 text-[11px] text-muted">
          {fa ? "برای معکوس کردن چند شرط، ابتدا آن‌ها را داخل یک مجموعه تو‌در‌تو قرار دهید." : "To invert multiple conditions, place them inside a nested set first."}
        </p>
      ) : null}
      {!canAddChild ? (
        <p className="mt-2 text-[11px] text-warning">{messages.notAddBlocked}</p>
      ) : null}
    </section>
  );
}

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
  const fa = locale === "fa";

  return (
    <section className="min-w-0 space-y-3" data-testid="promotion-preview-rule-builder">
      <header className="flex min-w-0 flex-wrap items-center justify-between gap-2">
        <div className="min-w-0">
          <h2 className="text-lg font-semibold text-foreground">{fa ? "شرایط این قانون" : "Conditions for this Rule"}</h2>
          <p className="mt-1 text-xs text-muted">
            {fa
              ? "این قانون مستقل ارزیابی می‌شود؛ ارتباط شرط‌ها فقط در همین مجموعه تعریف می‌شود."
              : "This Rule is evaluated independently; condition logic is defined only inside this set."}
          </p>
        </div>
        <div className="flex flex-wrap items-center gap-2">
          <Badge tone="neutral">{stats.predicateCount.toLocaleString(fa ? "fa-IR" : "en-US")} {fa ? "شرط" : "conditions"}</Badge>
          <Badge tone={issues.length === 0 ? "success" : "warning"}>
            {issues.length === 0 ? (fa ? "ساختار کامل" : "Structure complete") : (fa ? "نیازمند تکمیل" : "Needs completion")}
          </Badge>
        </div>
      </header>

      <PaymentReferenceContext.Provider value={{ rows: paymentRows, ready: paymentReady, languageId: registry.locale.languageId }}>
        <NodeView
          node={root}
          root={root}
          depth={1}
          isRoot
          locale={locale}
          messages={messages}
          ownerContext={ownerContext}
          onChange={onChange}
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
