"use client";

import { useCallback, useMemo, useState } from "react";
import { AppGridSelectionDialog, Badge, Button } from "../../../../design-system";
import type { GridColumnDef, GridServerQuery } from "../../../../design-system/data-grid/types";
import { useLocale, useRegistryLocale } from "../../../../lib/i18n/locale-context";
import { OwnerDynamicSelector } from "./preview-owner-dynamic-selector.tsx";
import { previewOfferRows } from "./preview-owner-offer-fixtures.ts";
import type { OwnerCondition, OwnerOperator, OwnerRef } from "./preview-owner-conditions.ts";

type Props = {
  value: OwnerCondition;
  locale: "fa" | "en";
  maxDepth: number;
  remaining: number;
  onChange: (value: OwnerCondition) => void;
};

const DIRECT_OPERATORS: readonly {
  value: Extract<OwnerOperator, "any" | "all" | "none">;
  fa: string;
  en: string;
  helpFa: string;
  helpEn: string;
}[] = [
  {
    value: "any",
    fa: "شامل یکی از",
    en: "Includes any",
    helpFa: "وجود حداقل یکی از پیشنهادهای انتخاب‌شده در سبد کافی است.",
    helpEn: "At least one selected Offer must be present in the cart.",
  },
  {
    value: "all",
    fa: "شامل همه",
    en: "Includes all",
    helpFa: "تمام پیشنهادهای انتخاب‌شده باید در سبد وجود داشته باشند.",
    helpEn: "Every selected Offer must be present in the cart.",
  },
  {
    value: "none",
    fa: "شامل هیچ‌کدام",
    en: "Includes none",
    helpFa: "وجود هرکدام از پیشنهادهای انتخاب‌شده، شرط را رد می‌کند.",
    helpEn: "The presence of any selected Offer makes the condition false.",
  },
];

export function PreviewOwnerOfferSelector({ value, locale, maxDepth, remaining, onChange }: Props) {
  const fa = locale === "fa";
  const registry = useRegistryLocale();
  const resourceLocale = useLocale();
  const { culture, direction } = registry.locale;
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
    ].some((value) => value.toLocaleLowerCase().includes(term)));
    const start = (query.page - 1) * query.pageSize;
    return { rows: filtered.slice(start, start + query.pageSize), total: filtered.length };
  }, [rows]);

  const selectedPageResolver = useCallback(async (selected: readonly (typeof rows)[number][]) => (
    selected.map((row) => rowsById.get(row.id) ?? row)
  ), [rowsById]);

  const setOperator = (operator: OwnerOperator) => onChange({ ...value, operator });
  const changeMode = (mode: "direct" | "dynamic") => onChange({
    ...value,
    mode,
    ...(mode === "dynamic" ? { operator: "any" as const } : {}),
  });

  return (
    <section className="min-w-0 space-y-4" data-testid="promotion-offer-condition-designer">
      <div className="grid min-w-0 gap-2 sm:grid-cols-2" role="group" aria-label={fa ? "حالت انتخاب پیشنهاد" : "Offer selection mode"}>
        <Button
          type="button"
          tone={value.mode === "direct" ? "primary" : "secondary"}
          aria-pressed={value.mode === "direct"}
          className="min-h-12 justify-start"
          onClick={() => changeMode("direct")}
          data-testid="promotion-offer-mode-direct"
        >
          <span className="text-start">
            <span className="block font-semibold">{fa ? "انتخاب مستقیم پیشنهادها" : "Direct Offer selection"}</span>
            <span className="mt-0.5 block text-[11px] font-normal opacity-80">{fa ? "انتخاب Offerهای مشخص از فهرست" : "Pick specific Offers from a list"}</span>
          </span>
        </Button>
        <Button
          type="button"
          tone={value.mode === "dynamic" ? "primary" : "secondary"}
          aria-pressed={value.mode === "dynamic"}
          className="min-h-12 justify-start"
          onClick={() => changeMode("dynamic")}
          data-testid="promotion-offer-mode-dynamic"
        >
          <span className="text-start">
            <span className="block font-semibold">{fa ? "انتخاب پویا با فیلتر" : "Dynamic filter selection"}</span>
            <span className="mt-0.5 block text-[11px] font-normal opacity-80">{fa ? "هر Offer مطابق شرط، خودکار مشمول می‌شود" : "Every matching Offer is included automatically"}</span>
          </span>
        </Button>
      </div>

      {value.mode === "direct" ? (
        <div className="min-w-0 space-y-3 rounded-xl border border-border bg-surface p-3 sm:p-4">
          <div className="flex flex-wrap items-center justify-between gap-2">
            <div>
              <h3 className="text-sm font-semibold">{fa ? "نحوه تطبیق پیشنهادهای انتخاب‌شده" : "How selected Offers are matched"}</h3>
              <p className="mt-1 text-xs text-muted">{fa ? "عملگر مشخص می‌کند حضور چند Offer برای برقرار شدن شرط لازم است." : "The operator defines how many selected Offers must be present."}</p>
            </div>
            <Badge tone="neutral">{fa ? "انتخاب مستقیم" : "Direct selection"}</Badge>
          </div>

          <div className="grid min-w-0 gap-2 md:grid-cols-3">
            {DIRECT_OPERATORS.map((item) => {
              const active = value.operator === item.value;
              return (
                <button
                  key={item.value}
                  type="button"
                  aria-pressed={active}
                  onClick={() => setOperator(item.value)}
                  className={"min-w-0 rounded-lg border p-3 text-start transition-colors " + (active ? "border-primary bg-primary/5 ring-1 ring-primary/30" : "border-border bg-surface hover:bg-secondary/50")}
                  data-testid={"promotion-offer-operator-" + item.value}
                >
                  <span className="flex items-center justify-between gap-2">
                    <span className="text-sm font-semibold">{fa ? item.fa : item.en}</span>
                    <span aria-hidden className={"flex size-5 shrink-0 items-center justify-center rounded-full border text-[10px] " + (active ? "border-primary bg-primary text-primary-foreground" : "border-border text-muted")}>{active ? "✓" : ""}</span>
                  </span>
                  <span className="mt-2 block text-xs leading-5 text-muted">{fa ? item.helpFa : item.helpEn}</span>
                </button>
              );
            })}
          </div>

          <div className="flex flex-wrap items-center justify-between gap-3 rounded-lg bg-secondary/40 p-3">
            <div className="min-w-0">
              <p className="text-sm font-semibold">{fa ? "پیشنهادهای انتخاب‌شده" : "Selected Offers"}</p>
              <p className="mt-1 text-xs text-muted">{fa ? "انتخاب‌ها به‌صورت فهرست صفحه‌بندی‌شده مدیریت می‌شوند؛ نه هزاران برچسب." : "Selections stay in a paged list—not thousands of tags."}</p>
            </div>
            <div className="flex items-center gap-2">
              <Badge tone={value.refs.length ? "success" : "neutral"}>{value.refs.length.toLocaleString(fa ? "fa-IR" : "en-US") + (fa ? " پیشنهاد" : " Offers")}</Badge>
              <Button type="button" onClick={() => setOpen(true)} data-testid="promotion-offer-open-picker">
                {fa ? "انتخاب پیشنهادها" : "Choose Offers"}
              </Button>
            </div>
          </div>

          {selectedRows.length ? (
            <div className="divide-y divide-border rounded-lg border border-border" data-testid="promotion-offer-selected-summary">
              {selectedRows.slice(0, 2).map((row) => (
                <div key={row.id} className="flex min-w-0 flex-wrap items-center justify-between gap-2 px-3 py-2">
                  <div className="min-w-0">
                    <p className="truncate text-sm font-medium">{row.productTitle}</p>
                    <p className="truncate text-xs text-muted">{row.variantLabel} · {row.sellerName} · {row.sellerSku}</p>
                  </div>
                  <span className="shrink-0 text-xs text-muted">{row.priceLabel}</span>
                </div>
              ))}
              {selectedRows.length > 2 ? <p className="px-3 py-2 text-xs text-muted">{fa ? "و " + (selectedRows.length - 2).toLocaleString("fa-IR") + " پیشنهاد دیگر؛ برای مشاهده فهرست کامل باز کنید." : "And " + (selectedRows.length - 2).toLocaleString("en-US") + " more Offers; open the list to review all."}</p> : null}
            </div>
          ) : (
            <div className="rounded-lg border border-dashed border-border px-4 py-5 text-center">
              <p className="text-sm font-medium">{fa ? "هنوز پیشنهادی انتخاب نشده است" : "No Offer selected yet"}</p>
              <p className="mt-1 text-xs text-muted">{fa ? "برای جلوگیری از شرط خالی، حداقل یک Offer انتخاب کنید." : "Choose at least one Offer; an empty selection cannot grant eligibility."}</p>
            </div>
          )}
        </div>
      ) : (
        <div className="min-w-0 space-y-3 rounded-xl border border-border bg-surface p-3 sm:p-4">
          <div className="flex flex-wrap items-center justify-between gap-2">
            <div>
              <h3 className="text-sm font-semibold">{fa ? "فیلترهای پیشنهاد" : "Offer filters"}</h3>
              <p className="mt-1 text-xs text-muted">{fa ? "شرط‌ها با AND / OR / NOT ترکیب می‌شوند." : "Combine predicates with AND / OR / NOT."}</p>
            </div>
            <Badge tone="neutral">{fa ? "انتخاب پویا" : "Dynamic selection"}</Badge>
          </div>
          <div className="flex items-start gap-2 rounded-lg border border-info/30 bg-info/5 p-3" data-testid="promotion-offer-same-offer-note">
            <span aria-hidden className="mt-0.5 text-info">◎</span>
            <div className="min-w-0">
              <p className="text-sm font-semibold">{fa ? "همه شرط‌ها روی یک Offer سنجیده می‌شوند" : "All predicates are evaluated on the same Offer"}</p>
              <p className="mt-1 text-xs leading-5 text-muted">{fa ? "کالا، واریانت، فروشنده، بازار، ارز و قیمت باید متعلق به همان پیشنهاد باشند؛ ترکیب واقعیت‌های دو پیشنهاد مختلف مجاز نیست." : "Product, variant, seller, market, currency and price must belong to the same Offer. Facts from different Offers are never mixed."}</p>
            </div>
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
        {fa ? "فهرست و فیلترهای این انتخابگر دادهٔ نمونهٔ محلی هستند؛ خود انتخابگر هیچ API یا دیتابیسی را فراخوانی نمی‌کند." : "This selector uses local sample data; the selector itself makes no API or database calls."}
      </p>

      {open ? (
        <AppGridSelectionDialog
          open={open}
          onClose={() => setOpen(false)}
          title={fa ? "انتخاب پیشنهادهای فروش" : "Select sales Offers"}
          description={fa ? "جستجو بر اساس کالا، واریانت، فروشنده یا کد فروشنده؛ انتخاب گروهی در چند صفحه حفظ می‌شود." : "Search by product, variant, seller or seller SKU; multi-selection is retained across pages."}
          columns={columns}
          queryAdapter={queryAdapter}
          initialSelected={selectedRows}
          locale={resourceLocale}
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
          pickerOptions={{ pageSize: 8, single: false, searchDebounceMs: 250 }}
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
