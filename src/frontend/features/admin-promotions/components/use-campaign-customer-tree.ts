"use client";

import { useEffect, useMemo, useRef, useState } from "react";
import { CampaignCustomerApiError, type CampaignCustomerTreeScope } from "../api/campaign-customer-selection-api.ts";
import { createCampaignCustomerTreeApi, type CampaignCustomerTreeDefinition, type CampaignCustomerTreeSnapshot } from "../api/campaign-customer-tree-api.ts";
import type { CampaignCustomerSelectionCommit } from "../api/campaign-customer-selection-adapter.ts";
import { canEditCustomerTree, emptyCustomerTree, matchesCustomerCommit, matchesCustomerTreeSave, sameCustomerTree } from "./campaign-customer-tree-model.ts";

type Request = (path: string, init: RequestInit) => Promise<Response>;

/** One mounted editor per stable authenticated campaign/owner. All writes share one revision. */
export function useCampaignCustomerTree(scope: CampaignCustomerTreeScope, request: Request) {
  const api = useMemo(() => createCampaignCustomerTreeApi(scope, request), [scope, request]);
  const [snapshot, setSnapshot] = useState<CampaignCustomerTreeSnapshot | null>(null);
  const [draft, setDraft] = useState<CampaignCustomerTreeDefinition | null>(null);
  const [busy, setBusy] = useState(true);
  const [error, setError] = useState<unknown>(null);
  const [notice, setNotice] = useState<"saved" | "blocked" | null>(null);
  const locked = useRef(false);
  const generation = useRef(0);
  const current = useRef({ snapshot, draft, busy, error });
  current.current = { snapshot, draft, busy, error };
  const dirty = draft !== null && !sameCustomerTree(draft, snapshot?.definition ?? null);

  const install = (value: CampaignCustomerTreeSnapshot) => {
    const next = value.definition ?? emptyCustomerTree();
    current.current = { snapshot: value, draft: next, busy: true, error: null };
    setSnapshot(value);
    setDraft(next);
  };

  const execute = async (run: (isCurrent: () => boolean) => Promise<void>) => {
    if (locked.current) return;
    locked.current = true;
    const id = ++generation.current;
    const isCurrent = () => generation.current === id;
    current.current.busy = true;
    setBusy(true);
    setError(null);
    setNotice(null);
    try { await run(isCurrent); }
    catch (reason) {
      if (isCurrent()) { current.current.error = reason; setError(reason); }
    } finally {
      if (isCurrent()) {
        locked.current = false;
        current.current.busy = false;
        setBusy(false);
      }
    }
  };

  const reload = () => execute(async isCurrent => {
    const value = await api.snapshot();
    if (isCurrent()) install(value);
  });

  useEffect(() => {
    void reload();
    return () => { generation.current++; locked.current = false; };
  }, [api]); // Outer component is keyed by campaign and authority.

  const edit = (next: CampaignCustomerTreeDefinition) => {
    const state = current.current;
    if (locked.current || state.busy || state.error || !state.snapshot) return;
    if (!canEditCustomerTree(state.snapshot, next)) { setNotice("blocked"); return; }
    current.current.draft = next;
    setDraft(next);
    setNotice(null);
  };

  const save = () => {
    const state = current.current;
    if (state.busy || state.error || !state.snapshot || !state.draft) return Promise.resolve();
    const before = state.snapshot;
    const next = state.draft;
    if (sameCustomerTree(next, before.definition)) return Promise.resolve();
    if (!canEditCustomerTree(before, next)) { setNotice("blocked"); return Promise.resolve(); }
    return execute(async isCurrent => {
      const receipt = await api.save(before.campaignRevision, next);
      if (!isCurrent()) return;
      const value = await api.snapshot();
      if (!isCurrent()) return;
      if (receipt.campaignRevision !== value.campaignRevision || !sameCustomerTree(next, receipt.definition)
          || !matchesCustomerTreeSave(before, value, next))
        throw new CampaignCustomerApiError(409, "promotion.authoring.revision_conflict");
      install(value);
      setNotice("saved");
    });
  };

  const acknowledge = (criterionId: string, receipt: CampaignCustomerSelectionCommit) => {
    const state = current.current;
    if (state.busy || state.error || !state.snapshot || !sameCustomerTree(state.draft, state.snapshot.definition)) {
      const reason = new CampaignCustomerApiError(409, "promotion.authoring.revision_conflict");
      current.current.error = reason;
      setError(reason);
      return;
    }
    const before = state.snapshot;
    void execute(async isCurrent => {
      const value = await api.snapshot();
      if (!isCurrent()) return;
      if (!matchesCustomerCommit(before, value, criterionId, receipt))
        throw new CampaignCustomerApiError(409, "promotion.authoring.revision_conflict");
      install(value);
      setNotice("saved");
    });
  };

  return { snapshot, draft, busy, dirty, error, notice, edit, save, reload, acknowledge };
}
