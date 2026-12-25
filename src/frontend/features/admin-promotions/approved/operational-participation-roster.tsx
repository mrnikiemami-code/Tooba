"use client";

import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { AppGridSelectionDialog, Badge, Button, MessageBox } from "../../../design-system";
import type { GridColumnDef, GridServerQuery } from "../../../design-system/data-grid/types";
import { useLocale, type useRegistryLocale } from "../../../lib/i18n/locale-context.tsx";
import { promotionReferenceMessagesFor } from "../../../lib/i18n/messages.ts";
import { excludeCampaignParticipant, readCampaignParticipationRoster, type CampaignParticipationRequest,
  type ParticipationRosterRow, type ParticipationRosterStatus } from "../api/campaign-participation-api.ts";
import { ROLE_KEYS, STATUS_KEYS, statusTone, type Messages, type CandidateStatus } from "./preview-funding-labels.ts";

type Row = ParticipationRosterRow & { id: string };
type Registry = ReturnType<typeof useRegistryLocale>;
const candidateStatus = (status: ParticipationRosterStatus): CandidateStatus =>
  status === "expired" ? "noResponse" : status === "superseded" || status === "excluded" ? "changed" : status;

export function OperationalParticipationRoster({ campaignId, revision, request, messages, registry, fmt,
  canMutate, onClose, onChanged }: {
  campaignId: string; revision: number; request: CampaignParticipationRequest;
  messages: Messages; registry: Registry; fmt: Intl.NumberFormat; canMutate: boolean;
  onClose: () => void; onChanged: () => void;
}) {
  const locale = useLocale();
  const { culture, direction } = registry.locale;
  const ref = promotionReferenceMessagesFor(culture);
  const [refresh, setRefresh] = useState(0);
  const [selected, setSelected] = useState<Row | null>(null);
  const [busy, setBusy] = useState(false);
  const [pageReady, setPageReady] = useState(false);
  const [failure, setFailure] = useState(false);
  const read = useRef<AbortController | null>(null);
  const mutation = useRef<AbortController | null>(null);
  const active = useRef(true);
  useEffect(() => {
    active.current = true;
    return () => { active.current = false; read.current?.abort(); mutation.current?.abort(); };
  }, []);

  const queryAdapter = useCallback(async (query: GridServerQuery) => {
    read.current?.abort();
    const controller = new AbortController();
    read.current = controller;
    setPageReady(false);
    try {
      const page = await readCampaignParticipationRoster({ campaignId, owner: { kind: "platform" } }, revision,
        query.page, query.search ?? "", request, controller.signal);
      if (controller.signal.aborted || !active.current) throw new Error(messages.participationLoadFailed);
      setPageReady(true);
      return { rows: page.rows.map(row => ({ ...row, id: row.sellerPartyId })), total: page.totalCount };
    } catch {
      if (!controller.signal.aborted && active.current) setPageReady(false);
      throw new Error(messages.participationLoadFailed);
    }
  }, [campaignId, revision, request, messages.participationLoadFailed]);

  const askExclude = useCallback((row: Row) => {
    if (canMutate && pageReady && !busy && row.canExclude) { setFailure(false); setSelected(row); }
  }, [canMutate, pageReady, busy]);
  const confirm = async () => {
    if (!selected || !selected.canExclude || !canMutate || !pageReady || mutation.current) return;
    const controller = new AbortController();
    mutation.current = controller;
    setBusy(true);
    setFailure(false);
    try {
      await excludeCampaignParticipant({ campaignId, owner: { kind: "platform" } }, revision,
        selected.sellerPartyId, request, controller.signal);
      if (!active.current || controller.signal.aborted) return;
      setSelected(null);
      setPageReady(false);
      setRefresh(n => n + 1);
      onChanged();
    } catch {
      if (!active.current || controller.signal.aborted) return;
      setSelected(null);
      setFailure(true);
      setPageReady(false);
      // The outcome may be ambiguous after a network failure. Re-read, never optimistically mutate.
      setRefresh(n => n + 1);
      onChanged();
    } finally {
      if (active.current && mutation.current === controller) { mutation.current = null; setBusy(false); }
    }
  };

  const columns = useMemo<GridColumnDef<Row>[]>(() => [
    { id: "name", header: messages.participationColName, accessor: row => row.displayName ?? messages.participationNameUnavailable,
      width: 300, minWidth: 160, sortable: false, filterable: false, hideable: false, resizable: false, reorderable: false },
    { id: "role", header: messages.participationColRole, accessor: row => row.roles.map(role => messages[ROLE_KEYS[role]]).join(" · "),
      width: 170, minWidth: 100, sortable: false, filterable: false, hideable: false, resizable: false, reorderable: false },
    { id: "status", header: messages.participationColStatus, accessor: row => row.status === "excluded"
        ? messages.participationStatusExcluded : messages[STATUS_KEYS[candidateStatus(row.status)]],
      cell: row => <Badge tone={row.status === "excluded" ? "neutral" : statusTone(candidateStatus(row.status))}>
        {row.status === "excluded" ? messages.participationStatusExcluded : messages[STATUS_KEYS[candidateStatus(row.status)]]}
      </Badge>, width: 180, minWidth: 120, sortable: false, filterable: false, hideable: false, resizable: false, reorderable: false },
    { id: "action", header: messages.participationColAction, accessor: () => "",
      cell: row => row.canExclude ? <Button type="button" tone="danger" className="min-h-8 px-2 text-xs"
        disabled={busy || !canMutate || !pageReady} onClick={() => askExclude(row)}
        data-testid="participation-exclude-seller">{messages.participationExclude}</Button> : null,
      width: 180, minWidth: 120, sortable: false, filterable: false, hideable: false, resizable: false, reorderable: false },
  ], [messages, busy, canMutate, pageReady, askExclude]);

  return <>
    <AppGridSelectionDialog<Row> open onClose={() => { if (!busy) onClose(); }} onConfirm={() => undefined}
      title={messages.participationViewSellers} columns={columns} queryAdapter={queryAdapter}
      locale={locale} direction={direction} culture={culture}
      gridId="promotion-confirmed-participation-roster" testId="participation-seller-list"
      allLabel={ref.refAll} selectedLabel={ref.refSelected} confirmLabel={ref.refConfirm} cancelLabel={ref.refCancel}
      emptyLabel={messages.participationEmpty} rowNoun={{ fa: ref.refRowNoun, en: ref.refRowNoun }}
      pickerOptions={{ pageSize: 20, searchDebounceMs: 300 }}
      readOnly={{ closeLabel: messages.participationClose, countLabel: total => fmt.format(total) + " " + ref.refRowNoun,
        refreshToken: refresh }} />
    <MessageBox open={selected !== null && canMutate} title={messages.participationExclude}
      text={selected ? (selected.displayName ?? messages.participationNameUnavailable) + " — " + messages.participationExcludeConfirm : messages.participationExcludeConfirm} onClose={() => { if (!busy) setSelected(null); }}
      testId="participation-exclude-confirmation" actions={<>
        <Button type="button" tone="secondary" disabled={busy} onClick={() => setSelected(null)}>{ref.refCancel}</Button>
        <Button type="button" tone="danger" disabled={busy || !canMutate || !pageReady}
          onClick={() => void confirm()}>{messages.participationExclude}</Button>
      </>} />
    <MessageBox open={failure} title={messages.participationTitle} text={messages.participationExcludeFailed}
      closeLabel={messages.participationClose} onClose={() => setFailure(false)} />
  </>;
}
