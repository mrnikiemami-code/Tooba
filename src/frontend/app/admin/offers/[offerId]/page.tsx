"use client";

import { useParams, useRouter, useSearchParams } from "next/navigation";
import { Suspense, useMemo } from "react";
import { useRegistryLocale } from "../../../../lib/i18n/registry-locale";
import { offerWorkspaceMessagesForRegistry } from "../../../../lib/offer-workspace/messages-ru";
import { useLocalizedPath } from "../../../../lib/i18n/locale-context";
import { OfferWorkspace } from "../../../../lib/offer-workspace";
import type { OfferWorkspaceAdapter } from "../../../../lib/offer-workspace";
import {
  assignAdminOfferFulfillment,
  ensureAdminInventoryPosition,
  loadAdminInventoryLocations,
  loadAdminOfferCurrencies,
  loadAdminOfferDetail,
  loadAdminOfferHistory,
  loadAdminShippingMethodOptions,
  loadAdminProductVariants,
  loadAdminShippingTypes,
  patchAdminOffer,
  writeAdminOfferInventory,
  writeAdminOfferedQuantity,
  writeAdminOfferPrice,
} from "../admin-offer-api";

export default function AdminOfferDetailPage() {
  return <Suspense fallback={null}><AdminOfferDetailPageContent /></Suspense>;
}

function AdminOfferDetailPageContent() {
  const readOnly = useSearchParams().get("view") === "1";
  const params = useParams<{ offerId: string }>();
  const router = useRouter();
  const localizePath = useLocalizedPath();
  const registry = useRegistryLocale();
  const shippingLanguageId = registry.locale.languageId;
  const shippingFallbackId = registry.languages.find(row => row.active && row.isDefault)?.languageId;
  const offerLocale = { code: registry.locale.code, culture: registry.locale.culture, language: registry.locale.language, direction: registry.locale.direction, calendar: registry.locale.calendar };
  const workspaceMessages = offerWorkspaceMessagesForRegistry(registry.locale.language);
  const offerId = params?.offerId ?? "";

  const adapter = useMemo<OfferWorkspaceAdapter>(
    () => ({
      role: "admin",
      mode: "edit",
      offerId,
      loadHistory: (page, pageSize) => loadAdminOfferHistory(offerId, page, pageSize),
      loadDetail: async () => {
        const result = await loadAdminOfferDetail(offerId);
        return result.ok
          ? { ok: true, detail: result.detail }
          : { ok: false, errorCode: result.errorCode, denied: result.denied };
      },
      searchProducts: async () => ({ rows: [], totalCount: 0, page: 1, pageSize: 10, hasMore: false }),
      loadProductVariants: async (productId) => {
        const rows = await loadAdminProductVariants(productId, offerLocale.code);
        return rows.map((row) => ({
          catalogVariantId: row.catalogVariantId,
          productId: row.productId,
          productTitle: "",
          displayLabel: row.displayLabel,
          axisLabels: row.axisLabels,
          catalogCode: row.catalogCode,
          status: row.status,
        }));
      },
      createDraft: async () => ({ ok: false, errorCode: "offer.workspace.edit_mode" }),
      saveCommercial: (patch, version) => patchAdminOffer(offerId, patch, version),
      savePrice: (input, version) => writeAdminOfferPrice(offerId, input, version),
      loadCurrencies: () => loadAdminOfferCurrencies(),
      saveInventory: (input, version) => writeAdminOfferInventory(offerId, input, version),
      loadInventoryLocations: (sellerId, responsibility) => responsibility === "Platform" ? loadAdminInventoryLocations() : sellerId ? loadAdminInventoryLocations(sellerId) : Promise.resolve([]),
      provisionPosition: locationId => ensureAdminInventoryPosition(offerId, locationId),
      saveFulfillment: (input, version) => assignAdminOfferFulfillment(offerId, input, version),
      saveOfferedQuantity: (quantity, version, operationId) => writeAdminOfferedQuantity(offerId, quantity, version, operationId),
      loadShippingTypes: () => loadAdminShippingTypes(shippingLanguageId, shippingFallbackId),
      loadShippingMethodOptions: (input) =>
        loadAdminShippingMethodOptions(input.sellerPartyId ?? null, input.responsibility, input.shippingTypeId, offerLocale.code, input),
      onCreated: () => undefined,
      onCancel: () => router.push(localizePath("/admin/offers")),
    }),
    [offerId, router, localizePath, offerLocale.code, shippingLanguageId, shippingFallbackId],
  );

  return (
    <main className="mx-auto w-full max-w-6xl">
      <OfferWorkspace key={readOnly ? "view" : "edit"} readOnly={readOnly} adapter={adapter} localeDefinition={offerLocale} messages={workspaceMessages} />
    </main>
  );
}
