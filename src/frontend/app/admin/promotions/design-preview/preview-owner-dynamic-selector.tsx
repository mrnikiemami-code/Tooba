"use client";

import { Button, Checkbox, Select } from "../../../../design-system";
import { OwnerVariantAttribute } from "./preview-owner-variant-attribute.tsx";
import { OwnerReferencePicker } from "./preview-owner-reference-picker.tsx";
import { OwnerCurrencyPicker, OwnerNumericBounds, OwnerOperatorSelect, type Locale } from "./preview-owner-condition-controls.tsx";
import { previewOfferSelectorOptions } from "./preview-owner-offer-fixtures.ts";
import {
  ownerSelectorFields,
  ownerNewSelectorLeaf,
  ownerIsSingle,
  ownerSelectorStats,
  NUMERIC_OPERATORS,
  SELECTION_OPERATORS,
  type SelectorNode,
  type SelectorGroup,
  type SelectorLeaf,
  type SelectorField,
} from "./preview-owner-conditions.ts";

const labels: Record<SelectorField, readonly [string, string]> = {
  product: ["کالا", "Product"],
  variant: ["واریانت", "Variant"],
  brand: ["برند", "Brand"],
  category: ["دسته‌بندی", "Category"],
  seller: ["فروشنده", "Seller"],
  market: ["بازار", "Market"],
  currency: ["ارز", "Currency"],
  attribute: ["ویژگی واریانت", "Variant attribute"],
  salePrice: ["قیمت فروش", "Sale price"],
};

function nextSelectorId(root: SelectorGroup): string {
  const ids = new Set<string>();
  const visit = (node: SelectorNode) => {
    ids.add(node.id);
    if (node.kind === "group") node.children.forEach(visit);
  };
  root.children.forEach(visit);
  let index = 1;
  while (ids.has("s-" + index)) index += 1;
  return "s-" + index;
}

function SelectorLeafEditor({
  node,
  type,
  locale,
  sampleOnly,
  negated = false,
  showNegation = true,
  negationDisabled = false,
  onChange,
  onToggleNegation,
  onRemove,
}: {
  node: SelectorLeaf;
  type: "offer" | "variant";
  locale: Locale;
  sampleOnly: boolean;
  negated?: boolean;
  showNegation?: boolean;
  negationDisabled?: boolean;
  onChange: (node: SelectorLeaf) => void;
  onToggleNegation: (checked: boolean) => void;
  onRemove: () => void;
}) {
  const fa = locale === "fa";
  const fields = ownerSelectorFields(type);
  const changeField = (field: SelectorField) => onChange(ownerNewSelectorLeaf(field, node.id));

  return (
    <article className="min-w-0 space-y-3 rounded-lg border border-border bg-surface p-3 sm:p-4" data-testid={"promotion-offer-filter-" + node.id}>
      <div className="grid min-w-0 gap-2 sm:grid-cols-[minmax(0,1fr)_minmax(0,1fr)_auto] sm:items-end">
        <label className="grid min-w-0 gap-1 text-sm">
          <span>{fa ? "ویژگی پیشنهاد" : "Offer attribute"}</span>
          <Select value={node.field} onChange={(event) => changeField(event.target.value as SelectorField)}>
            {fields.map((field) => <option key={field} value={field}>{labels[field][fa ? 0 : 1]}</option>)}
          </Select>
        </label>
        <OwnerOperatorSelect
          value={node.operator}
          options={node.field === "salePrice" ? NUMERIC_OPERATORS : SELECTION_OPERATORS}
          locale={locale}
          onChange={(operator) => onChange({
            ...node,
            operator,
            refs: ownerIsSingle(operator) ? node.refs.slice(0, 1) : node.refs,
          })}
        />
        <Button type="button" tone="ghost" className="min-h-9 px-2 text-xs text-danger" onClick={onRemove}>
          {fa ? "حذف" : "Remove"}
        </Button>
      </div>

      {node.field === "salePrice" ? (
        <div className="grid min-w-0 gap-3 sm:grid-cols-2">
          {sampleOnly
            ? <OwnerReferencePicker kind="currency" single label={fa ? "ارز قیمت" : "Price currency"} locale={locale} value={node.currency ? [node.currency] : []} options={previewOfferSelectorOptions("currency", locale)} onChange={(rows) => onChange({ ...node, currency: rows[0] ?? null })} />
            : <OwnerCurrencyPicker value={node.currency} locale={locale} onChange={(currency) => onChange({ ...node, currency })} />}
          <OwnerNumericBounds operator={node.operator} from={node.from} to={node.to} locale={locale} onChange={(from, to) => onChange({ ...node, from, to })} />
        </div>
      ) : node.field === "attribute" ? (
        <OwnerVariantAttribute value={node} locale={locale} onChange={onChange} />
      ) : (
        <OwnerReferencePicker
          kind={node.field}
          label={labels[node.field][fa ? 0 : 1]}
          locale={locale}
          value={node.refs}
          single={ownerIsSingle(node.operator)}
          options={sampleOnly ? previewOfferSelectorOptions(node.field, locale) : undefined}
          onChange={(refs) => onChange({ ...node, refs })}
        />
      )}

      {showNegation ? (
        <div className="border-t border-border pt-2">
          <Checkbox
            label={fa ? "این فیلتر برقرار نباشد" : "This filter must not match"}
            checked={negated}
            disabled={negationDisabled}
            onChange={(event) => onToggleNegation(event.target.checked)}
          />
        </div>
      ) : null}
    </article>
  );
}

function replaceSelectorNode(root: SelectorGroup, id: string, next: SelectorNode): SelectorGroup {
  if (root.id === id) return next as SelectorGroup;
  const visit = (node: SelectorNode): SelectorNode => {
    if (node.id === id) return next;
    if (node.kind === "group") return { ...node, children: node.children.map(visit) };
    return node;
  };
  return { ...root, children: root.children.map(visit) };
}

function removeSelectorNode(root: SelectorGroup, id: string): SelectorGroup {
  if (root.id === id) return root;
  const visit = (node: SelectorNode): SelectorNode => {
    if (node.kind === "leaf") return node;
    return { ...node, children: node.children.filter((child) => child.id !== id).map(visit) };
  };
  return { ...root, children: root.children.filter((child) => child.id !== id).map(visit) };
}

function SelectorConnector({ operator, locale }: { operator: "all" | "any"; locale: Locale }) {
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

function SelectorGroupEditor({
  node,
  root,
  type,
  locale,
  depth,
  maxDepth,
  remaining,
  sampleOnly,
  isRoot,
  onChange,
}: {
  node: SelectorGroup;
  root: SelectorGroup;
  type: "offer" | "variant";
  locale: Locale;
  depth: number;
  maxDepth: number;
  remaining: number;
  sampleOnly: boolean;
  isRoot: boolean;
  onChange: (root: SelectorGroup) => void;
}) {
  const fa = locale === "fa";
  const isNot = node.operator === "not";
  const selectorCount = ownerSelectorStats(root).count;
  const canAdd = depth < maxDepth && remaining > selectorCount && (!isNot || node.children.length === 0);
  const canInvert = isNot || node.children.length <= 1 || (depth < maxDepth && remaining > selectorCount);
  const tone = node.operator === "all"
    ? "border-primary/40 bg-primary/5"
    : node.operator === "any"
      ? "border-success/40 bg-success/5"
      : "border-danger/40 bg-danger/5";

  const replace = (id: string, next: SelectorNode) => onChange(replaceSelectorNode(root, id, next));
  const remove = (id: string) => onChange(removeSelectorNode(root, id));

  const setOperator = (operator: "all" | "any") => {
    if (node.operator === "not") {
      const only = node.children[0];
      if (only?.kind === "group" && only.operator !== "not") {
        replace(node.id, { ...node, operator, children: only.children });
      } else {
        replace(node.id, { ...node, operator, children: node.children });
      }
    } else {
      replace(node.id, { ...node, operator });
    }
  };

  const toggleNegation = (checked: boolean) => {
    if (checked && node.operator !== "not") {
      const inner = node.children.length > 1
        ? { id: nextSelectorId(root), kind: "group" as const, operator: node.operator, children: node.children }
        : node.children[0];
      replace(node.id, { ...node, operator: "not", children: inner ? [inner] : [] });
      return;
    }
    if (!checked && node.operator === "not") {
      const only = node.children[0];
      if (only?.kind === "group" && only.operator !== "not") {
        replace(node.id, { ...node, operator: only.operator, children: only.children });
      } else {
        replace(node.id, { ...node, operator: "all", children: node.children });
      }
    }
  };

  const addFilter = (field: SelectorField) => {
    if (!canAdd) return;
    replace(node.id, {
      ...node,
      children: [...node.children, ownerNewSelectorLeaf(field, nextSelectorId(root))],
    });
  };

  const addGroup = () => {
    if (!canAdd) return;
    replace(node.id, {
      ...node,
      children: [...node.children, {
        id: nextSelectorId(root),
        kind: "group",
        operator: "all",
        children: [],
      }],
    });
  };

  const renderLeaf = (leaf: SelectorLeaf, negated: boolean, wrapper?: SelectorGroup) => (
    <SelectorLeafEditor
      node={leaf}
      type={type}
      locale={locale}
      sampleOnly={sampleOnly}
      negated={negated}
      negationDisabled={negated ? false : !canAdd}
      onChange={(next) => {
        if (wrapper) replace(wrapper.id, { ...wrapper, children: [next] });
        else replace(leaf.id, next);
      }}
      onToggleNegation={(checked) => {
        if (checked && !negated && !wrapper) {
          replace(leaf.id, {
            id: nextSelectorId(root),
            kind: "group",
            operator: "not",
            children: [leaf],
          });
        } else if (!checked && wrapper) {
          if (wrapper.id === root.id) onChange({ ...root, operator: "all", children: [leaf] });
          else replace(wrapper.id, leaf);
        }
      }}
      onRemove={() => {
        if (wrapper?.id === root.id) onChange({ ...root, operator: "all", children: [] });
        else remove(wrapper?.id ?? leaf.id);
      }}
    />
  );

  const groupTitle = node.operator === "all"
    ? (fa ? "همه این فیلترها" : "All of these filters")
    : node.operator === "any"
      ? (fa ? "حداقل یکی از این فیلترها" : "Any of these filters")
      : (fa ? "نتیجه این مجموعه برقرار نباشد" : "None of this set");

  return (
    <section
      className={"min-w-0 rounded-xl border-s-4 border p-3 sm:p-4 " + tone}
      data-testid={"promotion-offer-filter-group-" + node.id}
      data-filter-depth={depth}
    >
      <header className="flex min-w-0 flex-wrap items-center gap-2">
        <div className="min-w-0 flex-1">
          <span className={"inline-flex max-w-full items-center rounded-full border px-3 py-1 text-xs font-bold " +
            (node.operator === "all" ? "border-primary/30 bg-primary/10 text-primary" :
              node.operator === "any" ? "border-success/30 bg-success/10 text-success" :
                "border-danger/30 bg-danger/10 text-danger")}>
            {groupTitle}
          </span>
          <p className="mt-1 text-xs text-muted">
            {node.operator === "not"
              ? (fa ? "نتیجه شرط یا مجموعه زیر معکوس می‌شود." : "The result of the filter or set below is inverted.")
              : node.operator === "all"
                ? (fa ? "همه فیلترها باید برای یک پیشنهاد برقرار باشند." : "All filters must match the same Offer.")
                : (fa ? "تطبیق حداقل یک فیلتر کافی است." : "Matching any one filter is enough.")}
          </p>
        </div>
        <div className="flex min-w-0 flex-wrap items-center gap-2">
          {node.operator !== "not" ? (
            <div className="inline-flex max-w-full flex-wrap gap-1 rounded-lg border border-border/70 bg-surface/80 p-1" role="group" aria-label={fa ? "نحوه ترکیب فیلترها" : "Filter combination"}>
              <Button type="button" tone={node.operator === "all" ? "primary" : "ghost"} className="min-h-8 px-3 text-xs" aria-pressed={node.operator === "all"} onClick={() => setOperator("all")}>
                {fa ? "همه" : "All"}
              </Button>
              <Button type="button" tone={node.operator === "any" ? "primary" : "ghost"} className={"min-h-8 px-3 text-xs " + (node.operator === "any" ? "bg-success text-white" : "")} aria-pressed={node.operator === "any"} onClick={() => setOperator("any")}>
                {fa ? "حداقل یکی" : "Any"}
              </Button>
            </div>
          ) : null}
          {!(isNot && node.children[0]?.kind === "leaf") ? (
            <Checkbox
              label={fa ? "نتیجه این مجموعه برعکس شود" : "Invert this set"}
              checked={isNot}
              disabled={!canInvert}
              onChange={(event) => toggleNegation(event.target.checked)}
            />
          ) : null}
          {!isRoot ? (
            <Button type="button" tone="ghost" className="min-h-8 px-2 text-xs text-danger" onClick={() => remove(node.id)}>
              {fa ? "حذف مجموعه" : "Remove set"}
            </Button>
          ) : null}
        </div>
      </header>

      <div className="mt-3 min-w-0 space-y-2">
        {node.children.length === 0 ? (
          <div className="rounded-lg border border-dashed border-border bg-surface/70 px-3 py-5 text-center">
            <p className="text-sm font-medium">{fa ? "هنوز فیلتری اضافه نشده است" : "No filters added yet"}</p>
            <p className="mt-1 text-xs text-muted">{fa ? "ویژگی فیلتر را انتخاب کنید تا ردیف آن فوراً اضافه شود." : "Choose a filter field to add its row immediately."}</p>
          </div>
        ) : (
          node.children.map((child, index) => {
            if (child.kind === "leaf") {
              return (
                <div key={child.id} className="min-w-0">
                  {index > 0 && node.operator !== "not" ? <SelectorConnector operator={node.operator} locale={locale} /> : null}
                  {node.operator === "not"
                    ? renderLeaf(child, true, node)
                    : renderLeaf(child, false)}
                </div>
              );
            }
            if (child.operator === "not" && child.children.length === 1 && child.children[0]?.kind === "leaf") {
              return (
                <div key={child.id} className="min-w-0">
                  {index > 0 && node.operator !== "not" ? <SelectorConnector operator={node.operator} locale={locale} /> : null}
                  {renderLeaf(child.children[0], true, child)}
                </div>
              );
            }
            return (
              <div key={child.id} className="min-w-0">
                {index > 0 && node.operator !== "not" ? <SelectorConnector operator={node.operator} locale={locale} /> : null}
                <SelectorGroupEditor
                  node={child}
                  root={root}
                  type={type}
                  locale={locale}
                  depth={depth + 1}
                  maxDepth={maxDepth}
                  remaining={remaining}
                  sampleOnly={sampleOnly}
                  isRoot={false}
                  onChange={onChange}
                />
              </div>
            );
          })
        )}
      </div>

      <div className="mt-3 flex min-w-0 flex-wrap items-end gap-2 border-t border-border/60 pt-3">
        <label className="grid min-w-0 flex-1 gap-1 text-sm">
          <span>{fa ? "افزودن فیلتر" : "Add a filter"}</span>
          <Select
            value=""
            disabled={!canAdd}
            onChange={(event) => {
              const field = event.target.value as SelectorField | "";
              if (field) addFilter(field);
            }}
            data-testid="promotion-offer-add-filter"
          >
            <option value="">{fa ? "ویژگی موردنظر را انتخاب کنید…" : "Choose an attribute…"}</option>
            {ownerSelectorFields(type).map((field) => <option key={field} value={field}>{labels[field][fa ? 0 : 1]}</option>)}
          </Select>
        </label>
        <Button type="button" tone="secondary" className="min-h-10" disabled={!canAdd} onClick={addGroup}>
          {fa ? "افزودن مجموعه شرط" : "Add condition set"}
        </Button>
      </div>
      {!canAdd ? <p className="mt-2 text-[11px] text-warning">{fa ? "حد مجاز تعداد یا عمق فیلترها تکمیل شده است." : "The filter count or nesting limit has been reached."}</p> : null}
    </section>
  );
}

export function OwnerDynamicSelector({
  value,
  type,
  locale,
  maxDepth,
  remaining,
  sampleOnly = false,
  onChange,
}: {
  value: SelectorGroup;
  type: "offer" | "variant";
  locale: Locale;
  maxDepth: number;
  remaining: number;
  sampleOnly?: boolean;
  onChange: (value: SelectorGroup) => void;
}) {
  return (
    <div className="min-w-0" data-testid="promotion-owner-dynamic-selector">
      <SelectorGroupEditor
        node={value}
        root={value}
        type={type}
        locale={locale}
        depth={1}
        maxDepth={maxDepth}
        remaining={remaining}
        sampleOnly={sampleOnly}
        isRoot
        onChange={onChange}
      />
    </div>
  );
}
