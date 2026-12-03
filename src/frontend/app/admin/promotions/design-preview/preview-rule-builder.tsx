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
import { Badge, Button, Input, Select, SearchableSelect } from "../../../../design-system";
import {
  PREVIEW_FACT_FIELDS,
  PREVIEW_TREE_MAX_DEPTH,
  PREVIEW_TREE_MAX_NODES,
  previewAddChild,
  previewFieldMeta,
  previewFindNode,
  previewNewGroup,
  previewNewPredicate,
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

/** Customer targeting lives in the campaign-level Target Customers tab; it is not a Condition. */
const CUSTOMER_TARGETING_FIELDS = new Set<PreviewFactField>(["customerSegment", "membershipTier", "organizationPartyId"]);
const CONDITION_FACT_FIELDS = PREVIEW_FACT_FIELDS.filter((meta) => !CUSTOMER_TARGETING_FIELDS.has(meta.id));

/** فهرست فیلدها به‌ترتیب خانواده؛ `optgroup` بومی و قابل‌استفاده در هر عرض. */
const FACT_FAMILIES_LABEL_KEYS = {
  target: "factFamilyTarget",
  context: "factFamilyContext",
  party: "factFamilyParty",
  history: "factFamilyHistory",
  money: "factFamilyMoney",
  logistics: "factFamilyLogistics",
  payment: "factFamilyPayment",
  time: "factFamilyTime",
  trigger: "factFamilyTrigger",
} as const;

function FactSelect({
  value,
  label,
  locale,
  messages,
  onChange,
}: {
  value: PreviewFactField;
  label: string;
  locale: PreviewLocale;
  messages: PreviewMessages;
  onChange: (field: PreviewFactField) => void;
}) {
  return (
    <SearchableSelect
      label={label}
      placeholder={label}
      searchLabel={locale==="fa"?"جستجو":"Search"}
      emptyLabel={locale==="fa"?"موردی یافت نشد":"No results"}
      fitViewport
      value={value}
      options={CONDITION_FACT_FIELDS.map(meta=>({value:meta.id,label:previewFactLabel(meta.id,locale),searchText:messages[FACT_FAMILIES_LABEL_KEYS[meta.family]]+" "+previewFactLabel(meta.id,locale)+" "+meta.id}))}
      onChange={next=>onChange(next as PreviewFactField)}
    />
  );
}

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
        <label className="block text-[11px]">
          <span className="font-bold text-muted">{messages.leafField}</span>
          <div className="mt-1">
            <FactSelect
              value={predicate.field}
              label={messages.leafField}
              locale={locale}
              messages={messages}
              onChange={(field) => onChange(previewNewPredicate(field, predicate.id))}
            />
          </div>
        </label>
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
  onChange: (next: PreviewConditionNode) => void;
};

function NodeView({ node, root, depth, isRoot, locale, messages, onChange }: NodeViewProps) {
  const [addField, setAddField] = useState<PreviewFactField>("offerId");
  const issues = previewTreeIssues(root).filter((issue) => issue.nodeId === node.id);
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
          {node.kind === "group" ? (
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
          <span className="ms-auto text-[10px] text-muted">{previewFactLabel(node.field, locale)}</span>
        </div>
        <PredicateEditor
          predicate={node}
          locale={locale}
          messages={messages}
          onChange={(next) => onChange(previewReplaceNode(root, node.id, next))}
        />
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
          <FactSelect
            value={addField}
            label={messages.addConditionField}
            locale={locale}
            messages={messages}
            onChange={setAddField}
          />
        </label>
        <Button
          type="button"
          tone="secondary"
          className="px-2 text-xs"
          disabled={addDisabled}
          title={addDisabled ? messages.notAddBlocked : undefined}
          onClick={() => onChange(previewAddChild(root, node.id, previewNewPredicate(addField, previewNextNodeId(root, "n"))))}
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
function describeCondition(node: PreviewConditionNode, locale: PreviewLocale, messages: PreviewMessages): string {
  if (node.kind === "predicate") {
    const field = previewFactLabel(node.field, locale);
    const operator = previewOperatorLabel(node.operator, locale);
    const value = node.value;
    if (value.kind === "set") {
      const labels = value.values.map((item) => {
        const option = previewFieldOptions(node.field).find((row) => row.id === item);
        return option ? previewOptionLabel(option.labels, locale) : item;
      });
      return `${field} ${operator} ${labels.length > 0 ? labels.join("، ") : messages.dash}`;
    }
    if (value.kind === "number") {
      return `${field} ${operator} ${value.from ?? messages.dash}${value.to === null ? "" : ` … ${value.to}`}`;
    }
    if (value.kind === "boolean") return `${field} ${operator} ${value.value ? messages.yes : messages.no}`;
    const option = previewFieldOptions(node.field).find((row) => row.id === value.value);
    return `${field} ${operator} ${option ? previewOptionLabel(option.labels, locale) : value.value || messages.dash}`;
  }
  if (node.children.length === 0) return `${messages[OPERATOR_LABEL_KEYS[node.operator]]} (${messages.dash})`;
  const parts = node.children.map((child) => describeCondition(child, locale, messages));
  if (node.operator === "not") return `${messages.opNot} (${parts[0]})`;
  return `${messages[OPERATOR_LABEL_KEYS[node.operator]]} (${parts.join(node.operator === "all" ? " ∧ " : " ∨ ")})`;
}

export function PreviewRuleBuilder({
  campaign,
  locale,
  messages,
  onChange,
}: {
  campaign: PreviewCampaign;
  locale: PreviewLocale;
  messages: PreviewMessages;
  onChange: (condition: PreviewConditionNode) => void;
}) {
  const registry = useRegistryLocale();
  const [paymentRows, setPaymentRows] = useState<PaymentMethodRow[]>([]);
  const [paymentReady, setPaymentReady] = useState(false);
  useEffect(() => {
    let alive = true;
    void loadPaymentMethods(false).then(result => {
      if (alive) { setPaymentRows(result.ok ? result.data : []); setPaymentReady(result.ok); }
    });
    return () => { alive = false; };
  }, []);
  const stats = previewTreeStats(campaign.condition);
  const issues = previewTreeIssues(campaign.condition);

  return (
    <section className="space-y-3" data-testid="promotion-preview-rule-builder">
      <div className="flex flex-wrap items-end justify-between gap-2">
        <div className="min-w-0">
          <h2 className="text-lg font-black text-foreground">{messages.ruleBuilderTitle}</h2>
          <p className="mt-1 max-w-2xl text-xs text-muted">{messages.ruleBuilderSubtitle}</p>
        </div>
        <div className="flex flex-wrap items-center gap-1">
          <Badge tone={stats.depth > PREVIEW_TREE_MAX_DEPTH ? "danger" : "neutral"}>
            {messages.treeDepth.replace("{depth}", String(stats.depth)).replace("{max}", String(PREVIEW_TREE_MAX_DEPTH))}
          </Badge>
          <Badge tone={stats.nodeCount > PREVIEW_TREE_MAX_NODES ? "danger" : "neutral"}>
            {messages.treeNodes.replace("{count}", String(stats.nodeCount)).replace("{max}", String(PREVIEW_TREE_MAX_NODES))}
          </Badge>
          <Badge tone={issues.length === 0 ? "success" : "warning"}>
            {issues.length === 0 ? messages.treeValid : messages.treeIssues.replace("{count}", String(issues.length))}
          </Badge>
        </div>
      </div>

      <p className="rounded-lg border border-border bg-secondary/40 px-2 py-1.5 text-[11px] text-muted">
        <span className="font-bold text-foreground">{messages.condition}: </span>
        {describeCondition(campaign.condition, locale, messages)}
      </p>
      <p className="rounded-lg border border-border bg-secondary/40 px-2 py-1.5 text-[11px] text-muted">
        {messages.conditionSummary
          .replace("{groups}", String(stats.groupCount))
          .replace("{leaves}", String(stats.predicateCount))}
        {" · "}
        {messages.treeStackNote}
      </p>

      <PaymentReferenceContext.Provider value={{ rows: paymentRows, ready: paymentReady, languageId: registry.locale.languageId }}>
      <NodeView
        node={campaign.condition}
        root={campaign.condition}
        depth={1}
        isRoot
        locale={locale}
        messages={messages}
        onChange={onChange}
      />
      </PaymentReferenceContext.Provider>

      {issues.length > 0 ? (
        <ul className="space-y-1 rounded-lg border border-danger/40 bg-danger/5 p-2">
          {issues.map((issue, index) => (
            <li key={`${issue.nodeId}-${issue.code}`} className="text-[11px] text-danger">
              <span className="font-bold">#{index + 1}</span>
              {" — "}
              {messages[ISSUE_LABEL_KEYS[issue.code]]}
            </li>
          ))}
        </ul>
      ) : (
        <p className="text-[11px] text-muted">
          {messages.treeValid} · {messages.nothingSaved}
        </p>
      )}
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
