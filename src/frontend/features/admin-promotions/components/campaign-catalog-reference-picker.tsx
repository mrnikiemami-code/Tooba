"use client";

import { useCallback, useMemo, useState } from "react";
import type { GridServerQuery } from "../../../design-system/data-grid/types.ts";
import { AppGridSelectionDialog, Button } from "../../../design-system";
import type { GridColumnDef } from "../../../design-system/data-grid/types.ts";
import { promotionReferenceMessagesFor } from "../../../lib/i18n/messages.ts";
import { partnerReferenceMessagesFor } from "../../../lib/i18n/partner-reference-messages.ts";
import { useRegistryLocale } from "../../../lib/i18n/locale-context.tsx";
import {
  loadPromotionReferencePage, PROMOTION_REFERENCE_PAGE_SIZE,
  type PromotionPagedReferenceKind, type PromotionReferenceRow,
} from "../api/condition-reference-api.ts";

export type CampaignCatalogReferencePickerProps = {
  kind: PromotionPagedReferenceKind;
  title?: string;
  single?: boolean;
  maximum?: number;
  existingIds?: ReadonlySet<string>;
  disabled?: boolean;
  onConfirm: (rows: PromotionReferenceRow[]) => void;
  onClose: () => void;
};

/** Central AppGridSelectionDialog adapter over the real Catalog/Party/Offer reference APIs. */
export function CampaignCatalogReferencePicker(props: CampaignCatalogReferencePickerProps) {
  const { kind, title, single = false, maximum = single ? 1 : 20, existingIds, disabled = false, onConfirm, onClose } = props;
  const { locale } = useRegistryLocale();
  const m = promotionReferenceMessagesFor(locale.culture);
  const copy = partnerReferenceMessagesFor(locale.culture);
  const [failed, setFailed] = useState(false);
  const queryAdapter = useCallback(async (q: GridServerQuery) => {
    if (q.pageSize !== PROMOTION_REFERENCE_PAGE_SIZE || Object.keys(q.filters ?? {}).length
        || q.advancedFilter?.conditions.length) throw new Error(m.refInvalidPage);
    try {
      setFailed(false);
      return await loadPromotionReferencePage(kind, q.search ?? "", q.page);
    } catch (error) {
      setFailed(true);
      throw error;
    }
  }, [kind, m.refInvalidPage]);
  const columns = useMemo<GridColumnDef<PromotionReferenceRow>[]>(() => [{
    id: "label", header: m.refColumn, accessor: row => row.label, width: 440, minWidth: 160,
    sortable: false, filterable: false, hideable: false, resizable: false, reorderable: false,
  }], [m.refColumn]);
  const allowed = (ids: readonly string[]) => ids.length > 0 && ids.length <= maximum
    && new Set(ids).size === ids.length && ids.every(id => !existingIds?.has(id.toLowerCase()));
  const confirm = (rows: readonly PromotionReferenceRow[]) => {
    if (disabled || !allowed(rows.map(row => row.id.toLowerCase()))) return;
    onConfirm([...rows]);
  };
  const titleText = title ?? (kind === "bundle" ? copy.contractBundlePickerTitle : copy.contractProductPickerTitle);
  if (failed) return <div role="alert" className="space-y-2"><p>{m.refLoadFailed}</p>
    <Button type="button" tone="ghost" onClick={onClose}>{m.refCancel}</Button></div>;
  return <div className="min-w-0 space-y-2" data-testid={"catalog-reference-picker-" + kind}>
    <AppGridSelectionDialog<PromotionReferenceRow>
      open={!disabled}
      onClose={onClose}
      onConfirm={rows => confirm(rows)}
      title={titleText}
      description={copy.contractReferencePickerDescription}
      columns={columns}
      queryAdapter={queryAdapter}
      direction={locale.direction}
      culture={locale.culture}
      locale={locale.languageId === "fa" ? "fa" : "en"}
      gridId={"promotion.catalog-reference." + kind}
      testId={"catalog-reference-grid-" + kind}
      allLabel={m.refAll}
      selectedLabel={m.refSelected}
      confirmLabel={m.refConfirm}
      cancelLabel={m.refCancel}
      emptyLabel={m.refEmpty}
      clearLabel={m.refClear}
      rowNoun={{ fa: m.refRowNoun, en: m.refRowNoun }}
      pickerOptions={{ pageSize: PROMOTION_REFERENCE_PAGE_SIZE, single, searchDebounceMs: 300 }}
      validateSelection={rows => allowed(rows.map(row => row.id.toLowerCase())) ? null : m.refFix}
      boundedMatching={maximum > 1 ? {
        maximum,
        label: copy.contractReferenceSelectAllMatching,
        limitLabel: m.refRefineSearch,
        errorLabel: m.refLoadFailed,
        read: async (query, total) => {
          const collected: PromotionReferenceRow[] = [];
          for (let page = 1; page <= Math.ceil(total / PROMOTION_REFERENCE_PAGE_SIZE); page++) {
            const result = await queryAdapter({ ...query, page, pageSize: PROMOTION_REFERENCE_PAGE_SIZE });
            if (result.total !== total) throw new Error("reference-count-changed");
            collected.push(...result.rows);
          }
          if (collected.length !== total || new Set(collected.map(row => row.id)).size !== total) {
            throw new Error("reference-count-changed");
          }
          return collected.filter(row => !existingIds?.has(row.id.toLowerCase()));
        },
      } : undefined}
    />
  </div>;
}
