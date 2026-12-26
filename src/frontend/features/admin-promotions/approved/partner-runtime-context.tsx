"use client";

import { createContext, useContext } from "react";
import type { PartnerReferenceRequest } from "../api/partner-reference-api.ts";
import type { CampaignCustomerOwner } from "../api/campaign-customer-selection-api.ts";
import { loadSellerOfferCurrencies } from "../api/seller-promotion-reference-api.ts";
import { loadAdminOfferCurrencies, type AdminOfferCurrencyOption } from "../../../app/admin/offers/admin-offer-api";

export type PromotionPartnerLane = "admin" | "seller";

// Preview is the only fixture mode. The operational route explicitly supplies its own
// authorized request on the first render, independently of the asynchronous reference catalog.
// The lane selects owner-authorized seller routes instead of admin-only reference routes.
export type PartnerRuntime =
  | { kind: "preview" }
  | {
      kind: "operational";
      request: PartnerReferenceRequest | null;
      lane?: PromotionPartnerLane;
      sellerId?: string | null;
      owner?: CampaignCustomerOwner;
      actorKey?: string;
      ownerKey?: string;
    };

export const PromotionPartnerRuntimeContext = createContext<PartnerRuntime>({ kind: "preview" });

export function usePromotionPartnerRuntime(): PartnerRuntime {
  return useContext(PromotionPartnerRuntimeContext);
}

export function operationalLane(runtime: PartnerRuntime): PromotionPartnerLane {
  return runtime.kind === "operational" ? runtime.lane ?? "admin" : "admin";
}

export function partnerReferenceRequest(runtime: PartnerRuntime): PartnerReferenceRequest | null {
  return runtime.kind === "operational" ? runtime.request : null;
}

/** Currency options come from the lane-owned route; seller lane never calls admin offer routes. */
export function previewOfferCurrencies(
  lane: PromotionPartnerLane,
  request: PartnerReferenceRequest | null,
): Promise<AdminOfferCurrencyOption[]> {
  if (lane !== "seller") return loadAdminOfferCurrencies();
  return request ? loadSellerOfferCurrencies(request) : Promise.reject(new Error("reference-unavailable"));
}
