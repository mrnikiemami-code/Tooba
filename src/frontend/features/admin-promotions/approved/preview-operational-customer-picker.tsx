"use client";

import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import {
  AppGridSelectionDialog,
  Button,
  type AppGridSelectionFilterSnapshot,
  type AppGridServerSelectionAdapter,
  type AppGridServerSelectionCommit,
  type AppGridServerSelectionLabels,
  type AppGridServerSelectionSnapshot,
} from "../../../design-system";
import { chunkAppGridSelectionDelta } from "../../../design-system/app-grid-selection/server-selection.ts";
import type { GridColumnDef } from "../../../design-system/data-grid/types.ts";
import {
  CampaignCustomerApiError,
  createCampaignCustomerSelectionApi,
  type CampaignCustomerOwner,
  type CampaignCustomerRow,
} from "../api/campaign-customer-selection-api.ts";
import { createCampaignCustomerSelectionAdapter } from "../api/campaign-customer-selection-adapter.ts";
import { customerTargetText, promotionCustomerMessagesFor } from "../../../lib/i18n/promotion-customer-messages.ts";
import { useCustomerTargetPresentation } from "./preview-customer-presentation.ts";
import { usePromotionPartnerRuntime } from "./partner-runtime-context.tsx";
import type { PreviewLocale } from "./preview-model.ts";
import {
  cloneCustomerSelectionStaged,
  customerSelectionEffectiveCount,
  normalizeCustomerSelectionFilterSnapshot,
  parseCustomerSelectionReference,
  type CustomerSelectionMatching,
  type CustomerSelectionSide,
  type CustomerSelectionStaged,
  type OperationalCustomerSelectionReference,
} from "./preview-customer-selection-reference.ts";

export type OperationalCustomerPickerContext = {
  campaignId: string;
  campaignRevision: number;
  owner: CampaignCustomerOwner;
  actorKey: string;
  ownerKey: string;
  request: (path: string, init: RequestInit) => Promise<Response>;
};

export function useOperationalCustomerPickerContext(
  campaignId: string,
  campaignRevision: number,
): { operational: boolean; context: OperationalCustomerPickerContext | null } {
  const runtime = usePromotionPartnerRuntime();
  return useMemo(() => {
    const operational = runtime.kind === "operational";
    if (runtime.kind !== "operational" || !runtime.request || !runtime.owner
        || !runtime.actorKey || !runtime.ownerKey) return { operational, context: null };
    return {
      operational,
      context: {
        campaignId,
        campaignRevision,
        owner: runtime.owner,
        actorKey: runtime.actorKey,
        ownerKey: runtime.ownerKey,
        request: runtime.request,
      },
    };
  }, [campaignId, campaignRevision, runtime]);
}

const GUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
const persistedCriterion = (value: string) => GUID.test(value) && value !== "00000000-0000-0000-0000-000000000000";

export function createDraftCustomerSelectionReference(
  context: OperationalCustomerPickerContext,
  side: CustomerSelectionSide,
  criterionId: string,
): OperationalCustomerSelectionReference {
  return {
    kind: "operationalSelection",
    campaignId: context.campaignId.toLowerCase(),
    campaignRevision: context.campaignRevision,
    actorKey: context.actorKey,
    ownerKey: context.ownerKey,
    side,
    criterionId: criterionId.toLowerCase(),
    selectionSetId: null,
    setRevision: 0,
    memberCount: 0,
    loadState: "loaded",
    intentionallyEmpty: false,
  };
}

type PickerProps = {
  context: OperationalCustomerPickerContext | null;
  side: CustomerSelectionSide;
  criterionId: string;
  ruleId: string;
  value: unknown;
  onChange: (value: OperationalCustomerSelectionReference) => void;
  locale: PreviewLocale;
  label: string;
};

export function OperationalCustomerPicker(props: PickerProps) {
  const presentation = useCustomerTargetPresentation(props.locale);
  const { copy, culture } = presentation;
  const unavailable = (message: string) => (
    <div className="flex min-w-0 flex-wrap items-center justify-between gap-2 rounded-lg bg-secondary/30 p-2">
      <p role="alert" className="text-xs text-danger">{message}</p>
      <Button type="button" tone="secondary" disabled>{copy.manageCustomers}</Button>
    </div>
  );
  if (!props.context) return unavailable(copy.selectionUnavailable);
  const parsed = parseCustomerSelectionReference(props.value, { side: props.side, criterionId: props.criterionId });
  if (!parsed.ok) return unavailable(copy.selectionReferenceInvalid);
  const { reference } = parsed;
  const context = props.context;
  if (reference.campaignId !== context.campaignId.toLowerCase()
      || reference.campaignRevision !== context.campaignRevision
      || reference.actorKey !== context.actorKey
      || reference.ownerKey !== context.ownerKey) {
    return unavailable(copy.selectionReferenceStale);
  }
  const key = JSON.stringify([
    context.campaignId, context.owner, context.actorKey, context.ownerKey,
    props.side, reference.criterionId, reference.campaignRevision,
    reference.selectionSetId, reference.setRevision, reference.memberCount,
  ]);
  return (
    <OperationalCustomerPickerSession
      key={key}
      context={context}
      reference={reference}
      side={props.side}
      criterionId={props.criterionId}
      openable={persistedCriterion(props.ruleId)}
      onChange={props.onChange}
      label={props.label}
      copy={copy}
      presentation={presentation}
    />
  );
}

type PickerCopy = ReturnType<typeof promotionCustomerMessagesFor>;

type SessionProps = {
  context: OperationalCustomerPickerContext;
  reference: OperationalCustomerSelectionReference;
  side: CustomerSelectionSide;
  criterionId: string;
  openable: boolean;
  onChange: (value: OperationalCustomerSelectionReference) => void;
  label: string;
  copy: PickerCopy;
  presentation: ReturnType<typeof useCustomerTargetPresentation>;
};

type PreviewReceipt = {
  id: string;
  revision: number;
  key: string;
  result: { matchingCount: number; fingerprint: string };
};

function OperationalCustomerPickerSession({
  context, reference, side, criterionId, openable, onChange, label, copy, presentation,
}: SessionProps) {
  const { culture, direction, resourceLocale, calendar } = presentation;
  const [open, setOpen] = useState(false);
  const referenceRef = useRef(reference);
  referenceRef.current = reference;
  const onChangeRef = useRef(onChange);
  onChangeRef.current = onChange;
  const baseStagedRef = useRef<CustomerSelectionStaged | undefined>(cloneCustomerSelectionStaged(reference.staged));
  const workingStagedRef = useRef<CustomerSelectionStaged | undefined>(cloneCustomerSelectionStaged(reference.staged));
  const activeRef = useRef<AppGridServerSelectionSnapshot | null>(null);
  const previewReceiptRef = useRef<PreviewReceipt | null>(null);
  const disposedRef = useRef(false);

  const binding = useMemo(() => {
    const api = createCampaignCustomerSelectionApi(
      { campaignId: context.campaignId, owner: context.owner, side, criterionId },
      context.request,
    );
    return createCampaignCustomerSelectionAdapter(api, () => {
      const current = referenceRef.current;
      return { campaignRevision: current.campaignRevision, setRevision: current.setRevision };
    });
  }, [context, side, criterionId]);

  useEffect(() => {
    disposedRef.current = false;
    return () => {
      disposedRef.current = true;
      const active = activeRef.current;
      if (!active) return;
      activeRef.current = null;
      void binding.adapter.cancel(active.selectionId, active.revision).catch(() => undefined);
    };
  }, [binding]);

  const format = useMemo(() => new Intl.NumberFormat(culture), [culture]);
  const date = useMemo(() => new Intl.DateTimeFormat(culture, {
    calendar: calendar === "jalali" ? "persian" : "gregory", dateStyle: "medium",
  }), [culture, calendar]);
  const columns = useMemo<GridColumnDef<CampaignCustomerRow>[]>(() => [
    { id: "name", header: copy.customer, accessor: row => row.displayName ?? "", width: 220, minWidth: 150, filterKind: "text", sortable: true, sticky: "start" },
    { id: "contact", header: copy.contact, accessor: row => row.contactMobile ?? "", width: 160, minWidth: 120, filterKind: "text" },
    { id: "orders", header: copy.orders, accessor: row => row.orderCount, cell: row => format.format(row.orderCount), width: 120, minWidth: 95, filterKind: "number", sortable: true },
    { id: "activity", header: copy.lastActivity, accessor: row => row.lastOrderAt ?? "", cell: row => row.lastOrderAt ? date.format(new Date(row.lastOrderAt)) : "—", width: 140, minWidth: 110, filterKind: "date", sortable: true },
    { id: "status", header: copy.status, accessor: row => row.status, cell: row => row.status === "Active" ? copy.active : row.status, width: 110, minWidth: 90, filterKind: "status", enumOptions: [{ value: "Active", label: copy.active }] },
  ], [copy, format, date]);
  const resolveError = useCallback((error: unknown) => {
    if (!(error instanceof CampaignCustomerApiError)) return copy.selectionOperationFailed;
    if (error.code === "customer.matching-reselect-required") return copy.selectionMatchingReselect;
    if (error.code === "customer.matching-changed") return copy.selectionMatchingChanged;
    if (error.code === "customer.reference-stale") return copy.selectionReferenceStale;
    if (error.code === "customer.authority-changed") return copy.selectionAuthorityChanged;
    if (error.code === "customer.reference-invalid") return copy.selectionReferenceInvalid;
    if (error.status === 401 || error.status === 403 || error.status === 404) return copy.selectionDenied;
    if (error.status === 409) return copy.selectionConflict;
    if (error.status === 0 || error.status >= 500) return copy.selectionUnavailable;
    return copy.selectionOperationFailed;
  }, [copy]);
  const labels = useMemo<AppGridServerSelectionLabels>(() => ({
    selectAllMatchingLabel: copy.selectAllResultsMatchingFilters,
    resultCountLabel: (count: number) => customerTargetText(copy.valueCustomersMatchTheFilters, format.format(count)),
    description: () => copy.thisSelectsMatchingResultsAcross,
    confirmationTitle: copy.confirmSelectionOfAllMatching,
    confirmationDescription: (count: number) => customerTargetText(copy.allValueResultsMatchingThe, format.format(count)),
    confirmLabel: copy.selectAllMatchingResults,
    cancelLabel: copy.goBack,
    processingLabel: copy.preparingSelection,
    completedLabel: (count: number) => `${customerTargetText(copy.selectionCount, format.format(count))} · ${copy.operationalMatchOnSave}`,
    clearLabel: copy.clearAllSelections,
    errorLabel: copy.selectionOperationFailed,
    sessionErrorLabel: copy.selectionSessionFailed,
    retryLabel: copy.selectionRetry,
    resolveError,
  }), [copy, format, resolveError]);

  const adapter = useMemo<AppGridServerSelectionAdapter<CampaignCustomerRow>>(() => {
    const fail: (code?: string) => never = (code = "promotion.authoring.revision_conflict") => {
      throw new CampaignCustomerApiError(409, code);
    };
    const requireActive = (id: string, revision: number): AppGridServerSelectionSnapshot => {
      const active = activeRef.current;
      if (disposedRef.current || !active || active.selectionId !== id || active.revision !== revision
          || active.state !== "editing") fail();
      return active;
    };
    const ensureNext = (prior: AppGridServerSelectionSnapshot, next: AppGridServerSelectionSnapshot) => {
      if (next.selectionId !== prior.selectionId || next.state !== "editing" || next.revision < prior.revision) fail();
      return next;
    };
    const abandon = async (snapshot: AppGridServerSelectionSnapshot) => {
      activeRef.current = null;
      await binding.adapter.cancel(snapshot.selectionId, snapshot.revision).catch(() => undefined);
    };
    const adopt = async (
      prior: AppGridServerSelectionSnapshot,
      pending: Promise<AppGridServerSelectionSnapshot>,
    ) => {
      const next = ensureNext(prior, await pending);
      const active = activeRef.current;
      if (disposedRef.current || !active || active.selectionId !== prior.selectionId || active.revision !== prior.revision) {
        await abandon(next);
        return fail();
      }
      activeRef.current = next;
      return next;
    };
    const normalizeStaged = (snapshot: AppGridServerSelectionSnapshot) => {
      let staged = workingStagedRef.current;
      if (staged) {
        if (!staged.clear && staged.add.length === 0 && staged.remove.length === 0 && !staged.matching) {
          staged = undefined;
        } else if (staged.clear && staged.add.length === 0 && !staged.matching && referenceRef.current.memberCount === 0) {
          staged = undefined;
        } else {
          staged = { ...staged, effectiveCount: snapshot.selectedCount };
        }
        workingStagedRef.current = staged;
      }
      if (!staged && snapshot.selectedCount !== referenceRef.current.memberCount) fail();
      return staged;
    };
    const applyStagedDelta = (add: readonly string[], remove: readonly string[], selectedCount: number) => {
      const existing = workingStagedRef.current;
      const clear = existing?.clear ?? false;
      const addSet = new Set(existing?.add ?? []);
      const removeSet = new Set(clear ? [] : existing?.remove ?? []);
      for (const raw of add) {
        const id = raw.toLowerCase();
        if (removeSet.has(id)) removeSet.delete(id);
        else addSet.add(id);
      }
      for (const raw of remove) {
        const id = raw.toLowerCase();
        if (addSet.has(id)) addSet.delete(id);
        else if (!clear) removeSet.add(id);
      }
      let next: CustomerSelectionStaged | undefined = {
        clear, add: [...addSet], remove: clear ? [] : [...removeSet], effectiveCount: selectedCount,
      };
      if (!next.clear && next.add.length === 0 && next.remove.length === 0) next = undefined;
      workingStagedRef.current = next;
    };
    const previewMatchingReceipt = async (id: string, revision: number, filter: AppGridSelectionFilterSnapshot) => {
      requireActive(id, revision);
      if (workingStagedRef.current?.matching) fail("customer.matching-reselect-required");
      const filterSnapshot = normalizeCustomerSelectionFilterSnapshot(filter);
      if (!filterSnapshot) fail();
      const result = await binding.previewMatchingReceipt(id, revision, filterSnapshot!);
      const active = activeRef.current;
      if (disposedRef.current || !active || active.selectionId !== id || active.revision !== revision) fail();
      previewReceiptRef.current = { id, revision, key: JSON.stringify(filterSnapshot), result };
      return result;
    };

    return {
      selectedSortSupported: false,
      begin: async () => {
        if (disposedRef.current) fail();
        const lingering = activeRef.current;
        if (lingering) {
          await binding.adapter.cancel(lingering.selectionId, lingering.revision);
          activeRef.current = null;
        }
        workingStagedRef.current = cloneCustomerSelectionStaged(baseStagedRef.current);
        previewReceiptRef.current = null;
        const initial = await binding.adapter.begin();
        if (disposedRef.current) {
          await abandon(initial);
          return fail();
        }
        activeRef.current = initial;
        let current = initial;
        try {
          const staged = workingStagedRef.current;
          if (staged) {
            if (staged.clear && current.selectedCount > 0) {
              current = await adopt(current, binding.adapter.clear(current.selectionId, current.revision));
            }
            for (const batch of chunkAppGridSelectionDelta(staged.add, staged.remove)) {
              current = await adopt(current, binding.adapter.applyDelta(
                current.selectionId, current.revision, batch.add, batch.remove));
            }
            if (staged.matching) {
              const preview = await binding.previewMatchingReceipt(
                current.selectionId, current.revision, staged.matching.filterSnapshot);
              if (disposedRef.current) {
                await abandon(current);
                fail();
              }
              if (preview.matchingCount !== staged.matching.expectedMatchingCount
                  || preview.fingerprint.toLowerCase() !== staged.matching.fingerprint.toLowerCase()) {
                await abandon(current);
                fail("customer.matching-changed");
              }
              current = await adopt(current, binding.adapter.selectAllMatching(
                current.selectionId, current.revision, staged.matching.filterSnapshot, crypto.randomUUID()));
            }
            if (current.selectedCount !== staged.effectiveCount) fail();
          } else if (current.selectedCount !== referenceRef.current.memberCount) {
            fail();
          }
          return { ...current, matchingSnapshotLocked: Boolean(workingStagedRef.current?.matching) };
        } catch (error) {
          const active = activeRef.current;
          if (active && active.selectionId === current.selectionId && active.revision >= current.revision) {
            try {
              await abandon(active);
            } catch { /* keep active for explicit retry/cancel */ }
          }
          throw error;
        }
      },
      readSelectedPage: (id, query) => binding.adapter.readSelectedPage(id, query),
      probe: (id, ids) => binding.adapter.probe(id, ids),
      applyDelta: async (id, revision, add, remove) => {
        const prior = requireActive(id, revision);
        if (workingStagedRef.current?.matching) fail("customer.matching-reselect-required");
        const next = await adopt(prior, binding.adapter.applyDelta(id, revision, add, remove));
        applyStagedDelta(add, remove, next.selectedCount);
        return next;
      },
      previewMatching: async (id, revision, filter) => (await previewMatchingReceipt(id, revision, filter)).matchingCount,
      selectAllMatching: async (id, revision, filter, idempotencyKey) => {
        const prior = requireActive(id, revision);
        if (workingStagedRef.current?.matching) fail("customer.matching-reselect-required");
        const filterSnapshot = normalizeCustomerSelectionFilterSnapshot(filter);
        if (!filterSnapshot) fail();
        const receipt = previewReceiptRef.current;
        if (!receipt || receipt.id !== id || receipt.revision !== revision || receipt.key !== JSON.stringify(filterSnapshot)) {
          fail("promotion.authoring.revision_conflict");
        }
        const matching: CustomerSelectionMatching = {
          filterSnapshot: filterSnapshot!,
          expectedMatchingCount: receipt!.result.matchingCount,
          fingerprint: receipt!.result.fingerprint,
        };
        const next = await adopt(prior, binding.adapter.selectAllMatching(id, revision, filterSnapshot!, idempotencyKey));
        const existing = workingStagedRef.current;
        previewReceiptRef.current = null;
        workingStagedRef.current = {
          clear: existing?.clear ?? false,
          add: [...(existing?.add ?? [])],
          remove: [...(existing?.remove ?? [])],
          matching,
          effectiveCount: next.selectedCount,
        };
        return next;
      },
      clear: async (id, revision) => {
        const prior = requireActive(id, revision);
        const next = await adopt(prior, binding.adapter.clear(id, revision));
        previewReceiptRef.current = null;
        workingStagedRef.current = next.selectedCount === 0 && referenceRef.current.memberCount === 0
          ? undefined
          : { clear: true, add: [], remove: [], effectiveCount: next.selectedCount };
        return next;
      },
      commit: async (id, revision) => {
        const active = requireActive(id, revision);
        const staged = normalizeStaged(active);
        await binding.adapter.cancel(id, active.revision);
        activeRef.current = null;
        if (disposedRef.current) fail();
        previewReceiptRef.current = null;
        baseStagedRef.current = cloneCustomerSelectionStaged(staged);
        workingStagedRef.current = cloneCustomerSelectionStaged(staged);
        return {
          selectionId: referenceRef.current.selectionSetId ?? id,
          selectedCount: active.selectedCount,
        };
      },
      cancel: async (id, revision) => {
        const active = activeRef.current;
        if (active) {
          if (active.selectionId !== id || active.revision !== revision) fail();
          await binding.adapter.cancel(id, revision);
          activeRef.current = null;
        }
        previewReceiptRef.current = null;
        workingStagedRef.current = cloneCustomerSelectionStaged(baseStagedRef.current);
      },
    };
  }, [binding]);

  const queryAdapter = useCallback((query: Parameters<typeof binding.queryAdapter>[0]) => binding.queryAdapter(query), [binding]);
  const serverSelection = useMemo(() => ({ adapter, labels, lockMatchingSnapshot: true }), [adapter, labels]);
  const confirmServerSelection = useCallback((committed: AppGridServerSelectionCommit) => {
    const current = referenceRef.current;
    const staged = cloneCustomerSelectionStaged(baseStagedRef.current);
    onChangeRef.current({
      kind: "operationalSelection",
      campaignId: current.campaignId,
      campaignRevision: current.campaignRevision,
      actorKey: current.actorKey,
      ownerKey: current.ownerKey,
      side: current.side,
      criterionId: current.criterionId,
      selectionSetId: current.selectionSetId,
      setRevision: current.setRevision,
      memberCount: current.memberCount,
      loadState: "loaded",
      intentionallyEmpty: committed.selectedCount === 0,
      ...(staged ? { staged } : {}),
    });
  }, []);

  const effectiveCount = customerSelectionEffectiveCount(reference);
  const status = reference.staged
    ? copy.selectionPendingWorkspaceSave
    : reference.intentionallyEmpty
      ? copy.selectionEmptyConfirmed
      : reference.loadState === "unloaded"
        ? copy.selectionStoredOnServer
        : effectiveCount === 0 ? copy.noCustomersSelectedYet : null;

  return (
    <div className="flex min-w-0 flex-wrap items-center justify-between gap-2 rounded-lg bg-secondary/30 p-2">
      <div className="min-w-0">
        <p className="text-sm font-medium">
          {customerTargetText(copy.selectionCount, format.format(effectiveCount))}
        </p>
        {status ? <p className="mt-0.5 text-xs text-muted">{status}</p> : null}
        {!openable ? <p className="mt-0.5 text-xs text-warning" role="note">{copy.selectionNewCriterionSaveFirst}</p> : null}
      </div>
      <Button type="button" tone="secondary" disabled={!openable} onClick={() => setOpen(true)} data-testid="promotion-customer-open-picker">
        {copy.manageCustomers}
      </Button>
      {openable ? (
        <AppGridSelectionDialog<CampaignCustomerRow>
          open={open}
          onClose={() => setOpen(false)}
          onConfirm={() => undefined}
          title={label}
          description={copy.useQuickAndAdvancedSearch}
          columns={columns}
          queryAdapter={queryAdapter}
          locale={resourceLocale}
          direction={direction}
          culture={culture}
          gridId="grid.promotion.customer-target"
          testId="promotion-customer-picker"
          allLabel={copy.allCustomers}
          selectedLabel={copy.selectedCustomers}
          confirmLabel={copy.confirmSelection}
          cancelLabel={copy.cancel}
          emptyLabel={copy.noCustomersSelectedYet}
          clearLabel={copy.clearAllSelections}
          rowNoun={{ fa: copy.customerRowNoun, en: copy.customerRowNoun }}
          pickerOptions={{ pageSize: 20, single: false, searchDebounceMs: 250 }}
          serverSelection={serverSelection}
          onConfirmServerSelection={confirmServerSelection}
        />
      ) : null}
    </div>
  );
}
