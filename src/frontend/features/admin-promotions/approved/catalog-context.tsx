"use client";
import { createContext, useContext } from "react";
import { legacyApprovedCatalog } from "./catalog.ts";
import { createApprovedCatalogSnapshot, type ApprovedCatalogSnapshot } from "./catalog-snapshot.ts";
import { usePromotionPartnerRuntime } from "./partner-runtime-context.tsx";

const EMPTY_OPERATIONAL_CATALOG = createApprovedCatalogSnapshot({ operational: true });

export const ApprovedCatalogContext = createContext<ApprovedCatalogSnapshot | null>(null);

/** Preview-only consumers outside a provider retain their existing design/test configuration. */
export function useApprovedCatalog(): ApprovedCatalogSnapshot {
  const catalog = useContext(ApprovedCatalogContext);
  const runtime = usePromotionPartnerRuntime();
  if (runtime.kind === "operational" && !catalog?.operational) return EMPTY_OPERATIONAL_CATALOG;
  return catalog ?? legacyApprovedCatalog();
}
