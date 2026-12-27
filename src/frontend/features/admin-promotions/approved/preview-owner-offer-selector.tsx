"use client";

import { useApprovedCatalog } from "./catalog-context.tsx";
import { useRegistryLocale } from "../../../lib/i18n/locale-context.tsx";
import { legacyResourceLocaleForCulture } from "../../../lib/i18n/locale.ts";
import { promotionPreviewOwnerText } from "../../../lib/i18n/promotion-preview-owner-messages.ts";
import { useCallback, useMemo, useState } from "react";
import { AppConditionOperator, AppGridSelectionDialog, Button } from "../../../design-system";
import type { GridColumnDef, GridServerQuery } from "../../../design-system/data-grid/types";
import { OwnerDynamicSelector } from "./preview-owner-dynamic-selector.tsx";
import type { OwnerCondition, OwnerOperator, OwnerRef } from "./preview-owner-conditions.ts";

type Props = {
  value: OwnerCondition;
  locale: string;
  maxDepth: number;
  remaining: number;
  onChange: (value: OwnerCondition) => void;
  operatorInHeader?: boolean;
};

type DirectOperator = Extract<OwnerOperator, "any" | "all" | "none">;

const DIRECT_OPERATORS = [ { value: "any", key: "directOfferAny" }, { value: "all", key: "directOfferAll" }, { value: "none", key: "directOfferNone" } ] as const;

export function OwnerOfferMatchOperator({ value, locale, onChange, disabled }: Pick<Props, "value" | "locale" | "onChange"> & {disabled?: boolean}) {
  return <AppConditionOperator label={promotionPreviewOwnerText(locale, "howOffersMatchTheCart")}
    value={value.operator as DirectOperator} options={DIRECT_OPERATORS.map(item => ({value:item.value, label:promotionPreviewOwnerText(locale, item.key)}))}
    onChange={operator => onChange({...value,operator})} disabled={disabled} testId="promotion-offer-match-mode"/>;
}

export function PreviewOwnerOfferSelector({ value, locale, maxDepth, remaining, onChange, operatorInHeader = false }: Props) {
  const { operational: catalogOperational, previewOfferRows, queryOfferRows } = useApprovedCatalog();
  const registry = useRegistryLocale();
  const { culture, direction } = registry.locale;
  const [open, setOpen] = useState(false);
  const sampleOnly = !catalogOperational;
  const rows = useMemo(() => previewOfferRows(locale), [locale, previewOfferRows]);
  const rowsById = useMemo(() => new Map(rows.map((row) => [row.id, row])), [rows]);
  const selectedRows = useMemo(
    () => value.refs.map((ref) => rowsById.get(ref.id) ?? {
      id: ref.id,
      label: ref.label,
      source: ref.source,
      productTitle: ref.offer?.productTitle ?? "—",
      variantLabel: ref.offer?.variantLabel ?? "—",
      sellerName: ref.offer?.sellerLabel ?? "—",
      sellerSku: ref.offer?.sellerSku ?? "—",
      marketLabel: "—",
      priceLabel: "—",
      statusLabel: ref.source === "sample" ? promotionPreviewOwnerText(locale, "legacySample") : "—",
    }),
    [value.refs, rowsById, locale],
  );

  const columns = useMemo<GridColumnDef<(typeof rows)[number]>[]>(() => [
    { id: "productTitle", header: promotionPreviewOwnerText(locale, "product"), accessor: (row) => row.productTitle, width: 210, minWidth: 150, sortable: false, filterable: false, resizable: false, reorderable: false, hideable: false },
    { id: "variantLabel", header: promotionPreviewOwnerText(locale, "variant"), accessor: (row) => row.variantLabel, width: 150, minWidth: 110, sortable: false, filterable: false, resizable: false, reorderable: false, hideable: false },
    { id: "sellerName", header: promotionPreviewOwnerText(locale, "seller"), accessor: (row) => row.sellerName, width: 145, minWidth: 110, sortable: false, filterable: false, resizable: false, reorderable: false, hideable: false },
    { id: "sellerSku", header: promotionPreviewOwnerText(locale, "sellerSKU"), accessor: (row) => row.sellerSku, width: 130, minWidth: 105, sortable: false, filterable: false, resizable: false, reorderable: false, hideable: false },
    { id: "priceLabel", header: promotionPreviewOwnerText(locale, sampleOnly ? "samplePrice" : "referencePrice"), accessor: (row) => row.priceLabel, width: 145, minWidth: 115, sortable: false, filterable: false, resizable: false, reorderable: false, hideable: false },
    { id: "marketLabel", header: promotionPreviewOwnerText(locale, "market"), accessor: (row) => row.marketLabel, width: 145, minWidth: 115, sortable: false, filterable: false, resizable: false, reorderable: false, hideable: false },
    { id: "statusLabel", header: promotionPreviewOwnerText(locale, "status"), accessor: (row) => row.statusLabel, width: 95, minWidth: 80, sortable: false, filterable: false, resizable: false, reorderable: false, hideable: false },
  ], [locale, sampleOnly]);

  const queryAdapter = useCallback(async (query: GridServerQuery) => {
    if (!sampleOnly) return queryOfferRows(query.search ?? "", query.page, locale);
    const term = (query.search ?? "").trim().toLocaleLowerCase();
    const filtered = rows.filter((row) => [
      row.productTitle, row.variantLabel, row.sellerName, row.sellerSku, row.marketLabel, row.priceLabel,
    ].some((item) => item.toLocaleLowerCase().includes(term)));
    const start = (query.page - 1) * query.pageSize;
    return { rows: filtered.slice(start, start + query.pageSize), total: filtered.length };
  }, [rows, sampleOnly, locale, queryOfferRows]);

  const selectedPageResolver = useCallback(async (selected: readonly (typeof rows)[number][]) => (
    selected.map((row) => rowsById.get(row.id) ?? row)
  ), [rowsById]);

  const changeMode = (mode: "direct" | "dynamic") => onChange({
    ...value,
    mode,
    ...(mode === "dynamic" ? { operator: "any" as const } : {}),
  });

  return (
    <section className="min-w-0 space-y-3" data-testid="promotion-offer-condition-designer">
      <div className="inline-flex max-w-full flex-wrap gap-1 rounded-lg border border-border bg-secondary/40 p-1" role="tablist" aria-label={promotionPreviewOwnerText(locale, "offerSelectionMethod")}>
        <Button
          type="button"
          role="tab"
          aria-selected={value.mode === "direct"}
          tone={value.mode === "direct" ? "primary" : "ghost"}
          className="min-h-9 rounded-md px-3 text-xs"
          onClick={() => changeMode("direct")}
          data-testid="promotion-offer-mode-direct"
        >
          {promotionPreviewOwnerText(locale, "chooseFromList")}
        </Button>
        <Button
          type="button"
          role="tab"
          aria-selected={value.mode === "dynamic"}
          tone={value.mode === "dynamic" ? "primary" : "ghost"}
          className="min-h-9 rounded-md px-3 text-xs"
          onClick={() => changeMode("dynamic")}
          data-testid="promotion-offer-mode-dynamic"
        >
          {promotionPreviewOwnerText(locale, "automaticFilters")}
        </Button>
      </div>

      {value.mode === "direct" ? (
        <div className="min-w-0 space-y-3 rounded-xl border border-border bg-surface p-3 sm:p-4">
          <div className={operatorInHeader ? "grid min-w-0" : "grid min-w-0 gap-3 sm:grid-cols-[minmax(0,0.9fr)_minmax(0,1.1fr)] sm:items-end"}>
            {!operatorInHeader && <OwnerOfferMatchOperator value={value} locale={locale} onChange={onChange}/>}
            <div className="flex min-w-0 flex-wrap items-center justify-between gap-3 rounded-lg bg-secondary/40 p-3">
              <div className="flex min-w-0 items-center gap-3">
                <span className="text-2xl font-bold tabular-nums">{value.refs.length.toLocaleString(culture)}</span>
                <span className="text-sm text-muted">{promotionPreviewOwnerText(locale, "selectedOffers")}</span>
              </div>
              <Button type="button" onClick={() => setOpen(true)} data-testid="promotion-offer-open-picker">
                {promotionPreviewOwnerText(locale, "manageSelection")}
              </Button>
            </div>
          </div>
          {value.refs.length === 0 ? (
            <p className="rounded-lg border border-dashed border-border px-3 py-3 text-center text-sm text-muted">
              {promotionPreviewOwnerText(locale, "startByChoosingTheRequiredOffersFrom")}
            </p>
          ) : null}
        </div>
      ) : (
        <div className="min-w-0 space-y-3 rounded-xl border border-border bg-surface p-3 sm:p-4">
          <div className="flex flex-wrap items-center gap-2">
            <p className="text-sm font-semibold">{promotionPreviewOwnerText(locale, "offersMatchingTheseFilters")}</p>
            <span className="ms-auto text-xs text-muted">{promotionPreviewOwnerText(locale, "eachFilterIsEvaluatedOnTheSame")}</span>
          </div>
          <OwnerDynamicSelector
            value={value.selector}
            type="offer"
            locale={locale}
            maxDepth={maxDepth}
            remaining={remaining}
            sampleOnly={sampleOnly}
            onChange={(selector) => onChange({ ...value, selector })}
          />
        </div>
      )}

      {sampleOnly ? (
        <p className="text-[11px] text-muted" data-testid="promotion-offer-sample-note">
          {promotionPreviewOwnerText(locale, "sampleDataPreviewNothingIsSaved")}
        </p>
      ) : null}

      {open ? (
        <AppGridSelectionDialog
          open={open}
          onClose={() => setOpen(false)}
          title={promotionPreviewOwnerText(locale, "selectSalesOffers")}
          description={promotionPreviewOwnerText(locale, "searchOffersSelectAcrossPagesAndReview")}
          columns={columns}
          queryAdapter={queryAdapter}
          initialSelected={selectedRows}
          locale={legacyResourceLocaleForCulture(locale)}
          direction={direction}
          culture={culture}
          gridId="promotion-condition-offer-selector"
          testId="promotion-condition-offer-selector"
          allLabel={promotionPreviewOwnerText(locale, "allOffers")}
          selectedLabel={promotionPreviewOwnerText(locale, "selected")}
          confirmLabel={promotionPreviewOwnerText(locale, "confirmSelection")}
          cancelLabel={promotionPreviewOwnerText(locale, "cancel")}
          emptyLabel={promotionPreviewOwnerText(locale, "noOfferHasBeenSelected")}
          clearLabel={promotionPreviewOwnerText(locale, "clearSelection")}
          rowNoun={{ fa: "پیشنهاد", en: "Offers" }}
          pickerOptions={{ pageSize: 20, single: false, searchDebounceMs: 250 }}
          selectedPageResolver={selectedPageResolver}
          validateSelection={(selected) => selected.length === 0
            ? (promotionPreviewOwnerText(locale, "selectAtLeastOneOffer"))
            : selected.some((row) => row.source === "unavailable")
              ? (promotionPreviewOwnerText(locale, sampleOnly ? "aSampleOfferIsInvalidSelectIt" : "anOfferReferenceIsUnavailable"))
              : sampleOnly && selected.some((row) => row.source !== "sample")
                ? (promotionPreviewOwnerText(locale, "aSampleOfferIsInvalidSelectIt"))
                : !sampleOnly && selected.some((row) => row.source !== "reference")
                  ? (promotionPreviewOwnerText(locale, "anOfferReferenceIsUnavailable"))
                  : null}
          onConfirm={(selected) => {
            const refs: OwnerRef[] = selected.map((row) => ({
              id: row.id,
              label: row.label,
              source: sampleOnly ? "sample" : "reference",
            }));
            onChange({ ...value, refs });
            setOpen(false);
          }}
        />
      ) : null}
    </section>
  );
}
