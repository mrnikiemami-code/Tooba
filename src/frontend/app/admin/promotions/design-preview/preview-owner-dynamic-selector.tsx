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
  onChange: (node: SelectorLeaf) => void;
  onToggleNegation: (checked: boolean) => void;
  onRemove: () => void;
}) {
  const fa = locale === "fa";
  const fields = ownerSelectorFields(type);
  const changeField = (field: SelectorField) => onChange(ownerNewSelectorLeaf(field, node.id));

  return (
    <article className="min-w-0 space-y-3 rounded-lg border border-border bg-surface p-3" data-testid={"promotion-offer-filter-" + node.id}>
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
            onChange={(event) => onToggleNegation(event.target.checked)}
          />
        </div>
      ) : null}
    </article>
  );
}

/** Legacy nested filters remain editable; new filters are authored as a flat list below. */
function LegacySelectorNodeEditor({
  node,
  type,
  locale,
  depth,
  maxDepth,
  remaining,
  sampleOnly,
  onChange,
  onRemove,
}: {
  node: SelectorNode;
  type: "offer" | "variant";
  locale: Locale;
  depth: number;
  maxDepth: number;
  remaining: number;
  sampleOnly: boolean;
  onChange: (node: SelectorNode) => void;
  onRemove: () => void;
}) {
  const fa = locale === "fa";
  if (node.kind === "leaf") {
    return (
      <SelectorLeafEditor
        node={node}
        type={type}
        locale={locale}
        sampleOnly={sampleOnly}
        showNegation={false}
        onChange={onChange}
        onToggleNegation={() => undefined}
        onRemove={onRemove}
      />
    );
  }
  const blocked = depth >= maxDepth || remaining <= 0 || (node.operator === "not" && node.children.length > 0);
  return (
    <div className="min-w-0 space-y-2 rounded-lg border border-border bg-secondary/20 p-2">
      <div className="flex flex-wrap items-center gap-2">
        <span className="text-xs font-semibold">{fa ? "ترکیب ذخیره‌شده" : "Saved combination"}</span>
        <span className="ms-auto flex gap-1">
          <Button type="button" tone={node.operator === "all" ? "primary" : "secondary"} className="min-h-8 px-2 text-xs" onClick={() => onChange({ ...node, operator: "all" })}>{fa ? "همه" : "All"}</Button>
          <Button type="button" tone={node.operator === "any" ? "primary" : "secondary"} className="min-h-8 px-2 text-xs" onClick={() => onChange({ ...node, operator: "any" })}>{fa ? "حداقل یکی" : "Any"}</Button>
          <Button type="button" tone={node.operator === "not" ? "primary" : "secondary"} className="min-h-8 px-2 text-xs" disabled={node.children.length !== 1} onClick={() => onChange({ ...node, operator: "not" })}>NOT</Button>
        </span>
        <Button type="button" tone="ghost" className="min-h-8 px-2 text-xs text-danger" onClick={onRemove}>{fa ? "حذف مجموعه" : "Remove set"}</Button>
      </div>
      <div className="space-y-2 border-s-2 border-border ps-2">
        {node.children.map((child) => (
          <LegacySelectorNodeEditor
            key={child.id}
            node={child}
            type={type}
            locale={locale}
            depth={depth + 1}
            maxDepth={maxDepth}
            remaining={remaining}
            sampleOnly={sampleOnly}
            onChange={(next) => onChange({ ...node, children: node.children.map((item) => item.id === child.id ? next : item) })}
            onRemove={() => onChange({ ...node, children: node.children.filter((item) => item.id !== child.id) })}
          />
        ))}
      </div>
      {blocked ? <p className="text-[11px] text-muted">{fa ? "حد مجاز ساختار ترکیبی تکمیل شده است." : "The saved combination has reached its authoring limit."}</p> : null}
    </div>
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
  const fa = locale === "fa";
  const fields = ownerSelectorFields(type);
  const canAdd = maxDepth > 1 && remaining > 0;

  const replaceChild = (id: string, next: SelectorNode) => onChange({
    ...value,
    children: value.children.map((item) => item.id === id ? next : item),
  });

  const removeChild = (id: string) => onChange({
    ...value,
    children: value.children.filter((item) => item.id !== id),
  });

  const toggleNegation = (child: SelectorNode, checked: boolean) => {
    if (checked && child.kind === "leaf") {
      replaceChild(child.id, { id: "not-" + child.id, kind: "group", operator: "not", children: [child] });
    } else if (!checked && child.kind === "group" && child.operator === "not" && child.children.length === 1 && child.children[0]?.kind === "leaf") {
      replaceChild(child.id, child.children[0]);
    }
  };

  const updateLeaf = (container: SelectorNode, next: SelectorLeaf) => {
    if (container.kind === "group" && container.operator === "not" && container.children.length === 1) {
      replaceChild(container.id, { ...container, children: [next] });
    } else {
      replaceChild(container.id, next);
    }
  };

  const add = (field: SelectorField) => {
    if (!canAdd) return;
    onChange({
      ...value,
      operator: value.operator === "not" ? "all" : value.operator,
      children: [...value.children, ownerNewSelectorLeaf(field, nextSelectorId(value))],
    });
  };

  return (
    <section className="min-w-0 space-y-3" data-testid="promotion-owner-dynamic-selector">
      <div className="grid min-w-0 gap-3 sm:grid-cols-[minmax(0,1fr)_minmax(0,1fr)] sm:items-end">
        <div className="min-w-0 space-y-1">
          <p className="text-sm font-semibold">{fa ? "نحوه بررسی فیلترها" : "How filters are combined"}</p>
          <div className="inline-flex max-w-full flex-wrap gap-1 rounded-lg border border-border bg-secondary/40 p-1" role="group" aria-label={fa ? "نحوه بررسی فیلترها" : "Filter combination"}>
            <Button type="button" tone={value.operator === "all" ? "primary" : "ghost"} className="min-h-8 px-3 text-xs" aria-pressed={value.operator === "all"} onClick={() => onChange({ ...value, operator: "all" })}>
              {fa ? "همه فیلترها" : "All filters"}
            </Button>
            <Button type="button" tone={value.operator === "any" ? "primary" : "ghost"} className="min-h-8 px-3 text-xs" aria-pressed={value.operator === "any"} onClick={() => onChange({ ...value, operator: "any" })}>
              {fa ? "حداقل یکی" : "Any filter"}
            </Button>
          </div>
        </div>
        <label className="grid min-w-0 gap-1 text-sm">
          <span>{fa ? "افزودن فیلتر" : "Add a filter"}</span>
          <Select
            value=""
            disabled={!canAdd}
            onChange={(event) => {
              const field = event.target.value as SelectorField | "";
              if (field) add(field);
            }}
            data-testid="promotion-offer-add-filter"
          >
            <option value="">{fa ? "ویژگی موردنظر را انتخاب کنید…" : "Choose an attribute…"}</option>
            {fields.map((field) => <option key={field} value={field}>{labels[field][fa ? 0 : 1]}</option>)}
          </Select>
        </label>
      </div>

      {value.children.length === 0 ? (
        <div className="rounded-lg border border-dashed border-border px-3 py-5 text-center">
          <p className="text-sm font-medium">{fa ? "هنوز فیلتری اضافه نشده است" : "No filters added yet"}</p>
          <p className="mt-1 text-xs text-muted">{fa ? "با انتخاب یک ویژگی، فیلتر آن فوراً برای ویرایش باز می‌شود." : "Choose an attribute to add its editable filter immediately."}</p>
        </div>
      ) : (
        <div className="space-y-2">
          {value.children.map((child) => {
            if (child.kind === "leaf") {
              return (
                <SelectorLeafEditor
                  key={child.id}
                  node={child}
                  type={type}
                  locale={locale}
                  sampleOnly={sampleOnly}
                  onChange={(next) => updateLeaf(child, next)}
                  onToggleNegation={(checked) => toggleNegation(child, checked)}
                  onRemove={() => removeChild(child.id)}
                />
              );
            }
            if (child.operator === "not" && child.children.length === 1 && child.children[0]?.kind === "leaf") {
              const leaf = child.children[0];
              return (
                <SelectorLeafEditor
                  key={child.id}
                  node={leaf}
                  type={type}
                  locale={locale}
                  sampleOnly={sampleOnly}
                  negated
                  onChange={(next) => updateLeaf(child, next)}
                  onToggleNegation={(checked) => toggleNegation(child, checked)}
                  onRemove={() => removeChild(child.id)}
                />
              );
            }
            return (
              <LegacySelectorNodeEditor
                key={child.id}
                node={child}
                type={type}
                locale={locale}
                depth={2}
                maxDepth={maxDepth}
                remaining={remaining}
                sampleOnly={sampleOnly}
                onChange={(next) => replaceChild(child.id, next)}
                onRemove={() => removeChild(child.id)}
              />
            );
          })}
        </div>
      )}
    </section>
  );
}
