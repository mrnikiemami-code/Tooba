"use client";

/**
 * TOOBA-PROMOTION-P0 — دامنهٔ شرط و دامنهٔ سود (پیش‌نمایش طراحی).
 *
 * دو بلوک مستقل:
 * - «کالاهای مشمول شرط» (qualifying)؛
 * - «کالاهای دریافت‌کنندهٔ پاداش» (benefit) که فقط با ارجاع صریح همان دامنهٔ شرط می‌شود.
 *
 * هر بلوک سه حالت دارد: همهٔ موارد مجاز / فیلتر نوع‌دار / انتخاب مستقیم. استثناها جدا و
 * مقدم‌اند. هیچ ورودی کاماسپریت یا شناسهٔ خام فنی وجود ندارد؛ گزینه‌ها از کاتالوگ نمونهٔ
 * محدود می‌آیند و برچسب «نمونه» دارند. انتخاب مستقیم snapshot منجمد است و همه/فیلتر پویا.
 */

import { Badge, Button, Card, Checkbox, Field, Select } from "../../../../design-system";
import {
  PREVIEW_SCALE,
  previewFieldMeta,
  previewOperatorsFor,
  previewScopeFromSelector,
  previewScopeIsDynamic,
  previewScopeModeOf,
  previewWalk,
  type PreviewCampaign,
  type PreviewCampaignScope,
  type PreviewConditionNode,
  type PreviewFactField,
  type PreviewLocale,
  type PreviewPredicateOperator,
  type PreviewScopeDefinition,
  type PreviewScopeMode,
} from "./preview-model.ts";
import {
  PREVIEW_BRANDS,
  PREVIEW_CATEGORIES,
  PREVIEW_OFFERS,
  PREVIEW_SELLERS,
  previewFieldOptions,
} from "./preview-fixtures.ts";
import { PreviewMultiChoice, previewChoiceOptions } from "./preview-choice.tsx";
import { previewFactLabel, previewOperatorLabel, previewOptionLabel, type PreviewMessages } from "./preview-i18n.ts";

type FilterField = PreviewFactField;
type FilterRow = {
  id: string;
  field: FilterField;
  operator: "in" | "notIn" | "eq" | "notEq";
  values: string[];
};

const FILTER_FIELDS: readonly FilterField[] = [
  "offerId",
  "categoryId",
  "brandId",
  "sellerPartyId",
  "market",
  "salesChannel",
  "customerSegment",
  "membershipTier",
  "paymentMethod",
  "couponCode",
];

const MODE_KEYS = {
  all: "scopeModeAll",
  filter: "scopeModeFilter",
  direct: "scopeModeDirect",
} as const satisfies Record<PreviewScopeMode, keyof PreviewMessages>;

const DIMENSION_KEYS = {
  offer: "targetOffer",
  category: "targetCategory",
  brand: "targetBrand",
  seller: "targetSeller",
} as const;

type DirectDimension = keyof typeof DIMENSION_KEYS;

const DIMENSION_ENTRIES = {
  offer: PREVIEW_OFFERS,
  category: PREVIEW_CATEGORIES,
  brand: PREVIEW_BRANDS,
  seller: PREVIEW_SELLERS,
} as const;

function rowsFromSelector(selector: PreviewScopeDefinition["selector"]): FilterRow[] {
  if (selector.kind !== "condition") return [];
  const rows: FilterRow[] = [];
  previewWalk(selector.tree, (node) => {
    if (node.kind !== "predicate") return;
    const values =
      node.value.kind === "set" ? node.value.values : node.value.kind === "enum" ? [node.value.value].filter(Boolean) : [];
    if (values.length === 0) return;
    rows.push({
      id: node.id,
      field: node.field,
      operator: node.operator === "notIn" || node.operator === "notEq" ? node.operator : node.operator === "in" || node.operator === "eq" ? node.operator : "in",
      values,
    });
  });
  return rows;
}

function selectorFromRows(rows: readonly FilterRow[]): PreviewScopeDefinition["selector"] {
  const children: PreviewConditionNode[] = rows.map((row) => {
    const meta = previewFieldMeta(row.field);
    return {
      kind: "predicate",
      id: row.id,
      field: row.field,
      operator: meta.valueType === "set" ? (row.operator === "notIn" ? "notIn" : "in") : row.operator === "notEq" ? "notEq" : "eq",
      value: meta.valueType === "set" ? { kind: "set", values: [...row.values] } : { kind: "enum", value: row.values[0] ?? "" },
    };
  });
  return { kind: "condition", tree: { kind: "group", id: "scope-filter", operator: "all", children } };
}

function estimateOf(definition: PreviewScopeDefinition): number {
  if (definition.selector.kind === "all" || definition.selector.kind === "condition") return PREVIEW_SCALE.distinctProducts;
  const count = definition.selector.ids.length;
  return count > 0 ? count : PREVIEW_SCALE.distinctProducts;
}

function ScopeBlock({
  title,
  hint,
  definition,
  locale,
  messages,
  onChange,
  testId,
}: {
  title: string;
  hint: string;
  definition: PreviewScopeDefinition | undefined;
  locale: PreviewLocale;
  messages: PreviewMessages;
  onChange: (definition: PreviewScopeDefinition) => void;
  testId: string;
}) {
  const fa = locale === "fa";
  const selector = definition?.selector ?? { kind: "all" as const };
  const exclusions = definition?.exclusions ?? [];
  const mode = previewScopeModeOf(selector);
  const dynamic = definition ? previewScopeIsDynamic(selector) : true;
  const rows = rowsFromSelector(selector);
  const dimension: DirectDimension = selector.kind === "category" || selector.kind === "brand" || selector.kind === "seller" ? selector.kind : "offer";

  const setMode = (next: PreviewScopeMode) => {
    if (next === "all") onChange(previewScopeFromSelector({ kind: "all" }, exclusions));
    if (next === "filter") onChange(previewScopeFromSelector(selectorFromRows(rows), exclusions));
    if (next === "direct") onChange(previewScopeFromSelector({ kind: "offer", ids: [] }, exclusions));
  };

  const setRows = (next: FilterRow[]) => onChange(previewScopeFromSelector(selectorFromRows(next), exclusions));

  const addRow = () => {
    const nextIndex = rows.reduce((max, row) => {
      const parsed = Number(row.id.replace(/\D+/g, ""));
      return Number.isFinite(parsed) ? Math.max(max, parsed) : max;
    }, 0) + 1;
    const field: FilterField = "categoryId";
    const meta = previewFieldMeta(field);
    const operator: FilterRow["operator"] = meta.valueType === "set" ? "in" : "eq";
    setRows([...rows, { id: `scope-f-${nextIndex}`, field, operator, values: [] }]);
  };

  const setExclusions = (next: string[]) => {
    if (!definition) onChange(previewScopeFromSelector({ kind: "all" }, next));
    else onChange({ ...definition, exclusions: next });
  };

  return (
    <Card className="!p-3" data-testid={testId}>
      <div className="flex flex-wrap items-start justify-between gap-2">
        <div className="min-w-0">
          <h3 className="text-sm font-black text-foreground">{title}</h3>
          <p className="mt-0.5 text-[11px] text-muted">{hint}</p>
        </div>
        <Badge tone={dynamic ? "info" : "neutral"}>{dynamic ? messages.scopeDynamic : messages.scopeFrozen}</Badge>
      </div>

      <div role="group" aria-label={messages.scopeModeLabel} className="mt-2 flex flex-wrap gap-1">
        {(Object.keys(MODE_KEYS) as PreviewScopeMode[]).map((option) => (
          <Button
            key={option}
            type="button"
            tone={mode === option ? "primary" : "secondary"}
            aria-pressed={mode === option}
            className="px-2 text-xs"
            onClick={() => setMode(option)}
            data-testid={`${testId}-mode-${option}`}
          >
            {messages[MODE_KEYS[option]]}
          </Button>
        ))}
      </div>
      <p className="mt-1 text-[11px] text-muted">{dynamic ? messages.scopeDynamicHint : messages.scopeFrozenHint}</p>

      {mode === "direct" ? (
        <div className="mt-2 grid gap-2">
          <Field id={`${testId}-dimension`} label={messages.scopeDirectDimension}>
            <Select
              value={dimension}
              onChange={(event) => {
                const next = event.target.value as DirectDimension;
                onChange(previewScopeFromSelector({ kind: next, ids: [] }, exclusions));
              }}
            >
              {(Object.keys(DIMENSION_KEYS) as DirectDimension[]).map((key) => (
                <option key={key} value={key}>
                  {messages[DIMENSION_KEYS[key]]}
                </option>
              ))}
            </Select>
          </Field>
          <div>
            <p className="mb-1 text-[11px] font-bold text-muted">{messages.scopeDirectValue}</p>
            <PreviewMultiChoice
              label={messages.scopeDirectValue}
              values={selector.kind === "offer" || selector.kind === "category" || selector.kind === "brand" || selector.kind === "seller" ? selector.ids : []}
              options={previewChoiceOptions(DIMENSION_ENTRIES[dimension], locale)}
              locale={locale}
              messages={messages}
              onChange={(ids) => onChange(previewScopeFromSelector({ kind: dimension, ids }, exclusions))}
              testId={`${testId}-direct`}
            />
          </div>
        </div>
      ) : null}

      {mode === "filter" ? (
        <div className="mt-2 space-y-2" data-testid={`${testId}-filter`}>
          <div className="flex items-center justify-between gap-2">
            <p className="text-[11px] font-bold text-muted">{messages.scopeFilterTitle}</p>
            <Button type="button" tone="secondary" className="px-2 text-[11px]" onClick={addRow}>
              {messages.scopeAddFilterRow}
            </Button>
          </div>
          {rows.length === 0 ? <p className="text-[11px] text-muted">{messages.scopeFilterEmpty}</p> : null}
          {rows.map((row) => {
            const meta = previewFieldMeta(row.field);
            const operators = previewOperatorsFor(row.field).filter(
              (operator) => operator === "in" || operator === "notIn" || operator === "eq" || operator === "notEq",
            );
            const options = previewFieldOptions(row.field);
            return (
              <div key={row.id} className="grid gap-1.5 rounded-lg border border-border p-2 sm:grid-cols-2">
                <Field id={`${testId}-${row.id}-field`} label={messages.scopeFilterField}>
                  <Select
                    value={row.field}
                    onChange={(event) => {
                      const field = event.target.value as FilterField;
                      const nextMeta = previewFieldMeta(field);
                      setRows(
                        rows.map((item) =>
                          item.id === row.id
                            ? { ...item, field, operator: nextMeta.valueType === "set" ? "in" : "eq", values: [] }
                            : item,
                        ),
                      );
                    }}
                  >
                    {FILTER_FIELDS.map((field) => (
                      <option key={field} value={field}>
                        {previewFactLabel(field, locale)}
                      </option>
                    ))}
                  </Select>
                </Field>
                <Field id={`${testId}-${row.id}-operator`} label={messages.scopeFilterOperator}>
                  <Select
                    value={row.operator}
                    onChange={(event) => {
                      const operator = event.target.value as FilterRow["operator"];
                      setRows(rows.map((item) => (item.id === row.id ? { ...item, operator } : item)));
                    }}
                  >
                    {operators.map((operator: PreviewPredicateOperator) => (
                      <option key={operator} value={operator}>
                        {previewOperatorLabel(operator, locale)}
                      </option>
                    ))}
                  </Select>
                </Field>
                <div className="sm:col-span-2">
                  {meta.valueType === "set" ? (
                    <PreviewMultiChoice
                      label={messages.scopeFilterValue}
                      values={row.values}
                      options={previewChoiceOptions(options, locale)}
                      locale={locale}
                      messages={messages}
                      onChange={(values) => setRows(rows.map((item) => (item.id === row.id ? { ...item, values } : item)))}
                      testId={`${testId}-${row.id}-value`}
                    />
                  ) : (
                    <Field id={`${testId}-${row.id}-enum`} label={messages.scopeFilterValue}>
                      <Select
                        value={row.values[0] ?? ""}
                        onChange={(event) => setRows(rows.map((item) => (item.id === row.id ? { ...item, values: event.target.value ? [event.target.value] : [] } : item)))}
                      >
                        <option value="">{messages.dash}</option>
                        {options.map((option) => (
                          <option key={option.id} value={option.id}>
                            {previewOptionLabel(option.labels, locale)}
                          </option>
                        ))}
                      </Select>
                    </Field>
                  )}
                </div>
                <div className="sm:col-span-2">
                  <Button type="button" tone="ghost" className="px-2 text-[11px] text-danger" onClick={() => setRows(rows.filter((item) => item.id !== row.id))}>
                    {messages.remove}
                  </Button>
                </div>
              </div>
            );
          })}
        </div>
      ) : null}

      <div className="mt-2 grid gap-2 sm:grid-cols-[1fr_auto]">
        <div>
          <p className="mb-1 text-[11px] font-bold text-muted">{messages.scopeExclusionsTitle}</p>
          <PreviewMultiChoice
            label={messages.scopeAddExclusion}
            values={exclusions}
            options={previewChoiceOptions(PREVIEW_OFFERS, locale)}
            locale={locale}
            messages={messages}
            onChange={setExclusions}
            testId={`${testId}-exclusions`}
          />
        </div>
        <div className="text-[11px] sm:text-end">
          <p className="font-bold text-muted">{messages.scopeEstimateLabel}</p>
          <p className="mt-1 tabular-nums text-foreground">
            {messages.scopeEstimateMock.replace("{count}", new Intl.NumberFormat(fa ? "fa-IR" : "en-US").format(estimateOf({ mode, selector, exclusions, dynamic })))}
          </p>
        </div>
      </div>
      {exclusions.length === 0 ? <p className="mt-1 text-[11px] text-muted">{messages.scopeNoExclusions}</p> : null}
      <p className="mt-1 text-[11px] text-muted">{messages.scopeExclusionsHint}</p>
    </Card>
  );
}

export function PreviewScope({
  campaign,
  locale,
  messages,
  onChangeScope,
  onChangeQualifying,
  onChangeBenefit,
}: {
  campaign: PreviewCampaign;
  locale: PreviewLocale;
  messages: PreviewMessages;
  onChangeScope: (scope: PreviewCampaignScope) => void;
  onChangeQualifying: (definition: PreviewScopeDefinition) => void;
  onChangeBenefit: (definition: PreviewScopeDefinition) => void;
}) {
  const fa = locale === "fa";
  const campaignScope = campaign.scope;
  const sellerValues = campaignScope?.sellerIds ?? [];
  const copyQualifying = () => {
    if (!campaign.qualifyingScope) return;
    onChangeBenefit({
      ...campaign.qualifyingScope,
      selector: { ...campaign.qualifyingScope.selector } as PreviewScopeDefinition["selector"],
      exclusions: [...campaign.qualifyingScope.exclusions],
    });
  };
  return (
    <section className="min-w-0 space-y-3" data-testid="promotion-preview-scope">
      <Card className="!p-3">
        <h3 className="text-sm font-black text-foreground">{messages.scopeTitle}</h3>
        <div className="mt-2 grid gap-2 sm:grid-cols-2">
          <div>
            <p className="mb-1 text-[11px] font-bold text-muted">{messages.scopeSellerIds}</p>
            <PreviewMultiChoice
              label={messages.scopeSellerIds}
              values={sellerValues}
              options={previewChoiceOptions(PREVIEW_SELLERS, locale)}
              locale={locale}
              messages={messages}
              onChange={(sellerIds) =>
                onChangeScope({
                  sellerScoped: sellerIds.length > 0,
                  sellerIds,
                  protectedFromOtherDiscounts: campaignScope?.protectedFromOtherDiscounts ?? false,
                  excludedOfferIds: campaignScope?.excludedOfferIds ?? [],
                })
              }
              testId="promotion-preview-scope-sellers"
            />
          </div>
          <div className="space-y-2">
            <Checkbox
              label={messages.scopeProtection}
              checked={campaignScope?.protectedFromOtherDiscounts ?? false}
              onChange={(event) =>
                onChangeScope({
                  sellerScoped: (campaignScope?.sellerIds.length ?? 0) > 0,
                  sellerIds: campaignScope?.sellerIds ?? [],
                  protectedFromOtherDiscounts: event.target.checked,
                  excludedOfferIds: campaignScope?.excludedOfferIds ?? [],
                })
              }
              data-testid="promotion-preview-scope-protection"
            />
            <p className="text-[11px] text-muted">{messages.scopeNote}</p>
          </div>
        </div>
      </Card>

      <div className="grid gap-3 lg:grid-cols-2">
        <ScopeBlock
          title={messages.scopeQualifyingTitle}
          hint={messages.scopeQualifyingHint}
          definition={campaign.qualifyingScope}
          locale={locale}
          messages={messages}
          onChange={onChangeQualifying}
          testId="promotion-preview-scope-qualifying"
        />
        <div className="space-y-2">
          <ScopeBlock
            title={messages.scopeBenefitTitle}
            hint={messages.scopeBenefitHint}
            definition={campaign.benefitScope}
            locale={locale}
            messages={messages}
            onChange={onChangeBenefit}
            testId="promotion-preview-scope-benefit"
          />
          <div className="flex flex-wrap items-center gap-2">
            <Button type="button" tone="secondary" className="px-2 text-xs" onClick={copyQualifying} disabled={!campaign.qualifyingScope}>
              {fa ? "استفاده از همان دامنهٔ شرط" : "Use the qualifying scope"}
            </Button>
            <span className="text-[11px] text-muted">{fa ? "ارجاع صریح؛ کپی مستقل" : "Explicit reference; independent copy"}</span>
          </div>
        </div>
      </div>
      <p className="text-[11px] text-muted">{messages.scopeSummaryDirect} · {messages.choiceMockNote}</p>
    </section>
  );
}
