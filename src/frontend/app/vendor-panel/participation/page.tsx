"use client";

import Link from "next/link";
import { useEffect, useState } from "react";
import { Handshake } from "lucide-react";
import { EmptyState, ErrorState, faWorkspaceMessages } from "../../../design-system";
import { formatJalaliDate } from "../../../design-system";
import { useLocale } from "../../../lib/i18n/locale-context";
import { sellerParticipationMessagesFor } from "../../../lib/i18n/seller-participation-messages";
import { readSellerPartyId, type HostReadSource } from "../seller-api";
import {
  formatParticipationRole,
  formatParticipationStatus,
  loadSellerParticipationInbox,
  type SellerParticipationInboxPage,
} from "../seller-participation-api";

const PAGE_SIZE = 20;

type StatusFilter = "all" | "pending" | "accepted" | "declined" | "expired" | "superseded";

function statusPillClass(status: string): string {
  switch (status) {
    case "accepted":
      return "bg-emerald-50 text-emerald-700 border-emerald-200";
    case "declined":
      return "bg-red-50 text-red-700 border-red-200";
    case "expired":
    case "superseded":
      return "bg-gray-100 text-gray-600 border-gray-200";
    default:
      return "bg-amber-50 text-amber-700 border-amber-200";
  }
}

/**
 * صندوق درخواست‌های مشارکت فروشندهٔ احرازشده — فقط ردیف‌های همین فروشنده از Host.
 * پاسخ (تأیید/رد) در صفحهٔ نامه انجام می‌شود، نه از این فهرست.
 */
export default function VendorParticipationInboxPage() {
  const locale = useLocale();
  const m = sellerParticipationMessagesFor(locale);
  const [sellerPartyId, setSellerPartyId] = useState<string>("");
  const [source, setSource] = useState<HostReadSource | "loading">("loading");
  const [page, setPage] = useState<SellerParticipationInboxPage | null>(null);
  const [message, setMessage] = useState<string | undefined>(undefined);
  const [denied, setDenied] = useState(false);
  const [filter, setFilter] = useState<StatusFilter>("all");
  const [pageIndex, setPageIndex] = useState(1);

  useEffect(() => {
    setSellerPartyId(readSellerPartyId(window.location.search) ?? "");
  }, []);

  useEffect(() => {
    if (!sellerPartyId) {
      setSource("error");
      setMessage("seller.identity.missing");
      return;
    }
    let active = true;
    setSource("loading");
    void loadSellerParticipationInbox(sellerPartyId, { status: filter, page: pageIndex, pageSize: PAGE_SIZE }).then((result) => {
      if (!active) return;
      setSource(result.source);
      setPage(result.page);
      setMessage(result.message);
      setDenied(Boolean(result.denied));
    });
    return () => {
      active = false;
    };
  }, [sellerPartyId, filter, pageIndex]);

  useEffect(() => {
    setPageIndex(1);
  }, [filter]);

  function retry() {
    if (!sellerPartyId) return;
    setSource("loading");
    void loadSellerParticipationInbox(sellerPartyId, { status: filter, page: pageIndex, pageSize: PAGE_SIZE }).then((result) => {
      setSource(result.source);
      setPage(result.page);
      setMessage(result.message);
      setDenied(Boolean(result.denied));
    });
  }

  if (denied) {
    return (
      <main data-testid="seller-auth-denied">
        <ErrorState title={m.denied} detail={m.deniedDetail} onRetry={retry} retryLabel={faWorkspaceMessages.retry} />
      </main>
    );
  }

  const rows = page?.rows ?? [];
  const total = page?.totalCount ?? 0;
  const pageCount = Math.max(1, Math.ceil(total / PAGE_SIZE));
  const filters: { key: StatusFilter; label: string }[] = [
    { key: "all", label: m.filterAll },
    { key: "pending", label: m.filterPending },
    { key: "accepted", label: m.filterAccepted },
    { key: "declined", label: m.filterDeclined },
    { key: "expired", label: m.filterExpired },
    { key: "superseded", label: m.filterSuperseded },
  ];

  return (
    <main className="space-y-4">
      <div className="flex items-center justify-between flex-wrap gap-3">
        <div className="flex items-center gap-2">
          <div className="w-10 h-10 rounded-xl bg-[#2563EB]/10 flex items-center justify-center">
            <Handshake className="w-5 h-5 text-[#2563EB]" />
          </div>
          <div>
            <h2 className="text-lg font-bold text-gray-900">{m.title}</h2>
            <p className="text-xs text-gray-500">{m.subtitle}</p>
          </div>
        </div>
      </div>

      <section className="bg-white rounded-2xl border border-gray-200 overflow-hidden shadow-sm">
        <div className="flex flex-wrap items-center justify-between gap-3 border-b border-gray-200 px-4 py-3 md:px-5">
          <p className="text-sm text-gray-500" data-testid="seller-participation-source">
            {source === "host" ? m.sourceLive : source === "loading" ? m.sourceLoading : m.sourceError}
          </p>
          <span className="rounded-full bg-gray-100 px-3 py-1 text-xs tabular-nums text-gray-700">
            {m.requestCount(total.toLocaleString("fa-IR"))}
          </span>
        </div>

        <div className="flex flex-wrap gap-2 px-4 py-3 md:px-5">
          {filters.map((f) => (
            <button
              key={f.key}
              type="button"
              onClick={() => setFilter(f.key)}
              className={`rounded-full border px-3 py-1.5 text-xs font-medium transition-colors ${
                filter === f.key
                  ? "border-[#2563EB] bg-[#2563EB] text-white"
                  : "border-gray-200 bg-white text-gray-700 hover:border-[#2563EB]/50"
              }`}
            >
              {f.label}
            </button>
          ))}
        </div>

        <div className="p-2 md:p-4">
          {source === "error" ? (
            <ErrorState title={m.loadFailed} detail={message} onRetry={retry} retryLabel={faWorkspaceMessages.retry} />
          ) : source === "loading" ? (
            <p className="p-6 text-center text-sm text-gray-500">{m.sourceLoading}…</p>
          ) : rows.length === 0 ? (
            <EmptyState title={m.empty} detail={m.emptyDetail} />
          ) : (
            <ul className="divide-y divide-gray-100">
              {rows.map((row) => (
                <li key={row.requestId}>
                  <Link
                    href={`/vendor-panel/participation/${row.requestId}`}
                    className="flex flex-wrap items-center justify-between gap-3 px-3 py-3 hover:bg-gray-50"
                    data-testid={`seller-participation-row-${row.requestId}`}
                  >
                    <div className="min-w-0 flex-1">
                      <p className="truncate font-semibold text-gray-900">{row.campaignName}</p>
                      <p className="mt-0.5 text-xs text-gray-500">
                        {m.deadline}: <span className="tabular-nums">{formatJalaliDate(row.responseDeadline, locale)}</span>
                        {row.roles.length > 0 ? (
                          <>
                            {" · "}
                            {row.roles.map(formatParticipationRole).join("، ")}
                          </>
                        ) : null}
                      </p>
                    </div>
                    <span className={`rounded-full border px-2.5 py-1 text-xs font-medium ${statusPillClass(row.status)}`}>
                      {formatParticipationStatus(row.status)}
                    </span>
                  </Link>
                </li>
              ))}
            </ul>
          )}
        </div>

        {source === "host" && pageCount > 1 ? (
          <div className="flex items-center justify-between gap-3 border-t border-gray-200 px-4 py-3 md:px-5">
            <button
              type="button"
              disabled={pageIndex <= 1}
              onClick={() => setPageIndex((p) => Math.max(1, p - 1))}
              className="rounded-lg border border-gray-200 px-3 py-1.5 text-sm text-gray-700 disabled:opacity-50"
            >
              قبلی
            </button>
            <span className="text-xs tabular-nums text-gray-500">
              {pageIndex.toLocaleString("fa-IR")} / {pageCount.toLocaleString("fa-IR")}
            </span>
            <button
              type="button"
              disabled={pageIndex >= pageCount}
              onClick={() => setPageIndex((p) => Math.min(pageCount, p + 1))}
              className="rounded-lg border border-gray-200 px-3 py-1.5 text-sm text-gray-700 disabled:opacity-50"
            >
              بعدی
            </button>
          </div>
        ) : null}
      </section>
    </main>
  );
}
