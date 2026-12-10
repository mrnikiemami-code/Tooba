"use client";

import type { GridServerQuery } from "../data-grid/types.ts";
import { Button } from "../primitives/core.tsx";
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
  return (
    <>
      {showAction ? (
        <section className="rounded-ds border border-primary/30 bg-primary/5 p-3" data-testid={`${testId}-server-all-matching-action`}>
          <div className="flex min-w-0 flex-col gap-3 sm:flex-row sm:items-center sm:justify-between">
            <div className="min-w-0">
              <p className="text-sm font-semibold">{labels.resultCountLabel(resultTotal)}</p>
              <p className="mt-1 text-xs text-muted">
                {labels.description(
                  resultTotal,
                  hasAppGridSelectionFilters(createAppGridSelectionFilterSnapshot(currentQuery)),
                )}
              </p>
            </div>
            <Button
              type="button"
              tone="secondary"
              disabled={resultTotal <= 0 || busy || readPending || Boolean(preview) || locked || !session}
              className="shrink-0 text-sm"
              onClick={onPreview}
              data-testid={`${testId}-server-select-all-matching`}
            >
              {labels.selectAllMatchingLabel}
            </Button>
          </div>
        </section>
      ) : null}

      {confirmationOpen && preview ? (
        <section className="rounded-ds border border-warning/40 bg-warning/5 p-3" data-testid={`${testId}-server-all-matching-confirmation`}>
          <p className="text-sm font-semibold">{labels.confirmationTitle}</p>
          <p className="mt-1 text-xs text-muted">
            {labels.confirmationDescription(
              preview.count,
              hasAppGridSelectionFilters(preview.filter),
            )}
          </p>
          <div className="mt-3 flex flex-wrap justify-end gap-2">
            <Button type="button" tone="ghost" disabled={busy} onClick={onCancelPreview}>
              {labels.cancelLabel}
            </Button>
            <Button type="button" disabled={busy || !session} onClick={onConfirm}>
              {busy ? labels.processingLabel : labels.confirmLabel}
            </Button>
          </div>
        </section>
      ) : null}

      {completed && session ? (
        <section className="rounded-ds border border-success/30 bg-success/5 p-3" role="status" data-testid={`${testId}-server-all-matching-completed`}>
          <div className="flex min-w-0 items-start justify-between gap-3">
            <p className="text-sm font-semibold">{labels.completedLabel(session.selectedCount)}</p>
            <Button type="button" tone="ghost" className="shrink-0 text-xs" disabled={busy || Boolean(preview) || locked} onClick={onClear}>
              {labels.clearLabel}
            </Button>
          </div>
        </section>
      ) : null}
    </>
  );
}
