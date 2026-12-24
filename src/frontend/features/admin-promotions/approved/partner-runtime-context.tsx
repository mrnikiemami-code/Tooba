"use client";

import { createContext, useContext } from "react";
import type { PartnerReferenceRequest } from "../api/partner-reference-api.ts";

// Preview is the only fixture mode. The operational route explicitly supplies its own
// authorized request on the first render, independently of the asynchronous reference catalog.
type PartnerRuntime =
  | { kind: "preview" }
  | { kind: "operational"; request: PartnerReferenceRequest | null };

export const PromotionPartnerRuntimeContext = createContext<PartnerRuntime>({ kind: "preview" });

export function usePromotionPartnerRuntime(): PartnerRuntime {
  return useContext(PromotionPartnerRuntimeContext);
}
