"use client";

import Link from "next/link";
import { discardCreateDrafts } from "../../../lib/offer-workspace/draft-recovery";
import { useOfferWriteAccess } from "./use-offer-write-access";
import { sellerOfferDeletion } from "./seller-offer-deletion-api";
import { useOfferDeletion } from "../../../lib/offer-workspace/use-offer-deletion";
import { useCallback, useEffect, useMemo, useState } from "react";
import { Eye, Pencil, Plus, Trash2 } from "lucide-react";
import { AppDataGrid, Button, ErrorState, MessageBox, useLegacyAdminGridDirectProps } from "../../../design-system";
import { AppGridRowActionsCell, type AppGridRowAction } from "../../../design-system/app-data-grid/app-grid-row-actions";
import { SELLER_OFFER_GRID_VIEW_KEY, createHostSavedViewStore } from "../../admin/saved-view-store";
import type { GridColumnDef, GridServerPage, GridServerQuery } from "../../../design-system/data-grid";
import {
  loadSellerOffersPage,
  readSellerPartyId,
  type HostReadSource,
  type SellerOfferListRow,
} from "../seller-api";
import { useRegistryLocale } from "../../../lib/i18n/registry-locale";
import { useLocalizedPath } from "../../../lib/i18n/locale-context";
import { offerListMessagesForRegistry } from "../../../lib/offer-workspace/messages-ru";
import {
  channelLabel,
  createOfferFormatters,
  offerListMessagesFor,
  offerStatusLabel,
  type OfferListMessages,
} from "../../../lib/offer-workspace/i18n";

type SellerOfferGridRow = SellerOfferListRow & { id: string };

function statusClass(status: string): string {
  if (status === "Active") return "bg-success/15 text-success";
  if (status === "Suspended") return "bg-warning/15 text-warning";
  return "bg-secondary text-secondary-foreground";
}

function buildColumns(t: OfferListMessages, format: ReturnType<typeof createOfferFormatters>, localizePath: (path: string) => string, canEdit: boolean, onDelete: (row: SellerOfferGridRow) => void): GridColumnDef<SellerOfferGridRow>[] {
  const actions: AppGridRowAction<SellerOfferGridRow>[] = [
    {
      id: "view",
      label: t.view,
      icon: Eye,
      href: (row) => localizePath(`/vendor-panel/products/${row.offerId}`) + "?view=1",
      testId: (row) => `seller-offer-view-${row.offerId}`,
    },
    {
      id: "edit",
      label: t.edit,
      icon: Pencil,
      href: (row) => localizePath(`/vendor-panel/products/${row.offerId}`),
      testId: (row) => `seller-offer-edit-${row.offerId}`,
      visible: () => canEdit,
    },
    {
      id: "delete",
      label: t.delete,
      icon: Trash2,
      variant: "destructive",
      onClick: onDelete,
      visible: () => canEdit,
      testId: (row) => `seller-offer-delete-${row.offerId}`,
    },
  ];
  return [
    {
      id: "productTitle",
      header: t.product,
      accessor: (row) => row.productTitle,
      cell: (row) => (
        <div className="app-grid-cell-content flex min-w-0 items-center gap-2">
          <span className="flex h-9 w-9 shrink-0 items-center justify-center overflow-hidden rounded-lg border border-border bg-secondary">
            {row.primaryMediaAssetId ? (
              // eslint-disable-next-line @next/next/no-img-element
              <img src={`/v1/media/${row.primaryMediaAssetId}`} alt="" className="h-full w-full object-cover" />
            ) : (
              <span className="text-[10px] text-muted">—</span>
            )}
          </span>
          <span className="min-w-0 flex-1">
            <span className="block truncate font-semibold leading-tight" title={row.productTitle}>{row.productTitle}</span>
          </span>
        </div>
      ),
      width: 280,
      minWidth: 220,
      maxWidth: 420,
      sortable: false,
    },
    {
      id: "variantLabel",
      header: t.variant,
      accessor: (row) => row.variantLabel ?? "",
      cell: (row) => (
        <span className="block min-w-0 truncate leading-tight text-sm" title={row.variantLabel || undefined}>{row.variantLabel || "—"}</span>
      ),
      width: 240,
      minWidth: 180,
      maxWidth: 400,
      sortable: false,
    },
    {
      id: "sellerSku",
      header: t.sellerSku,
      accessor: (row) => row.sellerSku ?? "",
      cell: (row) => <span dir="ltr" className="block truncate text-sm" title={row.sellerSku || undefined}>{row.sellerSku || "—"}</span>,
      width: 150,
      minWidth: 120,
      maxWidth: 220,
      sortable: true,
    },
    {
      id: "channel",
      header: t.channel,
      accessor: (row) => row.channel,
      cell: (row) => <span className="text-sm">{channelLabel(t, row.channel)}</span>,
      width: 96,
      minWidth: 82,
      maxWidth: 130,
      sortable: false,
    },
    {
      id: "amount",
      header: t.price,
      accessor: (row) => row.amount ?? 0,
      cell: (row) => <span className="tabular-nums text-sm">{format.money(row.amount, row.currency)}</span>,
      width: 180,
      minWidth: 150,
      maxWidth: 260,
      sortable: false,
    },
    {
      id: "availableUnits",
      header: t.available,
      accessor: (row) => row.availableUnits,
      cell: (row) => <span className="tabular-nums text-sm">{row.availableUnits <= 0 ? t.unavailable : format.integer(row.availableUnits)}</span>,
      width: 110,
      minWidth: 96,
      maxWidth: 140,
      align: "end",
      sortable: false,
    },
    {
      id: "status",
      header: t.status,
      accessor: (row) => row.status,
      cell: (row) => <span className={`inline-flex rounded-full px-2.5 py-1 text-xs font-medium ${statusClass(row.status)}`}>{offerStatusLabel(t, row.status)}</span>,
      width: 110,
      minWidth: 96,
      maxWidth: 140,
      filterKind: "status",
      enumOptions: [
        { value: "Active", label: t.statusActive },
        { value: "Suspended", label: t.statusSuspended },
        { value: "Draft", label: t.statusDraft },
      ],
      sortable: true,
    },
    {
      id: "lastUpdatedAt",
      header: t.lastUpdated,
      accessor: (row) => row.lastUpdatedAt ?? "",
      cell: (row) => <span className="whitespace-nowrap tabular-nums text-sm">{format.date(row.lastUpdatedAt)}</span>,
      width: 120,
      minWidth: 105,
      maxWidth: 160,
      sortable: true,
    },
    {
      id: "actions",
      header: t.actions,
      accessor: () => "",
      cell: (row) => <AppGridRowActionsCell row={row} actions={actions} compact />,
      width: 116,
      minWidth: 104,
      maxWidth: 160,
      exportable: false,
      sortable: false,
    },
  ];
}

export default function VendorProductsPage() {
  const registry = useRegistryLocale();
  const localizePath = useLocalizedPath();
  const offerLocale = { code: registry.locale.code, culture: registry.locale.culture, language: registry.locale.language, direction: registry.locale.direction, calendar: registry.locale.calendar };
  const format = useMemo(() => createOfferFormatters(offerLocale), [offerLocale]);
  const t = useMemo(() => offerListMessagesFor(offerLocale.language, offerListMessagesForRegistry(offerLocale.language)), [offerLocale.language]);
  const [source, setSource] = useState<HostReadSource | "loading">("loading");
  const [total, setTotal] = useState(0);
  const [message, setMessage] = useState<string | undefined>(undefined);
  const [denied, setDenied] = useState(false);
  const [sellerPartyId, setSellerPartyId] = useState("");
  const createAccess = useOfferWriteAccess(sellerPartyId, "product.create");
  const editAccess = useOfferWriteAccess(sellerPartyId, "product.edit");
  const canEdit = editAccess === "allowed";
  const deletion = useOfferDeletion<SellerOfferGridRow>(sellerOfferDeletion(sellerPartyId), row => ({
    offerId: row.offerId, expectedVersion: row.offerRevision ?? null,
  }), canEdit && !!sellerPartyId, t, format.integer);
  const columns = useMemo(() => buildColumns(t, format, localizePath, canEdit, deletion.onDelete), [t, format, localizePath, canEdit, deletion.onDelete]);
  const savedViewStore = useMemo(() => createHostSavedViewStore(SELLER_OFFER_GRID_VIEW_KEY), []);
  const [reloadKey, setReloadKey] = useState(0);

  useEffect(() => {
    setSellerPartyId(readSellerPartyId(window.location.search) ?? "");
  }, []);

  const queryAdapter = useCallback(async (query: GridServerQuery): Promise<GridServerPage<SellerOfferGridRow>> => {
    void reloadKey;
    if (!sellerPartyId) return { rows: [], total: 0 };
    const result = await loadSellerOffersPage(sellerPartyId, query);
    setSource(result.source);
    setTotal(result.page.total);
    setMessage(result.message);
    setDenied(Boolean(result.denied));
    return { ...result.page, rows: result.page.rows.map((row) => ({ ...row, id: row.offerId })) };
  }, [sellerPartyId, reloadKey]);

  const gridProps = useLegacyAdminGridDirectProps<SellerOfferGridRow>({
    gridId: SELLER_OFFER_GRID_VIEW_KEY,
    columns,
    queryAdapter,
    savedViewStore,
    exportFilenameBase: "seller-offers",
    locale: offerLocale.language === "fa" ? "fa" : "en",
    direction: offerLocale.direction,
  });

  function refresh() {
    setReloadKey((value) => value + 1);
  }

  if (denied) {
    return (
      <main data-testid="seller-auth-denied">
        <ErrorState
          title={t.sellerLoadDenied}
          detail={t.sellerLoadDeniedDetail}
          onRetry={refresh}
          retryLabel={t.retry}
        />
      </main>
    );
  }

  return (
    <main className="space-y-4" data-testid="seller-products" dir={offerLocale.direction}>
      <div className="flex flex-wrap items-end justify-between gap-3">
        <div>
          <p className="text-sm text-muted">{t.breadcrumb}</p>
          <h1 className="mt-1 text-2xl font-semibold tracking-tight">{t.title}</h1>
          <p className="mt-1 text-base text-muted">
            {format.integer(total)} {t.offersNoun}
          </p>
        </div>
        {createAccess === "allowed" ? <Link
          href={localizePath("/vendor-panel/products/new")}
          onClick={() => discardCreateDrafts({ role: "seller", fixedSeller: { sellerPartyId: sellerPartyId ?? "", displayName: "" } })}
          className="inline-flex min-h-11 items-center gap-1 rounded-xl bg-primary px-4 text-sm font-bold text-primary-foreground shadow-sm"
          data-testid="seller-create-offer"
        >
          <Plus className="h-4 w-4" aria-hidden />
          {t.create}
        </Link> : null}
      </div>

      <section className="overflow-hidden rounded-2xl border border-border bg-surface-elevated shadow-sm">
        <div className="p-2 md:p-4">
          {source === "error" ? (
            <ErrorState title={t.hostUnavailable} detail={message} onRetry={refresh} retryLabel={t.retry} />
          ) : (
            <AppDataGrid<SellerOfferGridRow> {...gridProps} bulkActions={deletion.bulkActions} bulkActionsPlacement="toolbar" refreshToken={deletion.refreshToken} deselectRowIds={deletion.removedIds} rowHeight={64} rowCountNoun={{ fa: t.offersNoun, en: t.offersNoun }} />
          )}
        </div>
      </section>
      <MessageBox
        open={deletion.pending !== null}
        title={t.deleteConfirmTitle}
        text={deletion.pending?.bulk ? `${t.deleteSelected} (${format.integer(deletion.pending.items.length)})` : t.deleteConfirmText}
        testId="seller-offer-delete-confirm"
        onClose={deletion.closeConfirm}
        actions={<>
          <Button type="button" tone="secondary" onClick={deletion.closeConfirm} disabled={deletion.busy}>{t.cancel}</Button>
          <Button type="button" tone="danger" onClick={() => void deletion.confirm()} disabled={deletion.busy}>{t.delete}</Button>
        </>}
      />
      <MessageBox open={deletion.feedback !== null} title={t.deleteFailed}
        text={deletion.feedback ?? ""} testId="seller-offer-delete-feedback" onClose={deletion.clearFeedback}
        actions={<Button type="button" tone="secondary" onClick={deletion.clearFeedback}>{t.cancel}</Button>} />
    </main>
  );
}
