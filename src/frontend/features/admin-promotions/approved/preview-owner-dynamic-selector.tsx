"use client";

import { useApprovedCatalog } from "./catalog-context.tsx";
import { previewCulture } from "./preview-model-language.ts";
import { useRegistryLocale } from "../../../lib/i18n/locale-context.tsx";
import { legacyResourceLocaleForCulture } from "../../../lib/i18n/locale.ts";
import { promotionPreviewOwnerText } from "../../../lib/i18n/promotion-preview-owner-messages.ts";
import {
  AppConditionBuilder,
  Select,
  type AppConditionTreeCondition,
  type AppConditionTreeGroup,
  type AppConditionTreeNode,
} from "../../../design-system";
import { PreviewInheritedCurrency, usePreviewCampaignCurrency } from "./preview-currency-context.tsx";
import { previewAlignSelectorCurrency, previewSelectorCurrencyMismatch } from "./preview-currency-model.ts";
import { OwnerVariantAttribute } from "./preview-owner-variant-attribute.tsx";
import { usePromotionPartnerRuntime } from "./partner-runtime-context.tsx";
import { OwnerReferencePicker } from "./preview-owner-reference-picker.tsx";
import { OwnerCurrencyPicker, OwnerNumericBounds, OwnerOperatorSelect, type Locale } from "./preview-owner-condition-controls.tsx";
import {
  ownerSelectorFields,
  ownerNewSelectorLeaf,
  ownerIsSingle,
  ownerSelectorStats,
  ownerSelectorHasAttribute,
  ownerSelectorSummary,
  NUMERIC_OPERATORS,
  SELECTION_OPERATORS,
  type SelectorNode,
  type SelectorGroup,
  type SelectorLeaf,
  type SelectorField,
} from "./preview-owner-conditions.ts";

const labelsKeys = { product: "selectorLabelProduct", variant: "selectorLabelVariant", brand: "selectorLabelBrand", category: "selectorLabelCategory", seller: "selectorLabelSeller", market: "selectorLabelMarket", currency: "selectorLabelCurrency", attribute: "selectorLabelAttribute", salePrice: "selectorLabelSalePrice" } as const;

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
  locale,
  sampleOnly,
  onChange,
}: {
  node: SelectorLeaf;
  locale: Locale;
  sampleOnly: boolean;
  onChange: (node: SelectorLeaf) => void;
}) {
  const { previewOfferSelectorOptions } = useApprovedCatalog();

  const campaignCurrency=usePreviewCampaignCurrency();
  // The filter field is fixed by the add-filter workflow and shown in the shared condition header;
  // this leaf edits operators, references and bounds only.
  return (
    <div className="min-w-0 space-y-3" data-testid={"promotion-offer-filter-" + node.id}>
      {node.field === "salePrice" ? (
        <div className="grid min-w-0 gap-3 sm:grid-cols-2">
          {campaignCurrency!==undefined?<PreviewInheritedCurrency code={campaignCurrency} mismatch={previewSelectorCurrencyMismatch(node,campaignCurrency)} repair={()=>onChange(previewAlignSelectorCurrency(node,campaignCurrency))}/>:sampleOnly
            ? <OwnerReferencePicker kind="currency" single label={promotionPreviewOwnerText(locale, "priceCurrency")} locale={locale} value={node.currency ? [node.currency] : []} options={previewOfferSelectorOptions("currency", locale)} onChange={(rows) => onChange({ ...node, currency: rows[0] ?? null })} />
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
          label={promotionPreviewOwnerText(locale, labelsKeys[node.field])}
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
  const registry = useRegistryLocale();
  const runtime = usePromotionPartnerRuntime();
  const campaignCurrency=usePreviewCampaignCurrency();
  const currentCount = ownerSelectorStats(value).count;
  // Only the design preview supports the historical variant attribute selector.
  // Preserve the original refs without resolving them into a different field or allowing edits.
  if (runtime.kind === "operational" && (type === "variant" || ownerSelectorHasAttribute(value))) {
    return <div className="space-y-2">
      <p role="alert" className="text-sm text-muted">{promotionPreviewOwnerText(locale, "operationalMappingIssues")}</p>
      <p className="text-sm">{ownerSelectorSummary(value, locale)}</p>
    </div>;
  }
  const appValue = selectorToAppGroup(value);

  return (
    <div className="min-w-0" data-testid="promotion-owner-dynamic-selector">
      <AppConditionBuilder<SelectorLeaf>
        value={appValue}
        onChange={(next) => onChange(appGroupToSelector(next))}
        locale={legacyResourceLocaleForCulture(locale)}
        culture={registry.locale.culture}
        direction={registry.locale.direction}
        testId="promotion-offer-filter"
        maxDepth={maxDepth}
        maxNodes={currentCount + remaining}
        createGroupId={() => nextSelectorId(value)}
        renderConditionLabel={(node) => promotionPreviewOwnerText(locale, labelsKeys[node.field])}
        renderConditionOperator={({ value: node, onChange: update, disabled }) => node.field === "currency" && campaignCurrency !== undefined ? null : (
          <OwnerOperatorSelect value={node.operator} options={node.field === "salePrice" ? NUMERIC_OPERATORS : SELECTION_OPERATORS}
            locale={locale} disabled={disabled} onChange={operator => update({ ...node, operator, refs: ownerIsSingle(operator) ? node.refs.slice(0, 1) : node.refs,
              to: node.field === "salePrice" && operator !== "between" ? "" : node.to })} />
        )}
        renderConditionEditor={({ value: node, onChange: update }) => (
          <SelectorLeafEditor
            node={node}
            locale={locale}
            sampleOnly={sampleOnly}
            onChange={update}
          />
        )}
        renderAddCondition={({ onAdd, disabled }) => (
          <label className="grid min-w-0 gap-1 text-sm">
            <span>{promotionPreviewOwnerText(locale, "addAFilter")}</span>
            <Select
              value=""
              disabled={disabled}
              onChange={(event) => {
                const field = event.target.value as SelectorField | "";
                if (!field || (campaignCurrency !== undefined && field === "currency")) return;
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
              <option value="">{promotionPreviewOwnerText(locale, "chooseAnAttribute")}</option>
              {ownerSelectorFields(type).filter(field => campaignCurrency === undefined || field !== "currency").map((field) => (
                <option key={field} value={field}>{promotionPreviewOwnerText(locale, labelsKeys[field])}</option>
              ))}
            </Select>
          </label>
        )}
        labels={{
          all: promotionPreviewOwnerText(locale, "allOfTheseFilters"),
          allShort: promotionPreviewOwnerText(locale, "all"),
          any: promotionPreviewOwnerText(locale, "anyOfTheseFilters"),
          anyShort: promotionPreviewOwnerText(locale, "any"),
          not: promotionPreviewOwnerText(locale, "invertedResult"),
          notToggle: promotionPreviewOwnerText(locale, "invertResult"),
          condition: promotionPreviewOwnerText(locale, "filter"),
          addGroup: promotionPreviewOwnerText(locale, "addSet"),
          removeGroup: promotionPreviewOwnerText(locale, "removeSet"),
          removeCondition: promotionPreviewOwnerText(locale, "removeFilter"),
          emptyGroupTitle: promotionPreviewOwnerText(locale, "noFiltersAddedYet"),
          emptyGroupHint: promotionPreviewOwnerText(locale, "chooseAFilterFieldToAddIts"),
          connectorAll: promotionPreviewOwnerText(locale, "and"),
          connectorAny: promotionPreviewOwnerText(locale, "or"),
          limitReached: promotionPreviewOwnerText(locale, "theFilterCountOrNestingLimitHas"),
          itemCount: (count) => count.toLocaleString(previewCulture(locale)) + (promotionPreviewOwnerText(locale, "items")),
        }}
      />
    </div>
  );
}
