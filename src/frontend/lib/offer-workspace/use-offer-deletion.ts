"use client";
import { useCallback, useMemo, useRef, useState } from "react";
import { toast } from "react-toastify";
import type { GridBulkAction } from "../../design-system/data-grid";
import type { OfferListMessages } from "./i18n";
import { deletionSucceeded, type OfferDeleteIntent, type OfferDeleteItemResult } from "./offer-deletion-api";

type Row = { offerId: string; sellerSku: string | null; productTitle: string };
type Client = {
  single(item: OfferDeleteIntent): Promise<OfferDeleteItemResult>;
  bulk(items: OfferDeleteIntent[]): Promise<OfferDeleteItemResult[]>;
};
type Outcome = { ok: boolean; message: string };
type Pending = { items: OfferDeleteIntent[]; labels: Map<string, string>; bulk: boolean; resolve?: (value: Outcome) => void };

export function useOfferDeletion<T extends Row>(client: Client, toIntent: (row: T) => Omit<OfferDeleteIntent, "operationId">,
  enabled: boolean, t: OfferListMessages, formatCount: (n: number) => string) {
  const [pending, setPending] = useState<Pending | null>(null);
  const active = useRef<Pending | null>(null);
  const running = useRef(false);
  const [busy, setBusy] = useState(false);
  const [feedback, setFeedback] = useState<string | null>(null);
  const [refreshToken, setRefreshToken] = useState(0);
  const [removedIds, setRemovedIds] = useState<string[]>([]);
  const reason = useCallback((code: string | null) =>
    code === "offer.delete.protected" ? t.deleteProtected :
    code === "offer.delete.history_unknown" ? t.deleteHistoryUnknown :
    code === "concurrency.conflict" ? t.deleteVersionConflict : t.deleteFailed, [t]);
  const open = useCallback((rows: T[], bulk: boolean, resolve?: (value: Outcome) => void) => {
    if (!enabled || active.current || running.current || rows.length < 1 || rows.length > 100) {
      resolve?.({ ok: false, message: t.deleteFailed });
      return;
    }
    const unique = [...new Map(rows.map(row => [row.offerId, row])).values()];
    const intents = unique.map(row => toIntent(row));
    if (intents.some(intent => !intent.expectedVersion)) {
      setFeedback(t.deleteVersionConflict);
      setRefreshToken(value => value + 1);
      resolve?.({ ok: false, message: t.deleteVersionConflict });
      return;
    }
    const next = {
      items: intents.map(intent => ({ ...intent, operationId: crypto.randomUUID() })),
      labels: new Map(unique.map(row => [row.offerId, row.sellerSku || row.productTitle || row.offerId])),
      bulk, resolve,
    };
    active.current = next;
    setPending(next);
  }, [enabled, t, toIntent]);
  const onDelete = useCallback((row: T) => open([row], false), [open]);
  const bulkActions = useMemo<GridBulkAction<T>[]>(() => enabled ? [{
    id: "delete", label: t.deleteSelected, requiresConfirmation: false,
    isAvailable: rows => rows.length > 0 && rows.length <= 100 && !pending && !busy,
    execute: rows => new Promise(resolve => open(rows, true, resolve)),
  }] : [], [enabled, t, pending, busy, open]);
  const closeConfirm = useCallback(() => {
    if (running.current) return;
    active.current?.resolve?.({ ok: false, message: t.cancel });
    active.current = null;
    setPending(null);
  }, [t]);
  const confirm = useCallback(async () => {
    const current = active.current;
    if (!current || running.current || !enabled) return;
    running.current = true;
    setBusy(true);
    try {
      const items = current.bulk ? await client.bulk(current.items) : [await client.single(current.items[0]!)];
      const succeeded = items.filter(deletionSucceeded);
      const failed = items.filter(item => !deletionSucceeded(item));
      // Always reread after attempted mutation, including ambiguous transport and mixed outcomes.
      setRemovedIds(succeeded.map(item => item.offerId));
      setRefreshToken(value => value + 1);
      if (succeeded.length) toast.success(t.deleteSuccess + (current.bulk ? " (" + formatCount(succeeded.length) + ")" : ""), {
        autoClose: 3000, pauseOnHover: false, pauseOnFocusLoss: false, closeOnClick: true,
      });
      if (failed.length) setFeedback((current.bulk ? t.deletePartial + " (" + formatCount(failed.length) + "/" + formatCount(items.length) + ")\n" : "")
        + failed.map(item => (current.labels.get(item.offerId) ?? item.offerId) + ": " + reason(item.errorCode)).join("\n"));
      current.resolve?.({ ok: failed.length === 0, message: failed.length ? t.deletePartial : t.deleteSuccess });
    } catch {
      setRefreshToken(value => value + 1);
      setFeedback(t.deleteFailed);
      current.resolve?.({ ok: false, message: t.deleteFailed });
    } finally {
      running.current = false;
      active.current = null;
      setPending(null);
      setBusy(false);
    }
  }, [client, enabled, formatCount, reason, t]);
  return { pending, busy, feedback, clearFeedback: () => setFeedback(null), refreshToken, removedIds, onDelete, bulkActions, closeConfirm, confirm };
}
