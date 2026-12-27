"use client";

/**
 * TOOBA-PROMOTION-P0 — فهرست فشردهٔ کمپین‌ها (پیش‌نمایش طراحی).
 *
 * از همان AppDataGrid موجود استفاده می‌کند: جستجو، فیلتر، مرتب‌سازی و صفحه‌بندی با آداپتور
 * fixture محدود. عملیات سطر استاندارد است؛ تغییر وضعیت فقط در حافظهٔ پیش‌نمایش است و
 * حذف واقعی وجود ندارد.
 */

import { useApprovedCatalog } from "./catalog-context.tsx";
import type { ApprovedCatalogSnapshot } from "./catalog-snapshot.ts";
import { legacyResourceLocaleForCulture } from "../../../lib/i18n/locale.ts";
import { promotionPreviewOwnerText } from "../../../lib/i18n/promotion-preview-owner-messages.ts";
import { useMemo, useState } from "react";
import { useSellerDisplayNames } from "./preview-item-scope-resolution.ts";
import { isItemScopeGuid } from "../api/item-scope-api.ts";
import { promotionPreviewMessagesFor } from "../../../lib/i18n/promotion-preview-messages.ts";
import { useRegistryLocale } from "../../../lib/i18n/locale-context.tsx";
import { Copy, Eye, Pause, Pencil, Play, Trash2 } from "lucide-react";
import { AppDataGrid, Badge, Button, createClientGridQueryAdapter, useLegacyAdminGridDirectProps } from "../../../design-system";
import { AppGridRowActionsCell, widthForActionSlots } from "../../../design-system/app-data-grid";
import type { SavedViewStore } from "../../../design-system/data-grid";
import type { GridColumnDef, GridServerQuery } from "../../../design-system/data-grid/types";
import {
  PREVIEW_CAMPAIGN_STATUSES,
  previewLocaleLanguageId,
  previewPattern,
  previewScopeModeOf,
  previewTextFor,
  previewRegistryCampaignName,
  type PreviewCampaignListRow,
  type PreviewCampaignStatus,
  type PreviewLocale,
} from "./preview-model.ts";
import { formatPreviewDate, formatPreviewDateRange, formatPreviewMoney, previewOptionLabel, previewStatusLabel, previewStatusTone, type PreviewMessages } from "./preview-i18n.ts";

function ownerLabel(campaign: PreviewCampaignListRow, locale: PreviewLocale, messages: PreviewMessages,
  catalog: ApprovedCatalogSnapshot, operational: boolean, resolved: Readonly<Record<string, string>>): string {
  const sellerId = campaign.ownerSellerId;
  const copy = promotionPreviewMessagesFor(locale);
  if (!sellerId) return operational ? copy.fundingPayerPlatform : messages.listOwnerAll;
  if (operational) return resolved[sellerId] ?? copy.basicSellerOwner;
  const seller = catalog.PREVIEW_SELLERS.find((row) => row.id === sellerId);
  return seller ? previewOptionLabel(seller.labels, locale) : copy.basicSellerOwner;
}

function scopeLabel(campaign: PreviewCampaignListRow, messages: PreviewMessages): string {
  if (!campaign.qualifyingScope) return messages.scopeSummaryNone;
  const mode = previewScopeModeOf(campaign.qualifyingScope.selector);
  return mode === "all" ? messages.scopeSummaryAll : mode === "filter" ? messages.scopeSummaryFilter : messages.scopeSummaryDirect;
}

const CAMPAIGN_DEFAULT_QUERY: GridServerQuery = { page: 1, pageSize: 20, sorts: [], filters: {} };
const CAMPAIGN_PICKER_OPTIONS = { pageSize: 20, searchDebounceMs: 250 };

export function PreviewCampaignList({
  campaigns,
  locale,
  messages,
  onView,
  onEdit,
  onDuplicate,
  onNew,
  onTemplates,
  onLifecycle,
  onDelete,
  operational = false,
  readListPage,
  readListQuery,
  listVersion,
  canCreate = true, scopeKey, busy = false, savedViewStore,
}: {
  campaigns: readonly PreviewCampaignListRow[];
  locale: PreviewLocale;
  messages: PreviewMessages;
  onView: (id: string) => void;
  onEdit: (id: string) => void;
  onDuplicate: (id: string) => void;
  onNew: () => void;
  onTemplates: () => void;
  onLifecycle: (id: string, status: PreviewCampaignStatus) => void;
  onDelete: (id: string) => void;
  operational?: boolean;
  readListPage?: (page: number) => Promise<{ rows: PreviewCampaignListRow[]; total: number }>;
  readListQuery?: (query: GridServerQuery) => Promise<{ rows: PreviewCampaignListRow[]; total: number }>;
  listVersion?: number;
  canCreate?: boolean; scopeKey?: string; busy?: boolean; savedViewStore?: SavedViewStore;
}) {
  const catalog = useApprovedCatalog();
  const lang = previewLocaleLanguageId(locale);
  const registry = useRegistryLocale();
  const [pageRows, setPageRows] = useState<PreviewCampaignListRow[]>([]);
  const sellerIds = useMemo(() => operational ? [...new Set(pageRows.map(row => row.ownerSellerId)
    .filter((id): id is string => isItemScopeGuid(id)))] : [], [pageRows, operational]);
  const sellerNames = useSellerDisplayNames(sellerIds, locale);

  const columns = useMemo<GridColumnDef<PreviewCampaignListRow>[]>(() => {
    const definitions: GridColumnDef<PreviewCampaignListRow>[] = [
    { id: "name", header: promotionPreviewOwnerText(locale, "campaign"), accessor: (row) => row.listDisplayName ?? (previewRegistryCampaignName(row.names, registry.locale, registry.languages) || row.contractName || ""), width: operational ? 300 : 210, minWidth: operational ? 260 : 150, ...(operational ? { flex: 3 } : {}), filterKind: "text" },
    { id: "owner", header: messages.ownerLabel, accessor: (row) => ownerLabel(row, locale, messages, catalog, operational, sellerNames), width: operational ? 200 : 160, minWidth: operational ? 190 : 120, ...(operational ? { flex: 2 } : {}), filterKind: "text" },
    {
      id: "status",
      header: messages.status,
      accessor: (row) => row.status,
      cell: (row) => <Badge tone={previewStatusTone(row.status)}>{previewStatusLabel(row.status, locale)}</Badge>,
      width: operational ? 140 : 120,
      minWidth: operational ? 140 : 100,
      filterKind: "status",
      enumOptions: PREVIEW_CAMPAIGN_STATUSES.filter(value => !operational || ["draft", "scheduled", "active", "expired"].includes(value))
        .map((value) => ({ value, label: previewStatusLabel(value, locale) })),
    },
    { id: "validity", header: messages.validity, accessor: (row) => row.validFrom, cell: (row) => (row.validFrom && row.validTo ? formatPreviewDateRange(row.validFrom, row.validTo, locale) : "—"), width: 200, minWidth: 140, filterable: false },
    { id: "scope", header: messages.listScopeColumn, accessor: (row) => scopeLabel(row, messages), cell: (row) => <span className="text-xs">{scopeLabel(row, messages)}</span>, width: 110, minWidth: 90, filterKind: "text" },
    {
      id: "pattern",
      header: promotionPreviewOwnerText(locale, "type"),
      accessor: (row) => {
        const pattern = row.patternId ? previewPattern(row.patternId) : undefined;
        return pattern ? previewTextFor(pattern.titles, lang) : promotionPreviewOwnerText(locale, "custom");
      },
      width: 130,
      minWidth: 100,
      filterKind: "text",
    },
    { id: "budget", header: messages.budget, accessor: (row) => row.limits.budgetMinor ?? "", cell: (row) => (row.limits.budgetMinor === null ? messages.noBudget : formatPreviewMoney(row.limits.budgetMinor, locale)), width: operational ? 235 : 140, minWidth: operational ? 210 : 110, ...(operational ? { flex: 2.5 } : {}), filterKind: "number" },
    {
      id: "actions",
      header: promotionPreviewOwnerText(locale, "actions"),
      accessor: () => "",
      cell: (row) => (
        <AppGridRowActionsCell
          row={row}
          compact
          actions={operational ? [
            { id: "view", label: messages.actionView, icon: Eye, disabled: () => busy, onClick: (target) => onView(target.id), testId: (target) => "promotion-preview-view-" + target.id },
            { id: "edit", label: row.status === "draft" ? messages.edit : promotionPreviewOwnerText(locale, "onlyDraftsAreEditable"), icon: Pencil, disabled: (target) => busy || target.status !== "draft", onClick: (target) => onEdit(target.id), testId: (target) => "promotion-preview-select-" + target.id },
          ] : [
            { id: "view", label: messages.actionView, icon: Eye, onClick: (target) => onView(target.id), testId: (target) => "promotion-preview-view-" + target.id },
            { id: "edit", label: row.status === "draft" ? messages.edit : promotionPreviewOwnerText(locale, "onlyDraftsAreEditable"), icon: Pencil, disabled: (target) => target.status !== "draft", onClick: (target) => onEdit(target.id), testId: (target) => "promotion-preview-select-" + target.id },
            { id: "duplicate", label: messages.duplicate, icon: Copy, onClick: (target) => onDuplicate(target.id) },
            { id: "pause", label: messages.actionPause, icon: Pause, visible: (target) => target.status === "active", onClick: (target) => onLifecycle(target.id, "paused") },
            { id: "resume", label: messages.actionResume, icon: Play, visible: (target) => target.status === "paused", onClick: (target) => onLifecycle(target.id, "active") },
            { id: "delete", label: messages.actionDelete, icon: Trash2, variant: "destructive", disabled: (target) => target.status !== "draft", confirm: (target) => (target.status === "draft" ? (promotionPreviewOwnerText(locale, "removeThisDraftFromPreviewMemory")) : false), onClick: (target) => onDelete(target.id) },
          ]}
        />
      ),
      ...(operational ? widthForActionSlots(2) : { width: 190, minWidth: 170 }),
      sticky: "end",
      sortable: false,
      filterable: false,
      exportable: false,
    },
    ];
    if (!operational) return definitions;
    // Party display names are resolved on the bounded page through its owning directory.
    // Owner scope is an authorized collection selector, not a local text filter.
    const scalar = definitions.filter(column => column.id !== "scope" && column.id !== "pattern");
    if (!readListQuery) return scalar.map(column => ({ ...column, sortable: false, filterable: false }));
    return scalar.flatMap((column): GridColumnDef<PreviewCampaignListRow>[] => {
      if (column.id === "validity") return [
        { id: "validFrom", header: messages.startLabel, accessor: row => row.validFrom,
          cell: row => row.validFrom ? formatPreviewDate(row.validFrom, locale) : "—",
          width: 155, minWidth: 145, filterKind: "date", sortable: true, filterable: true },
        { id: "validTo", header: messages.endLabel, accessor: row => row.validTo,
          cell: row => row.validTo ? formatPreviewDate(row.validTo, locale) : "—",
          width: 155, minWidth: 145, filterKind: "date", sortable: true, filterable: true },
      ];
      const supported = ["name", "status", "budget"].includes(column.id);
      return [{ ...column, sortable: supported, filterable: supported }];
    });
  }, [catalog, lang, locale, messages, registry.locale, registry.languages, onView, onEdit, onDuplicate, onLifecycle, onDelete, operational, sellerNames, busy, readListQuery]);

  const serverAdapter = useMemo(() => readListQuery ?? (readListPage
    ? (query: GridServerQuery) => {
        if (query.pageSize !== 20 || query.search || query.sorts.length || Object.keys(query.filters).length || query.advancedFilter?.conditions.length)
          return Promise.reject(new Error("unsupported-campaign-list-query"));
        return readListPage(query.page);
      }
    : undefined), [readListQuery, readListPage]);
  const clientAdapter = useMemo(() => createClientGridQueryAdapter(campaigns, columns), [campaigns, columns]);
  const queryAdapter = serverAdapter ?? clientAdapter;
  const props = useLegacyAdminGridDirectProps({ gridId: operational ? "grid.admin.campaigns.workspace" : "grid.preview.promotion.campaigns", columns, queryAdapter, savedViewStore, locale: legacyResourceLocaleForCulture(locale), direction: registry.locale.direction });

  return (
    <section className="min-w-0 space-y-3 overflow-hidden rounded-2xl border border-border bg-surface-elevated p-2 shadow-sm md:p-4" data-testid="promotion-preview-campaigns">
      <div className="flex flex-wrap items-center justify-between gap-2">
        {!operational ? <h2 className="text-base font-semibold">{messages.navCampaigns}</h2> : <div />}
        <div className="flex flex-wrap gap-2">
          {!operational ? <Button type="button" tone="secondary" onClick={onTemplates}>{promotionPreviewOwnerText(locale, "fromTemplate")}</Button> : null}
          {canCreate ? <Button type="button" onClick={onNew} disabled={busy} data-testid="promotion-preview-new">{promotionPreviewOwnerText(locale, operational ? "operationalNewCampaignName" : "newCampaign")}</Button> : null}
        </div>
      </div>
      {!operational ? <p className="text-xs text-muted">{promotionPreviewOwnerText(locale, "boundedSampleDataPressEnterToApply")}</p> : null}
      <AppDataGrid<PreviewCampaignListRow> {...props} dataScopeKey={scopeKey} onRowsChanged={setPageRows} pageSelectionOnly rowCountNoun={{ fa: "کمپین", en: "campaigns" }}
        {...(serverAdapter ? {
          exportHeaders: columns.filter(column => column.exportable !== false).map(column => column.header),
          getExportRow: (row: PreviewCampaignListRow) => [row.listDisplayName ?? (previewRegistryCampaignName(row.names, registry.locale, registry.languages) || row.contractName || ""), ownerLabel(row, locale, messages, catalog, operational, sellerNames), previewStatusLabel(row.status, locale), ...(readListQuery ? [row.validFrom ? formatPreviewDate(row.validFrom, locale) : "—", row.validTo ? formatPreviewDate(row.validTo, locale) : "—"] : [row.validFrom && row.validTo ? formatPreviewDateRange(row.validFrom, row.validTo, locale) : "—"]), row.limits.budgetMinor === null ? messages.noBudget : formatPreviewMoney(row.limits.budgetMinor, locale)],
          defaultQuery: CAMPAIGN_DEFAULT_QUERY,
          pickerOptions: CAMPAIGN_PICKER_OPTIONS,
          refreshToken: listVersion,
          capabilities: { search: Boolean(readListQuery), advancedFilter: Boolean(readListQuery), savedViews: Boolean(savedViewStore), csvExport: true, excelExport: true, rowSelection: false },
        } : {})} />
    </section>
  );
}
