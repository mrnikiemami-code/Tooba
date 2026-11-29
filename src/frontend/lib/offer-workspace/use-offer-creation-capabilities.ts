"use client";
import { useEffect, useState } from "react";
import type { OfferWorkspaceAdapter } from "./types";

export function useOfferCreationCapabilities(adapter: OfferWorkspaceAdapter, isEdit: boolean) {
  const [result, setResult] = useState<{ adapter: OfferWorkspaceAdapter; canStage: boolean } | null>(null);
  useEffect(() => {
    if (isEdit || !adapter.loadCreationCapabilities) return;
    let active = true;
    void adapter.loadCreationCapabilities().then(value => {
      if (active) setResult({ adapter, canStage: value?.canStagePlatformOfferedQuantity === true });
    }).catch(() => { if (active) setResult({ adapter, canStage: false }); });
    return () => { active = false; };
  }, [adapter, isEdit]);
  return !isEdit && result?.adapter === adapter && result.canStage;
}
