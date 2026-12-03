"use client";

import type { GridServerQuery } from "../data-grid/types.ts";
import type { LocaleKey } from "./locale-text";

export const PAGE_SIZES = [10, 20, 25, 50, 100, 1000];

export function AppGridPaginationFooter({
  loading,
  query,
  totalPages,
  pageNumbers,
  rowFrom,
  rowTo,
  total,
  rowCountNoun,
  fixedPageSize,
  locale,
  messages,
  load,
}: {
  loading: boolean;
  query: GridServerQuery;
  totalPages: number;
  pageNumbers: number[];
  rowFrom: number;
  rowTo: number;
  total: number;
  rowCountNoun?: { fa: string; en: string };
  fixedPageSize?: number;
  locale: "fa" | "en";
  messages: Record<LocaleKey, string>;
  load: (next: GridServerQuery) => void;
}) {
  const num = (value: number) => value.toLocaleString(locale === "fa" ? "fa-IR" : "en-US");
  return (
    <div data-app-grid-pagination>
      <span className="text-muted tabular-nums">
        {messages.showingRows} {num(rowFrom)} {locale === "fa" ? "تا" : "to"} {num(rowTo)} {locale === "fa" ? "از" : "of"} {num(total)}{" "}
        {rowCountNoun ? (locale === "fa" ? rowCountNoun.fa : rowCountNoun.en) : locale === "fa" ? "ردیف" : "rows"}
      </span>
      <div className="flex flex-wrap items-center gap-1">
        <button type="button" data-app-grid-page-btn disabled={query.page <= 1 || loading} onClick={() => load({ ...query, page: query.page - 1 })}>
          {messages.previous}
        </button>
        {pageNumbers.map((page) => (
          <button key={page} type="button" data-app-grid-page-btn data-active={page === query.page ? "true" : undefined} disabled={loading} onClick={() => load({ ...query, page })}>
            {num(page)}
          </button>
        ))}
        <button type="button" data-app-grid-page-btn disabled={query.page >= totalPages || loading} onClick={() => load({ ...query, page: query.page + 1 })}>
          {messages.next}
        </button>
      </div>
      {fixedPageSize === undefined ? <label className="flex items-center gap-2">
        {messages.pageSize}
        <select
          value={PAGE_SIZES.includes(query.pageSize) ? query.pageSize : PAGE_SIZES[0]}
          className="min-h-9 rounded-ds border border-border bg-surface px-2"
          onChange={(e) => load({ ...query, page: 1, pageSize: Number(e.target.value) })}
        >
          {(PAGE_SIZES.includes(query.pageSize) ? PAGE_SIZES : [query.pageSize, ...PAGE_SIZES])
            .filter((size, index, all) => all.indexOf(size) === index)
            .sort((a, b) => a - b)
            .map((size) => (
              <option key={size} value={size}>{num(size)}</option>
            ))}
        </select>
      </label> : <span className="text-muted tabular-nums">{messages.pageSize}: {num(fixedPageSize)}</span>}
    </div>
  );
}
