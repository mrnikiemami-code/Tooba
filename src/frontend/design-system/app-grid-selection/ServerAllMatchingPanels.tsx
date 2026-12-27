"use client";

import type { GridServerQuery } from "../data-grid/types.ts";
import { Button } from "../primitives/core.tsx";
import { MessageBox } from "../primitives/overlays.tsx";
import {
  createAppGridSelectionFilterSnapshot, hasAppGridSelectionFilters,
  type AppGridSelectionFilterSnapshot, type AppGridServerSelectionLabels, type AppGridServerSelectionSnapshot,
} from "./server-selection.ts";

type Props = {
  testId: string;
  labels: AppGridServerSelectionLabels;
  currentQuery: GridServerQuery;
  resultTotal: number;
  session: AppGridServerSelectionSnapshot | null;
  preview: { filter: AppGridSelectionFilterSnapshot; count: number } | null;
  showAction: boolean;
  confirmationOpen: boolean;
  completed: boolean;
  busy: boolean;
  readPending: boolean;
  locked: boolean;
  onPreview: () => void;
  onCancelPreview: () => void;
  onConfirm: () => void;
  onClear: () => void;
};

/** Presentation only: selection sessions, state, and mutations remain owned by the dialog. */
export function ServerAllMatchingPanels({
  testId, labels, currentQuery, resultTotal, session, preview, showAction, confirmationOpen,
  completed, busy, readPending, locked, onPreview, onCancelPreview, onConfirm, onClear,
}: Props) {
  const description = labels.description(resultTotal, hasAppGridSelectionFilters(createAppGridSelectionFilterSnapshot(currentQuery)));
  return (
    <>
      {(showAction || completed) && session ? (
        <div className="flex shrink-0 flex-wrap items-center justify-between gap-2" data-testid={`${testId}-server-all-matching-action`}>
          <div className="min-w-0 text-sm">
            {completed ? (
              <p className="font-medium" data-testid={`${testId}-server-all-matching-completed`}>{labels.completedLabel(session.selectedCount)}</p>
            ) : (
              <><p className="font-medium">{labels.resultCountLabel(resultTotal)}</p>
              {description ? <p className="text-xs text-muted">{description}</p> : null}</>
            )}
          </div>
          {completed ? (
            <Button type="button" tone="danger" disabled={busy || Boolean(preview) || locked} onClick={onClear} data-testid={`${testId}-server-clear-all-matching`}>
              {labels.clearLabel}
            </Button>
          ) : (
            <Button type="button" tone="primary" disabled={resultTotal <= 0 || busy || readPending || Boolean(preview) || locked} onClick={onPreview} data-testid={`${testId}-server-select-all-matching`}>
              {labels.selectAllMatchingLabel}
            </Button>
          )}
        </div>
      ) : null}

      {preview ? (
        <MessageBox tone="warning" open={confirmationOpen} title={labels.confirmationTitle}
          text={labels.confirmationDescription(preview.count, hasAppGridSelectionFilters(preview.filter))}
          testId={`${testId}-server-all-matching-confirmation`}
          onClose={() => { if (!busy) onCancelPreview(); }}
          actions={<>
            <Button type="button" tone="secondary" disabled={busy} onClick={onCancelPreview}>{labels.cancelLabel}</Button>
            <Button type="button" tone="primary" disabled={busy || !session} onClick={onConfirm}>{busy ? labels.processingLabel : labels.confirmLabel}</Button>
          </>}
        />
      ) : null}
    </>
  );
}
