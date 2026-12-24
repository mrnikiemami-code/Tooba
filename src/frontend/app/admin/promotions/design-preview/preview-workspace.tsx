"use client";
import { useMemo } from "react";
import { PromotionDesignPreviewScreen, ApprovedCatalogContext, createApprovedCatalogSnapshot, type PreviewOwnerContext } from "../../../../features/admin-promotions";
import { previewCatalogConfig } from "./preview-fixtures.ts";

export function PromotionDesignPreviewWorkspace({ ownerContext }: { ownerContext: PreviewOwnerContext }) {
  const catalog = useMemo(() => createApprovedCatalogSnapshot(previewCatalogConfig), []);
  return <ApprovedCatalogContext.Provider value={catalog}>
    <PromotionDesignPreviewScreen ownerContext={ownerContext} />
  </ApprovedCatalogContext.Provider>;
}
