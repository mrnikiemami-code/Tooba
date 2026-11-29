"use client";
import { useEffect, useState } from "react";
import type { OfferReturnPolicyReference, OfferWorkspaceAdapter } from "./types";

export function useOfferReturnPolicy(adapter: OfferWorkspaceAdapter, isEdit: boolean) {
  const [result, setResult] = useState<{ adapter: OfferWorkspaceAdapter; attempt: number; policy: OfferReturnPolicyReference | null } | null>(null);
  const [attempt, setAttempt] = useState(0);
  useEffect(() => {
    if (isEdit || !adapter.loadReturnPolicy) return;
    let active = true;
    void adapter.loadReturnPolicy().then(policy => {
      if (active) setResult({ adapter, attempt, policy });
    }).catch(() => { if (active) setResult({ adapter, attempt, policy: null }); });
    return () => { active = false; };
  }, [adapter, isEdit, attempt]);
  const current = result?.adapter === adapter && result.attempt === attempt ? result : null;
  const policy = current?.policy ?? null;
  return { policy, unavailable: !isEdit && !policy, loading: !isEdit && !!adapter.loadReturnPolicy && !current,
    retry: () => setAttempt(value => value + 1) };
}
