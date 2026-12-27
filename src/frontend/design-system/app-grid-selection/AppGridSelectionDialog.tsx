"use client";

import { AppDataGrid } from "../app-data-grid/AppDataGrid.tsx";
import { Button } from "../primitives/core.tsx";
import { Dialog, MessageBox, ToastRegion } from "../primitives/overlays.tsx";
import { ServerAllMatchingPanels } from "./ServerAllMatchingPanels.tsx";
import { useAppGridSelectionDialog } from "./useAppGridSelectionDialog.ts";
import type { AppGridSelectionDialogProps } from "./dialog-types.ts";

export type { AppGridSelectionFilterSnapshot } from "./server-selection.ts";
export type {
  AppGridServerSelectionAdapter,
  AppGridServerSelectionCommit,
  AppGridServerSelectionLabels,
  AppGridServerSelectionSnapshot,
} from "./server-selection.ts";
export type { AppGridSelectionDialogProps, AppGridSelectionSnapshot, AppGridSelectionConfirmation, AppGridSelectionAllMatchingAction } from "./dialog-types.ts";

/** Reusable AppDataGrid selection dialog; no parallel grid or data adapter. */
export function AppGridSelectionDialog<T extends { id: string }>(props: AppGridSelectionDialogProps<T>) {
  const {
    open, closeDialog, title, direction, culture, testId, description, readOnly, tab, switchTab, matchingLocked,
    serverBusy, serverPreview, retryDelta, serverCommittedRef, allLabel, selectedLabel, count, serverSelection,
    onConfirmServerSelection, currentQuery, resultTotal, serverSession, allMatchingConfirmOpen, serverAllMatchingCompleted,
    serverReadPending, serverSyncing, boundedMatching, allMatchingAction, allMatching, allMatchingLoading,
    setAllMatchingConfirmOpen, setServerPreview, setAllMatching, setSelectionNotice, setAllMatchingError, setServerBeginAttempt,
    userSelection, allGrid, selectedGrid, rowNoun, gridSelectedIds, pickerQuery, pickerCapabilities, candidateRefresh,
    effectivePickerOptions, onQueryPageSelection, onSelectionChanged, onRowsChanged, selectedRows, openServerPreview,
    selectAllMatching, selectBoundedMatching, clearSelection, confirm, dismissFeedback, feedbackError, selectionNotice,
    confirmLabel, cancelLabel, emptyLabel, clearLabel, pickerOptions, onConfirmSelection,
  } = useAppGridSelectionDialog(props);
  return (
    <Dialog open={open} onClose={() => void closeDialog()} title={title} showCloseButton={false} size="2xl" contained>
      <div className="flex min-h-0 flex-1 flex-col gap-3" data-testid={testId} data-app-grid-contained="" dir={direction} lang={culture}>
        {description ? <p className="text-xs text-muted">{description}</p> : null}

        {!readOnly ? <div className="flex shrink-0 flex-wrap items-center gap-2" role="tablist" aria-label={title}>
          <Button type="button" role="tab" aria-selected={tab === "all"} tone={tab === "all" ? "primary" : "ghost"} className="min-h-9 px-3 text-xs" disabled={matchingLocked || serverBusy || Boolean(serverPreview) || Boolean(retryDelta) || serverCommittedRef.current} onClick={() => switchTab("all")} data-testid={`${testId}-tab-all`}>
            {allLabel}
          </Button>
          <Button type="button" role="tab" aria-selected={tab === "selected"} tone={tab === "selected" ? "primary" : "ghost"} className="min-h-9 px-3 text-xs" disabled={matchingLocked || serverBusy || Boolean(serverPreview) || Boolean(retryDelta) || serverCommittedRef.current} onClick={() => switchTab("selected")} data-testid={`${testId}-tab-selected`}>
            {selectedLabel} ({count.toLocaleString(culture)})
          </Button>
        </div> : null}

        {serverSelection && !readOnly ? (
          <ServerAllMatchingPanels
            testId={testId} labels={serverSelection.labels} currentQuery={currentQuery} resultTotal={resultTotal}
            session={serverSession} preview={serverPreview} showAction={Boolean(onConfirmServerSelection && tab === "all" && !matchingLocked)}
            confirmationOpen={open && allMatchingConfirmOpen && !feedbackError} completed={serverAllMatchingCompleted}
            busy={serverBusy} readPending={serverReadPending} locked={Boolean(retryDelta) || serverCommittedRef.current}
            onPreview={() => void openServerPreview()} onConfirm={() => void selectAllMatching()}
            onCancelPreview={() => { setAllMatchingConfirmOpen(false); setServerPreview(null); }}
            onClear={() => void clearSelection()}
          />
        ) : null}

        {!readOnly && !serverSelection && boundedMatching && tab === "all" ? (
          <div className="flex flex-wrap items-center gap-2">
            <Button type="button" tone="secondary" data-testid={testId + "-bounded-all"}
              disabled={allMatchingLoading || resultTotal <= 0 || resultTotal > boundedMatching.maximum}
              onClick={() => void selectBoundedMatching()}>{boundedMatching.label}</Button>
            {resultTotal > boundedMatching.maximum && <p className="text-xs text-muted">{boundedMatching.limitLabel}</p>}
          </div>
        ) : null}
        {!readOnly && !serverSelection && allMatchingAction && onConfirmSelection && (tab === "all" || allMatching) ? (
          <div className="flex shrink-0 flex-wrap items-center justify-between gap-2" data-testid={`${testId}-all-matching-action`}>
            <div className="min-w-0 text-sm">
              {allMatching ? (
                <div data-testid={`${testId}-all-matching-selected`}>
                  <p className="font-medium">{allMatchingAction.completedLabel(allMatching.selectedCount)}</p>
                  <p className="text-xs text-muted">{allMatchingAction.previewOnlyLabel}</p>
                </div>
              ) : (
                <><p className="font-medium">{allMatchingAction.resultCountLabel(resultTotal)}</p>
                {allMatchingAction.description(resultTotal) ? <p className="text-xs text-muted">{allMatchingAction.description(resultTotal)}</p> : null}</>
              )}
            </div>
            {allMatching ? (
              <Button type="button" tone="danger" disabled={allMatchingLoading} onClick={() => { setAllMatching(null); setSelectionNotice(null); }} data-testid={`${testId}-clear-all-matching`}>
                {allMatchingAction.clearLabel}
              </Button>
            ) : (
              <Button type="button" tone="primary" disabled={resultTotal <= 0 || allMatchingLoading}
                onClick={() => { setAllMatchingConfirmOpen(true); setAllMatchingError(null); }}
                data-testid={`${testId}-select-all-matching`}>
                {allMatchingAction.label}
              </Button>
            )}
          </div>
        ) : null}

        {!readOnly && !serverSelection && allMatchingAction ? (
          <MessageBox tone="warning" open={open && allMatchingConfirmOpen && !feedbackError}
            title={allMatchingAction.confirmationTitle}
            text={allMatchingAction.confirmationDescription(resultTotal)}
            testId={`${testId}-all-matching-confirmation`}
            onClose={() => { if (!allMatchingLoading) setAllMatchingConfirmOpen(false); }}
            actions={<>
              <Button type="button" tone="secondary" disabled={allMatchingLoading} onClick={() => setAllMatchingConfirmOpen(false)}>{allMatchingAction.cancelLabel}</Button>
              <Button type="button" tone="primary" disabled={allMatchingLoading} onClick={() => void selectAllMatching()}>{allMatchingLoading ? allMatchingAction.processingLabel : allMatchingAction.confirmLabel}</Button>
            </>}
          />
        ) : null}

        <MessageBox tone="danger" open={open && Boolean(feedbackError)} title={title} text={feedbackError ?? ""}
          closeLabel={cancelLabel} testId={`${testId}-feedback`} onClose={dismissFeedback} />
        <ToastRegion message={open && !feedbackError ? selectionNotice : null} />
        {serverSelection && retryDelta && serverSelection.labels.retryLabel ? <Button type="button" disabled={serverBusy} onClick={retryDelta}>{serverSelection.labels.retryLabel}</Button> : null}
        {serverSelection && !serverSession && !serverBusy && serverSelection.labels.retryLabel ? (
          <Button type="button" onClick={() => setServerBeginAttempt(attempt => attempt + 1)}>
            {serverSelection.labels.retryLabel}
          </Button>
        ) : null}

        <div
          className="min-h-0 flex-1 overflow-auto overscroll-contain"
          data-testid={`${testId}-grid`}
          inert={Boolean((boundedMatching && allMatchingLoading) || (serverSelection && (serverBusy || serverPreview || retryDelta || serverCommittedRef.current)))}
          onPointerDown={(event) => {
            if ((event.target as Element).closest(".ag-selection-checkbox")) userSelection.current = true;
          }}
        >
          {!open || matchingLocked || (serverSelection && !serverSession) ? null : (readOnly || tab === "all") ? (
            <AppDataGrid
              {...allGrid}
              autoHeight
              culture={culture}
              key={pickerOptions ? "picker-all" : undefined}
              rowCountNoun={rowNoun}
              selectedRowIds={gridSelectedIds}
              defaultQuery={pickerOptions ? pickerQuery : undefined}
              capabilities={pickerOptions ? pickerCapabilities : undefined}
              refreshToken={readOnly?.refreshToken ?? (serverSelection ? (serverSelection.stableCandidatePage ? candidateRefresh : serverSession?.revision) : undefined)}
              pickerOptions={effectivePickerOptions}
              onUserSelectionChanged={!readOnly && pickerOptions ? onQueryPageSelection : undefined}
              onSelectionChanged={!readOnly && !pickerOptions ? onSelectionChanged : undefined}
              onRowsChanged={onRowsChanged}
            />
          ) : (serverSelection ? count === 0 : selectedRows.length === 0) ? (
            !serverSelection && allMatching ? (
              <p className="rounded-ds border border-border p-4 text-sm text-muted">
                {allMatchingAction?.completedLabel(allMatching.selectedCount)} — {allMatchingAction?.previewOnlyLabel}
              </p>
            ) : (
              <p className="rounded-ds border border-border p-4 text-sm text-muted">{emptyLabel}</p>
            )
          ) : (
            <AppDataGrid
              {...selectedGrid}
              autoHeight
              culture={culture}
              key={pickerOptions ? "picker-selected" : undefined}
              rowCountNoun={rowNoun}
              selectedRowIds={gridSelectedIds}
              defaultQuery={pickerOptions ? pickerQuery : undefined}
              capabilities={pickerOptions ? pickerCapabilities : undefined}
              refreshToken={serverSelection ? serverSession?.revision : undefined}
              pickerOptions={effectivePickerOptions}
              onUserSelectionChanged={pickerOptions ? onQueryPageSelection : undefined}
              onSelectionChanged={pickerOptions ? undefined : onSelectionChanged}
              onRowsChanged={onRowsChanged}
            />
          )}
        </div>

        <div className="flex shrink-0 flex-wrap items-center justify-between gap-2 border-t border-border pt-3">
          {readOnly ? (
            <span className="text-xs text-muted" data-testid={`${testId}-total-count`}>{readOnly.countLabel ? readOnly.countLabel(resultTotal) : String(resultTotal)}</span>
          ) : (
          <span className="text-xs text-muted" data-testid={`${testId}-count`}>
            {serverSelection?.stableCandidatePage ? <span aria-live="polite" aria-label={serverSyncing ? serverSelection.labels.processingLabel : undefined} data-testid={`${testId}-syncing`} data-active={serverSyncing ? "true" : "false"} className={`me-1 inline-block size-2 align-middle rounded-full ${serverSyncing ? "bg-primary" : "bg-transparent"}`} /> : null}
            {selectedLabel}: {count.toLocaleString(culture)}
            {!serverSelection && allMatching ? ` · ${allMatchingAction?.completedLabel(allMatching.selectedCount) ?? ""}` : ""}
          </span>
          )}
          <div className="flex gap-2">
            {readOnly ? (
              <Button type="button" tone="secondary" onClick={() => void closeDialog()} data-testid={`${testId}-close`}>{readOnly.closeLabel ?? cancelLabel}</Button>
            ) : null}
            {!readOnly && serverSelection?.stableCandidatePage ? (
              <Button
                type="button"
                tone="danger"
                data-testid={`${testId}-clear`}
                disabled={count <= 0 || serverAllMatchingCompleted || serverBusy || Boolean(serverPreview) || Boolean(retryDelta) || serverCommittedRef.current}
                onClick={() => void clearSelection()}
              >
                {serverSelection.labels.clearLabel}
              </Button>
            ) : null}
            {!readOnly && (serverSelection ? !serverSelection.stableCandidatePage && count > 0 && !serverAllMatchingCompleted : Boolean(clearLabel && count > 0)) ? (
              <Button
                type="button"
                tone="danger"
                disabled={serverBusy || Boolean(serverPreview) || Boolean(retryDelta) || serverCommittedRef.current}
                onClick={() => void clearSelection()}
              >
                {serverSelection ? serverSelection.labels.clearLabel : clearLabel}
              </Button>
            ) : null}
            {!readOnly ? <Button type="button" tone="secondary" disabled={serverBusy} onClick={() => void closeDialog()} data-testid={`${testId}-cancel`}>
              {cancelLabel}
            </Button> : null}
            {!readOnly ? <Button
              type="button"
              disabled={Boolean(boundedMatching && allMatchingLoading) || Boolean(pickerOptions?.single && count > 1) || serverBusy || Boolean(serverSelection && (!serverSession || !onConfirmServerSelection || serverPreview || retryDelta))}
              onClick={() => void confirm()}
              data-testid={`${testId}-confirm`}
            >
              {serverBusy && serverSelection ? serverSelection.labels.processingLabel : confirmLabel}
            </Button> : null}
          </div>
        </div>
      </div>
    </Dialog>
  );
}
