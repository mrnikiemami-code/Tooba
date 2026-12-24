"use client";

import { useApprovedCatalog } from "./catalog-context.tsx";
import { useMemo } from "react";
import { AppGridSelectionDialog } from "../../../design-system";
import type { GridColumnDef, GridServerQuery } from "../../../design-system/data-grid/types";
import { useLocale, useRegistryLocale } from "../../../lib/i18n/locale-context.tsx";
import { resolveRegistryFixtureLabel } from "../../../lib/i18n/registry-locale-model.ts";
import { promotionPreviewMessagesFor } from "../../../lib/i18n/promotion-preview-messages.ts";
import { promotionSimulatorMessagesFor } from "../../../lib/i18n/promotion-simulator-messages.ts";
import { promotionReferenceMessagesFor } from "../../../lib/i18n/messages.ts";

type BasketPickerRow = { id: string; name: string; seller: string; price: number };

/** Design-only bounded sample source; selection UI is the same central grid dialog as other item selectors. */
export function PreviewSimulatorBasketPicker({ selectedIds, onClose, onConfirm }: {
  selectedIds: readonly string[];
  onClose: () => void;
  onConfirm: (ids: readonly string[]) => void;
}) {
  const { PREVIEW_OFFERS, PREVIEW_SELLERS } = useApprovedCatalog();
  const registry = useRegistryLocale();
  const locale = useLocale();
  const { culture, direction } = registry.locale;
  const m = promotionPreviewMessagesFor(culture);
  const s = promotionSimulatorMessagesFor(culture);
  const ref = promotionReferenceMessagesFor(culture);
  const rows = useMemo<BasketPickerRow[]>(() => PREVIEW_OFFERS.filter(offer => !selectedIds.includes(offer.id)).map(offer => ({
    id: offer.id,
    name: resolveRegistryFixtureLabel(offer.labels, registry, s.simUnknownValue),
    seller: resolveRegistryFixtureLabel(PREVIEW_SELLERS.find(seller => seller.id === offer.sellerPartyId)?.labels ?? {}, registry, s.simUnknownValue),
    price: offer.unitPriceMinor,
  })), [selectedIds, registry, s.simUnknownValue, PREVIEW_OFFERS, PREVIEW_SELLERS]);
  const fmt = new Intl.NumberFormat(culture);
  const columns: GridColumnDef<BasketPickerRow>[] = [
    { id: "name", header: s.lineOffer, accessor: row => row.name, width: 320, minWidth: 160, sortable: false, filterable: false, hideable: false, resizable: false, reorderable: false },
    { id: "seller", header: s.lineSeller, accessor: row => row.seller, width: 200, minWidth: 120, sortable: false, filterable: false, hideable: false, resizable: false, reorderable: false },
    { id: "price", header: s.linePrice, accessor: row => fmt.format(row.price), width: 160, minWidth: 100, sortable: false, filterable: false, hideable: false, resizable: false, reorderable: false },
  ];
  const queryAdapter = async (query: GridServerQuery) => {
    const term = (query.search ?? "").trim().toLocaleLowerCase(culture);
    const filtered = rows.filter(row => !term || [row.name, row.seller].some(value => value.toLocaleLowerCase(culture).includes(term)));
    const start = (query.page - 1) * query.pageSize;
    return { rows: filtered.slice(start, start + query.pageSize), total: filtered.length };
  };
  return <AppGridSelectionDialog<BasketPickerRow>
    open onClose={onClose} onConfirm={chosen => onConfirm(chosen.map(row => row.id))}
    title={s.simPickSample} description={s.simBasketSourceNote} columns={columns} queryAdapter={queryAdapter}
    locale={locale} culture={culture} direction={direction}
    gridId="promotion-simulator-basket-picker" testId="promotion-sim-basket-picker"
    allLabel={ref.refAll} selectedLabel={ref.refSelected} confirmLabel={ref.refConfirm}
    cancelLabel={ref.refCancel} emptyLabel={s.simEmpty} clearLabel={ref.refClear}
    rowNoun={{ fa: ref.refRowNoun, en: ref.refRowNoun }}
    pickerOptions={{ pageSize: 20, searchDebounceMs: 300 }}
  />;
}
