"use client";

import {
  AppConditionBuilder,
  Select,
  type AppConditionTreeCondition,
  type AppConditionTreeGroup,
  type AppConditionTreeNode,
} from "../../../../design-system";
import { PreviewInheritedCurrency, usePreviewCampaignCurrency } from "./preview-currency-context.tsx";
import { previewAlignSelectorCurrency, previewSelectorCurrencyMismatch } from "./preview-currency-model.ts";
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
  const ids = new Set<string>([root.id]);
  const visit = (node: SelectorNode) => {
    ids.add(node.id);
    if (node.kind === "group") node.children.forEach(visit);
  };
  root.children.forEach(visit);
  let index = 1;
  while (ids.has("s-" + index)) index += 1;
  return "s-" + index;
}

function selectorToAppNode(node: SelectorNode): AppConditionTreeNode<SelectorLeaf> {
  if (node.kind === "group") {
    return {
      kind: "group",
      id: node.id,
      operator: node.operator,
      children: node.children.map(selectorToAppNode),
    };
  }
  return { kind: "condition", id: node.id, value: node };
}

function selectorToAppGroup(root: SelectorGroup): AppConditionTreeGroup<SelectorLeaf> {
  return selectorToAppNode(root) as AppConditionTreeGroup<SelectorLeaf>;
}

function appNodeToSelector(node: AppConditionTreeNode<SelectorLeaf>): SelectorNode {
  if (node.kind === "group") {
    return {
      id: node.id,
      kind: "group",
      operator: node.operator,
      children: node.children.map(appNodeToSelector),
    };
  }
  return node.value;
}

function appGroupToSelector(root: AppConditionTreeGroup<SelectorLeaf>): SelectorGroup {
  return appNodeToSelector(root) as SelectorGroup;
}

function SelectorLeafEditor({
  node,
  type,
  locale,
  sampleOnly,
  onChange,
}: {
  node: SelectorLeaf;
  type: "offer" | "variant";
  locale: Locale;
  sampleOnly: boolean;
  onChange: (node: SelectorLeaf) => void;
}) {
  const fa = locale === "fa";
  const fields = ownerSelectorFields(type);
  const campaignCurrency=usePreviewCampaignCurrency();
  const changeField = (field: SelectorField) => { const leaf=ownerNewSelectorLeaf(field,node.id); onChange(campaignCurrency===undefined?leaf:previewAlignSelectorCurrency(leaf,campaignCurrency)); };

  return (
    <div className="min-w-0 space-y-3" data-testid={"promotion-offer-filter-" + node.id}>
      <div className="grid min-w-0 gap-2 sm:grid-cols-[minmax(0,1fr)_minmax(0,1fr)] sm:items-end">
        <label className="grid min-w-0 gap-1 text-sm">
          <span>{fa ? "ویژگی پیشنهاد" : "Offer attribute"}</span>
          <Select value={node.field} onChange={(event) => changeField(event.target.value as SelectorField)}>
            {fields.map((field) => <option key={field} value={field}>{labels[field][fa ? 0 : 1]}</option>)}
          </Select>
        </label>
        {!(node.field==="currency"&&campaignCurrency!==undefined)?<OwnerOperatorSelect
          value={node.operator}
          options={node.field === "salePrice" ? NUMERIC_OPERATORS : SELECTION_OPERATORS}
          locale={locale}
          onChange={(operator) => onChange({
            ...node,
            operator,
            refs: ownerIsSingle(operator) ? node.refs.slice(0, 1) : node.refs,
          })}
        />:null}
      </div>

      {node.field === "salePrice" ? (
        <div className="grid min-w-0 gap-3 sm:grid-cols-2">
          {campaignCurrency!==undefined?<PreviewInheritedCurrency code={campaignCurrency} mismatch={previewSelectorCurrencyMismatch(node,campaignCurrency)} repair={()=>onChange(previewAlignSelectorCurrency(node,campaignCurrency))}/>:sampleOnly
            ? <OwnerReferencePicker kind="currency" single label={fa ? "ارز قیمت" : "Price currency"} locale={locale} value={node.currency ? [node.currency] : []} options={previewOfferSelectorOptions("currency", locale)} onChange={(rows) => onChange({ ...node, currency: rows[0] ?? null })} />
            : <OwnerCurrencyPicker value={node.currency} locale={locale} onChange={(currency) => onChange({ ...node, currency })} />}
          <OwnerNumericBounds operator={node.operator} from={node.from} to={node.to} locale={locale} onChange={(from, to) => onChange({ ...node, from, to })} />
        </div>
      ) : node.field === "currency" && campaignCurrency!==undefined ? (
        <PreviewInheritedCurrency code={campaignCurrency} mismatch={previewSelectorCurrencyMismatch(node,campaignCurrency)} repair={()=>onChange(previewAlignSelectorCurrency(node,campaignCurrency))}/>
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
  const campaignCurrency=usePreviewCampaignCurrency();
  const currentCount = ownerSelectorStats(value).count;
  const appValue = selectorToAppGroup(value);

  return (
    <div className="min-w-0" data-testid="promotion-owner-dynamic-selector">
      <AppConditionBuilder<SelectorLeaf>
        value={appValue}
        onChange={(next) => onChange(appGroupToSelector(next))}
        locale={locale}
        testId="promotion-offer-filter"
        maxDepth={maxDepth}
        maxNodes={currentCount + remaining}
        createGroupId={() => nextSelectorId(value)}
        renderConditionLabel={(node) => labels[node.field][fa ? 0 : 1]}
        renderConditionEditor={({ value: node, onChange: update }) => (
          <SelectorLeafEditor
            node={node}
            type={type}
            locale={locale}
            sampleOnly={sampleOnly}
            onChange={update}
          />
        )}
        renderAddCondition={({ onAdd, disabled }) => (
          <label className="grid min-w-0 gap-1 text-sm">
            <span>{fa ? "افزودن فیلتر" : "Add a filter"}</span>
            <Select
              value=""
              disabled={disabled}
              onChange={(event) => {
                const field = event.target.value as SelectorField | "";
                if (!field) return;
                const id = nextSelectorId(value);
                const leaf = ownerNewSelectorLeaf(field, id);
                const node=campaignCurrency===undefined?leaf:previewAlignSelectorCurrency(leaf,campaignCurrency);
                const condition: AppConditionTreeCondition<SelectorLeaf> = {
                  kind: "condition",
                  id,
                  value: node,
                };
                onAdd(condition);
              }}
              data-testid="promotion-offer-add-filter"
            >
              <option value="">{fa ? "ویژگی موردنظر را انتخاب کنید…" : "Choose an attribute…"}</option>
              {ownerSelectorFields(type).map((field) => (
                <option key={field} value={field}>{labels[field][fa ? 0 : 1]}</option>
              ))}
            </Select>
          </label>
        )}
        labels={{
          all: fa ? "همه این فیلترها" : "All of these filters",
          allShort: fa ? "همه" : "All",
          any: fa ? "حداقل یکی از این فیلترها" : "Any of these filters",
          anyShort: fa ? "حداقل یکی" : "Any",
          not: fa ? "نتیجه معکوس" : "Inverted result",
          notToggle: fa ? "نتیجه برعکس شود" : "Invert result",
          condition: fa ? "فیلتر" : "Filter",
          addGroup: fa ? "افزودن مجموعه" : "Add set",
          removeGroup: fa ? "حذف مجموعه" : "Remove set",
          removeCondition: fa ? "حذف فیلتر" : "Remove filter",
          emptyGroupTitle: fa ? "هنوز فیلتری اضافه نشده است" : "No filters added yet",
          emptyGroupHint: fa ? "ویژگی فیلتر را انتخاب کنید تا ردیف آن فوراً اضافه شود." : "Choose a filter field to add its row immediately.",
          connectorAll: fa ? "و" : "and",
          connectorAny: fa ? "یا" : "or",
          limitReached: fa ? "حد مجاز تعداد یا عمق فیلترها تکمیل شده است." : "The filter count or nesting limit has been reached.",
          itemCount: (count) => count.toLocaleString(fa ? "fa-IR" : "en-US") + (fa ? " مورد" : " items"),
        }}
      />
    </div>
  );
}
