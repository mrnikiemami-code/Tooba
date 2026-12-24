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
import { useMemo } from "react";
import { useSellerDisplayNames } from "./preview-item-scope-resolution.ts";
import { isItemScopeGuid } from "../api/item-scope-api.ts";
import { promotionPreviewMessagesFor } from "../../../lib/i18n/promotion-preview-messages.ts";
import { useRegistryLocale } from "../../../lib/i18n/locale-context.tsx";
import { Copy, Eye, Pause, Pencil, Play, Trash2 } from "lucide-react";
import { AppDataGrid, Badge, Button, createClientGridQueryAdapter, useLegacyAdminGridDirectProps } from "../../../design-system";
import { AppGridRowActionsCell } from "../../../design-system/app-data-grid";
import type { GridColumnDef } from "../../../design-system/data-grid/types";
import {
  PREVIEW_CAMPAIGN_STATUSES,
  previewLocaleLanguageId,
  previewPattern,
  previewScopeModeOf,
  previewTextFor,
  previewRegistryCampaignName,
  type PreviewCampaign,
  type PreviewCampaignStatus,
  type PreviewLocale,
} from "./preview-model.ts";
import { formatPreviewDateRange, formatPreviewMoney, previewOptionLabel, previewStatusLabel, previewStatusTone, type PreviewMessages } from "./preview-i18n.ts";

function ownerLabel(campaign: PreviewCampaign, locale: PreviewLocale, messages: PreviewMessages,
  catalog: ApprovedCatalogSnapshot, operational: boolean, resolved: Readonly<Record<string, string>>): string {
  const sellerId = campaign.ownerSellerId;
  const copy = promotionPreviewMessagesFor(locale);
  if (!sellerId) return operational ? copy.fundingPayerPlatform : messages.listOwnerAll;
  if (operational) return resolved[sellerId] ?? copy.basicSellerOwner;
  const seller = catalog.PREVIEW_SELLERS.find((row) => row.id === sellerId);
  return seller ? previewOptionLabel(seller.labels, locale) : copy.basicSellerOwner;
}

function scopeLabel(campaign: PreviewCampaign, messages: PreviewMessages): string {
  if (!campaign.qualifyingScope) return messages.scopeSummaryNone;
  const mode = previewScopeModeOf(campaign.qualifyingScope.selector);
  return mode === "all" ? messages.scopeSummaryAll : mode === "filter" ? messages.scopeSummaryFilter : messages.scopeSummaryDirect;
}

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
}: {
  campaigns: readonly PreviewCampaign[];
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
}) {
  const catalog = useApprovedCatalog();
  const lang = previewLocaleLanguageId(locale);
  const registry = useRegistryLocale();
  const sellerIds = useMemo(() => operational ? [...new Set(campaigns.map(row => row.ownerSellerId)
    .filter((id): id is string => isItemScopeGuid(id)))] : [], [campaigns, operational]);
  const sellerNames = useSellerDisplayNames(sellerIds, locale);

  const columns = useMemo<GridColumnDef<PreviewCampaign>[]>(() => [
    { id: "name", header: promotionPreviewOwnerText(locale, "campaign"), accessor: (row) => previewRegistryCampaignName(row.names, registry.locale, registry.languages), width: 210, minWidth: 150, filterKind: "text" },
    { id: "owner", header: messages.ownerLabel, accessor: (row) => ownerLabel(row, locale, messages, catalog, operational, sellerNames), width: 160, minWidth: 120, filterKind: "text" },
    {
      id: "status",
      header: messages.status,
      accessor: (row) => row.status,
      cell: (row) => <Badge tone={previewStatusTone(row.status)}>{previewStatusLabel(row.status, locale)}</Badge>,
      width: 120,
      minWidth: 100,
      filterKind: "status",
      enumOptions: PREVIEW_CAMPAIGN_STATUSES.map((value) => ({ value, label: previewStatusLabel(value, locale) })),
    },
    { id: "validity", header: messages.validity, accessor: (row) => row.validFrom, cell: (row) => (row.validFrom && row.validTo ? formatPreviewDateRange(row.validFrom, row.validTo, locale) : "—"), width: 200, minWidth: 140, filterable: false },
    { id: "scope", header: messages.listScopeColumn, accessor: (row) => scopeLabel(row, messages), cell: (row) => <span className="text-xs">{scopeLabel(row, messages)}</span>, width: 110, minWidth: 90, filterKind: "text" },
    {
      id: "pattern",
      header: promotionPreviewOwnerText(locale, "type"),
      accessor: (row) => {
        const pattern = previewPattern(row.patternId);
        return pattern ? previewTextFor(pattern.titles, lang) : promotionPreviewOwnerText(locale, "custom");
      },
      width: 130,
      minWidth: 100,
      filterKind: "text",
    },
    { id: "budget", header: messages.budget, accessor: (row) => row.limits.budgetMinor ?? "", cell: (row) => (row.limits.budgetMinor === null ? messages.noBudget : formatPreviewMoney(row.limits.budgetMinor, locale)), width: 140, minWidth: 110, filterKind: "number" },
    {
      id: "actions",
      header: promotionPreviewOwnerText(locale, "actions"),
      accessor: () => "",
      cell: (row) => (
        <AppGridRowActionsCell
          row={row}
          compact
          actions={operational ? [
            { id: "view", label: messages.actionView, icon: Eye, onClick: (target) => onView(target.id), testId: (target) => "promotion-preview-view-" + target.id },
            { id: "edit", label: row.status === "draft" ? messages.edit : promotionPreviewOwnerText(locale, "onlyDraftsAreEditable"), icon: Pencil, disabled: (target) => target.status !== "draft", onClick: (target) => onEdit(target.id), testId: (target) => "promotion-preview-select-" + target.id },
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
      width: 190,
      minWidth: 170,
      sticky: "end",
      sortable: false,
      filterable: false,
      exportable: false,
    },
  ], [catalog, lang, locale, messages, registry.locale, registry.languages, onView, onEdit, onDuplicate, onLifecycle, onDelete, operational, sellerNames]);

  const queryAdapter = useMemo(() => createClientGridQueryAdapter(campaigns, columns), [campaigns, columns]);
  const props = useLegacyAdminGridDirectProps({ gridId: "grid.preview.promotion.campaigns", columns, queryAdapter, locale: legacyResourceLocaleForCulture(locale), direction: registry.locale.direction });

  return (
    <section className="min-w-0 space-y-3" data-testid="promotion-preview-campaigns">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <h2 className="text-base font-semibold">{messages.navCampaigns}</h2>
        <div className="flex flex-wrap gap-2">
          {!operational ? <Button type="button" tone="secondary" onClick={onTemplates}>{promotionPreviewOwnerText(locale, "fromTemplate")}</Button> : null}
          <Button type="button" onClick={onNew} data-testid="promotion-preview-new">{promotionPreviewOwnerText(locale, operational ? "operationalNewCampaignName" : "newCampaign")}</Button>
        </div>
      </div>
      {!operational ? <p className="text-xs text-muted">{promotionPreviewOwnerText(locale, "boundedSampleDataPressEnterToApply")}</p> : null}
      <AppDataGrid<PreviewCampaign> {...props} pageSelectionOnly rowCountNoun={{ fa: "کمپین", en: "campaigns" }} />
    </section>
  );
}
