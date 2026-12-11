"use client";

import { useCallback, useMemo, useState } from "react";
import { AppConditionOperator, AppGridSelectionDialog, Button } from "../../../../design-system";
import type { GridColumnDef, GridServerQuery } from "../../../../design-system/data-grid/types";
import { OwnerDynamicSelector } from "./preview-owner-dynamic-selector.tsx";
import { previewOfferRows } from "./preview-owner-offer-fixtures.ts";
import type { OwnerCondition, OwnerOperator, OwnerRef } from "./preview-owner-conditions.ts";

type Props = {
  value: OwnerCondition;
  locale: "fa" | "en";
  maxDepth: number;
  remaining: number;
  onChange: (value: OwnerCondition) => void;
  operatorInHeader?: boolean;
};

type DirectOperator = Extract<OwnerOperator, "any" | "all" | "none">;

const DIRECT_OPERATORS: readonly { value: DirectOperator; fa: string; en: string }[] = [
  { value: "any", fa: "حداقل یک Offer در سبد باشد", en: "At least one selected Offer is in the cart" },
  { value: "all", fa: "همه Offerها در سبد باشند", en: "All selected Offers are in the cart" },
  { value: "none", fa: "هیچ‌یک در سبد نباشد", en: "None of the selected Offers are in the cart" },
];

export function OwnerOfferMatchOperator({ value, locale, onChange, disabled }: Pick<Props, "value" | "locale" | "onChange"> & {disabled?: boolean}) {
  return <AppConditionOperator label={locale === "fa" ? "نحوه تطبیق در سبد خرید" : "How Offers match the cart"}
    value={value.operator as DirectOperator} options={DIRECT_OPERATORS.map(item => ({value:item.value, label:locale === "fa" ? item.fa : item.en}))}
    onChange={operator => onChange({...value,operator})} disabled={disabled} testId="promotion-offer-match-mode"/>;
}

export function PreviewOwnerOfferSelector({ value, locale, maxDepth, remaining, onChange, operatorInHeader = false }: Props) {
  const fa = locale === "fa";
  const culture = fa ? "fa-IR" : "en-US";
  const direction = fa ? "rtl" : "ltr";
  const [open, setOpen] = useState(false);
  const rows = useMemo(() => previewOfferRows(locale), [locale]);
  const rowsById = useMemo(() => new Map(rows.map((row) => [row.id, row])), [rows]);
  const selectedRows = useMemo(
    () => value.refs.map((ref) => rowsById.get(ref.id) ?? {
      id: ref.id,
      label: ref.label,
      source: ref.source,
      productTitle: ref.label,
      variantLabel: "—",
      sellerName: "—",
      sellerSku: ref.id,
      marketLabel: "—",
      priceLabel: "—",
      statusLabel: fa ? "نمونه قدیمی" : "Legacy sample",
    }),
    [value.refs, rowsById, fa],
  );

  const columns = useMemo<GridColumnDef<(typeof rows)[number]>[]>(() => [
    { id: "productTitle", header: fa ? "کالا" : "Product", accessor: (row) => row.productTitle, width: 210, minWidth: 150, sortable: false, filterable: false, resizable: false, reorderable: false, hideable: false },
    { id: "variantLabel", header: fa ? "واریانت" : "Variant", accessor: (row) => row.variantLabel, width: 150, minWidth: 110, sortable: false, filterable: false, resizable: false, reorderable: false, hideable: false },
    { id: "sellerName", header: fa ? "فروشنده" : "Seller", accessor: (row) => row.sellerName, width: 145, minWidth: 110, sortable: false, filterable: false, resizable: false, reorderable: false, hideable: false },
    { id: "sellerSku", header: fa ? "کد فروشنده" : "Seller SKU", accessor: (row) => row.sellerSku, width: 130, minWidth: 105, sortable: false, filterable: false, resizable: false, reorderable: false, hideable: false },
    { id: "priceLabel", header: fa ? "قیمت نمونه" : "Sample price", accessor: (row) => row.priceLabel, width: 145, minWidth: 115, sortable: false, filterable: false, resizable: false, reorderable: false, hideable: false },
    { id: "marketLabel", header: fa ? "بازار" : "Market", accessor: (row) => row.marketLabel, width: 145, minWidth: 115, sortable: false, filterable: false, resizable: false, reorderable: false, hideable: false },
    { id: "statusLabel", header: fa ? "وضعیت" : "Status", accessor: (row) => row.statusLabel, width: 95, minWidth: 80, sortable: false, filterable: false, resizable: false, reorderable: false, hideable: false },
  ], [fa]);

  const queryAdapter = useCallback(async (query: GridServerQuery) => {
    const term = (query.search ?? "").trim().toLocaleLowerCase();
    const filtered = rows.filter((row) => [
      row.productTitle, row.variantLabel, row.sellerName, row.sellerSku, row.marketLabel, row.priceLabel,
    ].some((item) => item.toLocaleLowerCase().includes(term)));
    const start = (query.page - 1) * query.pageSize;
    return { rows: filtered.slice(start, start + query.pageSize), total: filtered.length };
  }, [rows]);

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
      <div className="inline-flex max-w-full flex-wrap gap-1 rounded-lg border border-border bg-secondary/40 p-1" role="tablist" aria-label={fa ? "روش انتخاب پیشنهاد" : "Offer selection method"}>
        <Button
          type="button"
          role="tab"
          aria-selected={value.mode === "direct"}
          tone={value.mode === "direct" ? "primary" : "ghost"}
          className="min-h-9 rounded-md px-3 text-xs"
          onClick={() => changeMode("direct")}
          data-testid="promotion-offer-mode-direct"
        >
          {fa ? "انتخاب از فهرست" : "Choose from list"}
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
          {fa ? "فیلتر خودکار" : "Automatic filters"}
        </Button>
      </div>

      {value.mode === "direct" ? (
        <div className="min-w-0 space-y-3 rounded-xl border border-border bg-surface p-3 sm:p-4">
          <div className={operatorInHeader ? "grid min-w-0" : "grid min-w-0 gap-3 sm:grid-cols-[minmax(0,0.9fr)_minmax(0,1.1fr)] sm:items-end"}>
            {!operatorInHeader && <OwnerOfferMatchOperator value={value} locale={locale} onChange={onChange}/>}
            <div className="flex min-w-0 flex-wrap items-center justify-between gap-3 rounded-lg bg-secondary/40 p-3">
              <div className="flex min-w-0 items-center gap-3">
                <span className="text-2xl font-bold tabular-nums">{value.refs.length.toLocaleString(culture)}</span>
                <span className="text-sm text-muted">{fa ? "پیشنهاد انتخاب‌شده" : "selected Offers"}</span>
              </div>
              <Button type="button" onClick={() => setOpen(true)} data-testid="promotion-offer-open-picker">
                {fa ? "مدیریت انتخاب‌ها" : "Manage selection"}
              </Button>
            </div>
          </div>
          {value.refs.length === 0 ? (
            <p className="rounded-lg border border-dashed border-border px-3 py-3 text-center text-sm text-muted">
              {fa ? "برای شروع، پیشنهادهای موردنظر را از جدول انتخاب کنید." : "Start by choosing the required Offers from the grid."}
            </p>
          ) : null}
        </div>
      ) : (
        <div className="min-w-0 space-y-3 rounded-xl border border-border bg-surface p-3 sm:p-4">
          <div className="flex flex-wrap items-center gap-2">
            <p className="text-sm font-semibold">{fa ? "پیشنهادهایی که با این فیلترها مطابقت دارند" : "Offers matching these filters"}</p>
            <span className="ms-auto text-xs text-muted">{fa ? "هر فیلتر روی همان Offer بررسی می‌شود." : "Each filter is evaluated on the same Offer."}</span>
          </div>
          <OwnerDynamicSelector
            value={value.selector}
            type="offer"
            locale={locale}
            maxDepth={maxDepth}
            remaining={remaining}
            sampleOnly
            onChange={(selector) => onChange({ ...value, selector })}
          />
        </div>
      )}

      <p className="text-[11px] text-muted" data-testid="promotion-offer-sample-note">
        {fa ? "پیش‌نمایش با داده نمونه است؛ چیزی ذخیره نمی‌شود." : "Sample-data preview; nothing is saved."}
      </p>

      {open ? (
        <AppGridSelectionDialog
          open={open}
          onClose={() => setOpen(false)}
          title={fa ? "انتخاب پیشنهادهای فروش" : "Select sales Offers"}
          description={fa ? "پیشنهادها را جستجو کنید، در صفحه‌های مختلف انتخاب کنید و فهرست انتخاب‌شده‌ها را در همین پنجره ببینید." : "Search Offers, select across pages, and review the selected list in this dialog."}
          columns={columns}
          queryAdapter={queryAdapter}
          initialSelected={selectedRows}
          locale={locale}
          direction={direction}
          culture={culture}
          gridId="promotion-condition-offer-selector"
          testId="promotion-condition-offer-selector"
          allLabel={fa ? "همه پیشنهادها" : "All Offers"}
          selectedLabel={fa ? "انتخاب‌شده‌ها" : "Selected"}
          confirmLabel={fa ? "تأیید انتخاب" : "Confirm selection"}
          cancelLabel={fa ? "انصراف" : "Cancel"}
          emptyLabel={fa ? "پیشنهادی انتخاب نشده است." : "No Offer has been selected."}
          clearLabel={fa ? "پاک‌کردن انتخاب‌ها" : "Clear selection"}
          rowNoun={{ fa: "پیشنهاد", en: "Offers" }}
          pickerOptions={{ pageSize: 20, single: false, searchDebounceMs: 250 }}
          selectedPageResolver={selectedPageResolver}
          validateSelection={(selected) => selected.length === 0
            ? (fa ? "حداقل یک پیشنهاد انتخاب کنید." : "Select at least one Offer.")
            : selected.some((row) => row.source !== "sample")
              ? (fa ? "یکی از پیشنهادهای نمونه معتبر نیست؛ دوباره انتخاب کنید." : "A sample Offer is invalid; select it again.")
              : null}
          onConfirm={(selected) => {
            const refs: OwnerRef[] = selected.map((row) => ({ id: row.id, label: row.label, source: "sample" }));
            onChange({ ...value, refs });
            setOpen(false);
          }}
        />
      ) : null}
    </section>
  );
}
