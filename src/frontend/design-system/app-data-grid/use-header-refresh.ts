"use client";

import { useEffect, type RefObject } from "react";
import type { GridApi } from "ag-grid-community";

/**
 * AG Grid header components receive context only at construction. App-owned column filters live
 * in query state, so refresh headers when that state changes to keep the active-filter indicator
 * (and its styling) in sync after apply/clear.
 */
export function useHeaderRefreshOnFilters<T extends { id: string }>(apiRef: RefObject<GridApi<T> | null>, context: unknown) {
  useEffect(() => {
    const api = apiRef.current;
    if (!api) return;
    // Header components read `context` from grid options; update it before re-rendering them.
    api.setGridOption("context", context as never);
    api.refreshHeader();
  }, [apiRef, context]);
}
