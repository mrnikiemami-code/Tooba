"use client";

import { giftSides, useReplacementTitles, type GiftTitle } from "./use-replacement-titles.ts";
import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { AppGridSelectionDialog, Badge, Button, MessageBox } from "../../../design-system";
import type { GridColumnDef, GridServerQuery } from "../../../design-system/data-grid/types";
import { useLocale, type useRegistryLocale } from "../../../lib/i18n/locale-context.tsx";
import { promotionReferenceMessagesFor } from "../../../lib/i18n/messages.ts";
import { promotionPreviewText } from "../../../lib/i18n/promotion-preview-messages.ts";
import { formatSellerParticipationDate, formatSellerParticipationMinor } from "../../../lib/i18n/seller-participation-messages.ts";
import {
  decideCampaignGiftReplacement, excludeCampaignParticipant, readCampaignParticipationRoster,
  type CampaignParticipationRequest, type ParticipationGiftReplacementSide,
  type ParticipationRosterRow, type ParticipationRosterStatus,
} from "../api/campaign-participation-api.ts";
import { ROLE_KEYS, STATUS_KEYS, statusTone, type Messages, type CandidateStatus } from "./preview-funding-labels.ts";

type Row = ParticipationRosterRow & { id: string };
type Registry = ReturnType<typeof useRegistryLocale>;
const candidateStatus = (status: ParticipationRosterStatus): CandidateStatus =>
  status === "expired" ? "noResponse" : status === "superseded" || status === "excluded" ? "changed" : status;

function partyLabel(partyType: string, messages: Messages): string {
  switch (partyType) {
    case "platform": return messages.participationGiftPartyPlatform;
    case "seller": return messages.participationGiftPartySeller;
    case "partner": return messages.participationGiftPartyPartner;
    default: return partyType;
  }
}

function GiftSideView({ giftTitle, side, title, messages, locale, testId }: {
  giftTitle: GiftTitle;
  side: ParticipationGiftReplacementSide; title: string; messages: Messages;
  locale: Registry["locale"]; testId: string;
}) {
  const money = (value: number) =>
    formatSellerParticipationMinor(value, side.currency, locale.culture, side.currencyDecimalPlaces);
  const kind = side.rowKind === "bundle" ? messages.participationGiftKindBundle : messages.participationGiftKindOffer;
  const reference = giftTitle(side);
  return (
    <div data-testid={testId} className="min-w-0 rounded-ds border border-border p-2 text-xs">
      <p className="font-bold">{title}</p>
      <dl className="mt-1 grid gap-1 sm:grid-cols-2">
        <div>
          <dt className="text-muted">{messages.participationGiftItem}</dt>
          <dd>
            {kind}
            <span className="block break-words" dir="auto">{reference}</span>
          </dd>
        </div>
        <div>
          <dt className="text-muted">{messages.participationGiftQuantity}</dt>
          <dd className="tabular-nums">{new Intl.NumberFormat(locale.culture, { maximumFractionDigits: 6 }).format(side.quantity)}</dd>
        </div>
        <div>
          <dt className="text-muted">{messages.participationGiftTotal}</dt>
          <dd className="tabular-nums" dir="ltr">{money(side.totalMinor)}</dd>
        </div>
        <div>
          <dt className="text-muted">{messages.participationGiftCustomerCharge}</dt>
          <dd className="tabular-nums" dir="ltr">{money(side.customerChargeMinor)}</dd>
        </div>
      </dl>
      <div className="mt-1">
        <p className="text-muted">{messages.participationGiftShares}</p>
        <ul className="space-y-0.5">
          {side.shares.map(share => (
            <li key={`${share.allocationId}:${share.allocationOrder}`} className="flex flex-wrap items-center gap-x-1.5">
              <span>{partyLabel(share.partyType, messages)}</span>
              {share.partyId ? <span className="break-all font-mono text-[10px] text-muted" dir="ltr">{share.partyId}</span> : null}
              <span className="tabular-nums text-muted">
                {new Intl.NumberFormat(locale.culture, { style: "percent", maximumFractionDigits: 2 }).format(share.shareBps / 10000)}
              </span>
              <span className="tabular-nums" dir="ltr">{money(share.shareAmountMinor)}</span>
            </li>
          ))}
        </ul>
      </div>
    </div>
  );
}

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
  const [review, setReview] = useState<Row | null>(null);
  const [busy, setBusy] = useState(false);
  const [pageReady, setPageReady] = useState(false);
  const [failure, setFailure] = useState(false);
  const [decisionFailure, setDecisionFailure] = useState(false);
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
  const askReview = useCallback((row: Row) => {
    if (pageReady && !busy && (row.pendingGiftReplacement || row.giftReplacementHistory.length || row.effectiveGiftReplacement)) { setDecisionFailure(false); setReview(row); }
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
  const decide = async (approve: boolean) => {
    const pending = review?.pendingGiftReplacement;
    if (!pending || !review || !canMutate || !pageReady || mutation.current) return;
    const controller = new AbortController();
    mutation.current = controller;
    setBusy(true);
    setDecisionFailure(false);
    try {
      await decideCampaignGiftReplacement({ campaignId, owner: { kind: "platform" } }, {
        requestId: pending.requestId, proposalId: pending.proposalId,
        proposalVersion: pending.proposalVersion, termsFingerprint: pending.termsFingerprint,
      }, approve, request, controller.signal);
      if (!active.current || controller.signal.aborted) return;
      setReview(null);
      setPageReady(false);
      setRefresh(n => n + 1);
      onChanged();
    } catch {
      if (!active.current || controller.signal.aborted) return;
      setReview(null);
      setDecisionFailure(true);
      setPageReady(false);
      setRefresh(n => n + 1);
      onChanged();
    } finally {
      if (active.current && mutation.current === controller) { mutation.current = null; setBusy(false); }
    }
  };

  const giftLabel = useCallback((row: Row): string => {
    if (row.pendingGiftReplacement) return messages.participationGiftPending;
    if (row.effectiveGiftReplacement) return messages.participationGiftApproved;
    if (row.giftReplacementHistory.length > 0) {
      return promotionPreviewText(messages.participationGiftHistoryCount, { count: fmt.format(row.giftReplacementHistory.length) });
    }
    return messages.participationGiftNone;
  }, [messages, fmt]);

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
    { id: "gift", header: messages.participationColGift, accessor: row => giftLabel(row),
      cell: row => row.pendingGiftReplacement ? <Badge tone="warning">{messages.participationGiftPending}</Badge>
        : row.effectiveGiftReplacement ? <Badge tone="success">{messages.participationGiftApproved}</Badge>
          : row.giftReplacementHistory.length > 0 ? <span className="text-xs text-muted">{giftLabel(row)}</span>
            : <span className="text-xs text-muted">{messages.participationGiftNone}</span>,
      width: 200, minWidth: 120, sortable: false, filterable: false, hideable: false, resizable: false, reorderable: false },
    { id: "action", header: messages.participationColAction, accessor: () => "",
      cell: row => <div className="flex flex-wrap items-center gap-1.5">
        {row.pendingGiftReplacement || row.giftReplacementHistory.length || row.effectiveGiftReplacement ? <Button type="button" tone="primary" className="min-h-8 px-2 text-xs"
          disabled={busy || !pageReady} onClick={() => askReview(row)}
          data-testid="participation-gift-review">{messages.participationGiftReview}</Button> : null}
        {row.canExclude ? <Button type="button" tone="danger" className="min-h-8 px-2 text-xs"
          disabled={busy || !canMutate || !pageReady} onClick={() => askExclude(row)}
          data-testid="participation-exclude-seller">{messages.participationExclude}</Button> : null}
      </div>,
      width: 240, minWidth: 140, sortable: false, filterable: false, hideable: false, resizable: false, reorderable: false },
  ], [messages, busy, canMutate, pageReady, askExclude, askReview, giftLabel]);

  const pending = review?.pendingGiftReplacement ?? null;
  const history = review?.giftReplacementHistory.filter(item => item.proposalId !== pending?.proposalId) ?? [];
  const giftTitle = useReplacementTitles(request, JSON.stringify([campaignId, revision, review?.sellerPartyId]),
    culture, messages.giftChoiceUnavailable, [], pending ? [pending, ...history] : history,
    [review?.effectiveGiftReplacement], messages.participationGiftVersion);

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
    <MessageBox tone="warning" open={selected !== null && canMutate} title={messages.participationExclude}
      text={selected ? (selected.displayName ?? messages.participationNameUnavailable) + " — " + messages.participationExcludeConfirm : messages.participationExcludeConfirm} onClose={() => { if (!busy) setSelected(null); }}
      testId="participation-exclude-confirmation" actions={<>
        <Button type="button" tone="secondary" disabled={busy} onClick={() => setSelected(null)}>{ref.refCancel}</Button>
        <Button type="button" tone="danger" disabled={busy || !canMutate || !pageReady}
          onClick={() => void confirm()}>{messages.participationExclude}</Button>
      </>} />
    <MessageBox tone="info" open={review !== null} title={messages.participationGiftReviewTitle}
      text={review && pending ? (review.displayName ?? messages.participationNameUnavailable) + " — " + messages.participationGiftApproveConfirm : ""}
      onClose={() => { if (!busy) setReview(null); }} testId="participation-gift-review-dialog"
      actions={<>
        <Button type="button" tone="secondary" disabled={busy} onClick={() => setReview(null)}>{messages.participationClose}</Button>
        {pending && canMutate ? <>
          <Button type="button" tone="danger" disabled={busy || !canMutate || !pageReady}
            onClick={() => void decide(false)} data-testid="participation-gift-reject">{messages.participationGiftReject}</Button>
          <Button type="button" tone="primary" disabled={busy || !canMutate || !pageReady || !pending.original || !pending.proposed}
            onClick={() => void decide(true)} data-testid="participation-gift-approve">{messages.participationGiftApprove}</Button>
        </> : null}
      </>}>
      {history.map(item => (
        <div key={item.proposalId} className="mb-2 text-sm">
          {messages.participationGiftVersion} {fmt.format(item.proposalVersion)} · <bdi>{giftSides(item).map(giftTitle).join(" → ")}</bdi>
        </div>
      ))}
      {review?.effectiveGiftReplacement ? (
        <div className="grid gap-2 sm:grid-cols-2">
          {review.effectiveGiftReplacement.original ? <GiftSideView giftTitle={giftTitle} side={review.effectiveGiftReplacement.original}
            title={messages.participationGiftOriginal} messages={messages} locale={registry.locale} testId="participation-gift-effective-original" /> : null}
          {review.effectiveGiftReplacement.proposed ? <GiftSideView giftTitle={giftTitle} side={review.effectiveGiftReplacement.proposed}
            title={messages.participationGiftEffective} messages={messages} locale={registry.locale} testId="participation-gift-effective" /> : null}
        </div>
      ) : null}
      {pending ? <div className="space-y-2">
        <p className="text-xs text-muted">
          {messages.participationGiftVersion}: <span className="tabular-nums">{pending.proposalVersion}</span>
          {" · "}{messages.participationGiftDeadline}:{" "}
          <span className="tabular-nums">{formatSellerParticipationDate(pending.responseDeadline, registry.locale, true)}</span>
        </p>
        {canMutate ? <p className="text-xs text-muted">{messages.participationGiftRejectConfirm}</p> : null}
        {!pending.original || !pending.proposed ? <p className="text-xs text-muted">{giftSides(pending).map(giftTitle).join(" · ")}</p> : null}
        <div className="grid gap-2 sm:grid-cols-2">
          {pending.original ? <GiftSideView giftTitle={giftTitle} side={pending.original} title={messages.participationGiftOriginal} messages={messages} locale={registry.locale} testId="participation-gift-original" /> : null}
          {pending.proposed ? <GiftSideView giftTitle={giftTitle} side={pending.proposed} title={messages.participationGiftProposed} messages={messages} locale={registry.locale} testId="participation-gift-proposed" /> : null}
        </div>
      </div> : null}
    </MessageBox>
    <MessageBox tone="danger" open={failure} title={messages.participationTitle} text={messages.participationExcludeFailed}
      closeLabel={messages.participationClose} onClose={() => setFailure(false)} />
    <MessageBox tone="danger" open={decisionFailure} title={messages.participationTitle} text={messages.participationGiftDecisionFailed}
      closeLabel={messages.participationClose} onClose={() => setDecisionFailure(false)} />
  </>;
}
