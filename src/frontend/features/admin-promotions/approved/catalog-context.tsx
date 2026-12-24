"use client";
import { createContext, useContext } from "react";
import { legacyApprovedCatalog } from "./catalog.ts";
import type { ApprovedCatalogSnapshot } from "./catalog-snapshot.ts";

export const ApprovedCatalogContext = createContext<ApprovedCatalogSnapshot | null>(null);

/** Preview-only consumers outside a provider retain their existing design/test configuration. */
export function useApprovedCatalog(): ApprovedCatalogSnapshot {
  const catalog = useContext(ApprovedCatalogContext);
  return catalog ?? legacyApprovedCatalog();
}
