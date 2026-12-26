"use client";

import { giftSides, useReplacementTitles, type GiftTitle } from "../../../features/admin-promotions/approved/use-replacement-titles.ts";
import { useEffect, useMemo, useRef, useState } from "react";
import { Button } from "../../../design-system";
import { CampaignCatalogReferencePicker } from "../../../features/admin-promotions/components/campaign-catalog-reference-picker";
import type { PromotionReferenceRequest, PromotionReferenceRow } from "../../../features/admin-promotions/api/condition-reference-api";
import type { RegistryLocaleDefinition } from "../../../lib/i18n/registry-locale-model";
import {
  formatSellerParticipationDate,
  formatSellerParticipationMinor as minor,
  type SellerParticipationMessages,
} from "../../../lib/i18n/seller-participation-messages";
import { currentActor, sellerHeaders } from "../seller-api";
import {
  quoteSellerGiftReplacement,
  submitSellerGiftReplacement,
  withdrawSellerGiftReplacement,
  type SellerGiftReplacementProposal,
  type SellerGiftReplacementQuote,
  type SellerGiftReplacementRow,
  type SellerGiftReplacementSelection,
  type SellerGiftReplacementSide,
  type SellerParticipationLetter,
} from "../seller-participation-api";

type Props = {
  sellerPartyId: string;
  requestId: string;
  letter: SellerParticipationLetter;
  locale: Pick<RegistryLocaleDefinition, "culture" | "calendar">;
  m: SellerParticipationMessages;
  onLetter: (letter: SellerParticipationLetter) => void;
  onReload: () => void;
};

type Picked =
  | { kind: "offer"; label: string; offerId: string }
  | { kind: "bundle"; label: string; bundleId: string; bundleRevision: number; referenceOfferId: string };

function kindLabel(kind: string, m: SellerParticipationMessages): string {
  return kind === "bundle" ? m.termsGiftBundle : m.termsGiftOffer;
}

function partyLabel(partyType: string, m: SellerParticipationMessages): string {
  switch (partyType) {
    case "platform": return m.termsPartyPlatform;
    case "seller": return m.termsPartySeller;
    case "partner": return m.termsPartyPartner;
    default: return partyType;
  }
}

function statusLabel(status: string, m: SellerParticipationMessages): string {
  switch (status) {
    case "pending": return m.giftReplacementStatusPending;
    case "approved": return m.giftReplacementStatusApproved;
    case "rejected": return m.giftReplacementStatusRejected;
    case "withdrawn": return m.giftReplacementStatusWithdrawn;
    case "invalidated": return m.giftReplacementStatusInvalidated;
    default: return "—";
  }
}

function bps(value: number, culture: string): string {
  return new Intl.NumberFormat(culture, { style: "percent", maximumFractionDigits: 2 }).format(value / 10000);
}

function qty(value: number, culture: string): string {
  return new Intl.NumberFormat(culture, { maximumFractionDigits: 6 }).format(value);
}

function SideDetails({ giftTitle, side, title, culture, m, testId }: {
  giftTitle: GiftTitle;
  side: SellerGiftReplacementSide;
  title: string;
  culture: string;
  m: SellerParticipationMessages;
  testId: string;
}) {
  const itemRef = giftTitle(side);
  return (
    <div className="min-w-0 rounded-xl border border-gray-200 bg-gray-50/60 p-3" data-testid={testId}>
      <p className="text-sm font-semibold">{title}</p>
      <dl className="mt-2 grid gap-2 text-sm sm:grid-cols-2">
        <div>
          <dt className="text-muted">{m.giftReplacementItem}</dt>
          <dd className="mt-0.5 font-medium">
            {kindLabel(side.rowKind, m)}
            <span className="mt-0.5 block break-all text-xs text-muted" dir="auto">{itemRef}</span>
          </dd>
        </div>
        <div>
          <dt className="text-muted">{m.giftReplacementQuantity}</dt>
          <dd className="mt-0.5 font-medium tabular-nums">{qty(side.quantity, culture)}</dd>
        </div>
        <div>
          <dt className="text-muted">{m.giftReplacementUnitPrice}</dt>
          <dd className="mt-0.5 font-medium tabular-nums" dir="ltr">{minor(side.unitPriceMinor, side.currency, culture, side.currencyDecimalPlaces)}</dd>
        </div>
        <div>
          <dt className="text-muted">{m.giftReplacementTotal}</dt>
          <dd className="mt-0.5 font-medium tabular-nums" dir="ltr">{minor(side.totalMinor, side.currency, culture, side.currencyDecimalPlaces)}</dd>
        </div>
        <div>
          <dt className="text-muted">{m.giftReplacementCustomerCharge}</dt>
          <dd className="mt-0.5 font-medium tabular-nums" dir="ltr">{minor(side.customerChargeMinor, side.currency, culture, side.currencyDecimalPlaces)}</dd>
        </div>
      </dl>
      <div className="mt-3 border-t border-gray-200 pt-2">
        <p className="text-xs font-medium text-muted">{m.giftReplacementShares}</p>
        {side.shares.length > 0 ? (
          <ul className="mt-1 space-y-1 text-sm">
            {side.shares.map(share => (
              <li key={`${share.allocationId}:${share.allocationOrder}`} className="flex flex-wrap items-center gap-x-2 gap-y-0.5">
                <span className="font-medium">{partyLabel(share.partyType, m)}</span>
                {share.partyId ? <span className="break-all text-xs text-muted" dir="ltr">{share.partyId}</span> : null}
                <span className="tabular-nums text-muted">{bps(share.shareBps, culture)}</span>
                <span className="tabular-nums" dir="ltr">{minor(share.shareAmountMinor, side.currency, culture, side.currencyDecimalPlaces)}</span>
              </li>
            ))}
          </ul>
        ) : <p className="mt-1 text-sm text-muted">—</p>}
      </div>
    </div>
  );
}

function ProposalComparison({ giftTitle, proposal, locale, m }: {
  giftTitle: GiftTitle;
  proposal: SellerGiftReplacementProposal;
  locale: Pick<RegistryLocaleDefinition, "culture" | "calendar">;
  m: SellerParticipationMessages;
}) {
  const culture = locale.culture;
  const original = proposal.original;
  const proposed = proposal.proposed;
  return (
    <div className="space-y-2" data-testid="seller-gift-replacement-comparison">
      <div className="grid gap-3 sm:grid-cols-2">
        {original ? <SideDetails giftTitle={giftTitle} side={original} title={m.giftReplacementOriginal} culture={culture} m={m} testId="seller-gift-replacement-original" /> : null}
        {proposed ? <SideDetails giftTitle={giftTitle} side={proposed} title={m.giftReplacementProposed} culture={culture} m={m} testId="seller-gift-replacement-proposed" /> : null}
      </div>
      {!original || !proposed ? (
        <p className="text-xs text-muted" dir="auto">
          {giftSides(proposal).map(giftTitle).join(" → ")}
          {" · "}{proposal.quantity}{" · "}{proposal.currency}
        </p>
      ) : null}
      <p className="text-xs text-muted">
        {m.giftReplacementProposalVersion}: {proposal.proposalVersion} · {m.giftReplacementDeadline}:{" "}
        <span className="tabular-nums">{formatSellerParticipationDate(proposal.responseDeadline, locale, true)}</span>
      </p>
    </div>
  );
}

export function ParticipationGiftReplacementPanel({ sellerPartyId, requestId, letter, locale, m, onLetter, onReload }: Props) {
  const [selectedRowId, setSelectedRowId] = useState<string>(letter.replaceableGiftRows[0]?.giftRowId ?? "");
  const [proposedKind, setProposedKind] = useState<"offer" | "bundle">("offer");
  const [picked, setPicked] = useState<Picked | null>(null);
  const [pickerOpen, setPickerOpen] = useState(false);
  const [quote, setQuote] = useState<SellerGiftReplacementQuote | null>(null);
  const [agreed, setAgreed] = useState(false);
  const [busy, setBusy] = useState<"quote" | "submit" | "withdraw" | null>(null);
  const [error, setError] = useState<string | undefined>(undefined);
  const actionRef = useRef<AbortController | null>(null);
  const referenceRef = useRef<AbortController | null>(null);

  useEffect(() => {
    if (!letter.replaceableGiftRows.some(row => row.giftRowId === selectedRowId)) {
      setSelectedRowId(letter.replaceableGiftRows[0]?.giftRowId ?? "");
    }
  }, [letter.replaceableGiftRows, selectedRowId]);

  useEffect(() => {
    const current = new AbortController();
    referenceRef.current = current;
    return () => current.abort();
  }, [sellerPartyId, requestId]);

  useEffect(() => () => actionRef.current?.abort(), []);

  const referenceRequest = useMemo<PromotionReferenceRequest>(
    () => (path, init) => {
      const headers: Record<string, string> = { ...sellerHeaders(sellerPartyId, currentActor()) };
      new Headers(init.headers).forEach((value, key) => { headers[key] = value; });
      if (!referenceRef.current || referenceRef.current.signal.aborted) referenceRef.current = new AbortController();
      return fetch(path, { ...init, headers, signal: init.signal ?? referenceRef.current.signal });
    },
    [sellerPartyId],
  );

  const selectedRow: SellerGiftReplacementRow | undefined = letter.replaceableGiftRows.find(row => row.giftRowId === selectedRowId);
  const currency = letter.terms?.currency ?? quote?.original.currency ?? "";
  const pending = letter.pendingGiftReplacement;
  const giftTitle = useReplacementTitles(referenceRequest, JSON.stringify([requestId, currentActor()]),
    locale.culture, m.sourceError, letter.replaceableGiftRows,
    pending ? [pending, ...letter.giftReplacementHistory] : letter.giftReplacementHistory,
    [quote, letter.effectiveGiftReplacement], m.termsScopeBundle, sellerPartyId);
  const showPanel = letter.allowSellerGiftReplacement || letter.canProposeGiftReplacement || pending !== null
    || letter.giftReplacementHistory.length > 0 || letter.effectiveGiftReplacement !== null;

  function resetDraft() {
    setQuote(null);
    setAgreed(false);
    setPicked(null);
    setPickerOpen(false);
    setError(undefined);
  }

  function failMessage(errorCode: string, fallback: string): string {
    switch (errorCode) {
      case "seller.authorization.denied": return m.denied;
      case "promotion.participation.gift_replacement_rejected":
      case "promotion.participation.gift_replacement_missing": return m.giftReplacementStale;
      case "promotion.participation.gift_replacement_not_allowed": return m.giftReplacementNotAllowed;
      case "promotion.participation.terms_unavailable": return m.termsUnavailable;
      default: return fallback;
    }
  }

  function startAction(): AbortController {
    actionRef.current?.abort();
    const controller = new AbortController();
    actionRef.current = controller;
    return controller;
  }

  function selection(): SellerGiftReplacementSelection | null {
    if (!selectedRow || !picked) return null;
    if (picked.kind === "offer") {
      return { giftRowId: selectedRow.giftRowId, proposedRowKind: "offer", proposedReferenceOfferId: picked.offerId, proposedBundleId: null, proposedBundleRevision: null };
    }
    return {
      giftRowId: selectedRow.giftRowId, proposedRowKind: "bundle",
      proposedReferenceOfferId: picked.referenceOfferId,
      proposedBundleId: picked.bundleId, proposedBundleRevision: picked.bundleRevision,
    };
  }

  async function loadQuote() {
    const current = selection();
    if (!current || busy) return;
    const controller = startAction();
    setBusy("quote");
    setError(undefined);
    setQuote(null);
    setAgreed(false);
    const result = await quoteSellerGiftReplacement(sellerPartyId, requestId, current, controller.signal);
    if (controller.signal.aborted) return;
    setBusy(null);
    if (!result.ok) {
      setError(failMessage(result.errorCode, m.giftReplacementQuoteFailed));
      return;
    }
    setQuote(result.quote);
  }

  async function submit() {
    if (!quote || !agreed || busy || !letter.canProposeGiftReplacement) return;
    const controller = startAction();
    setBusy("submit");
    setError(undefined);
    const result = await submitSellerGiftReplacement(sellerPartyId, requestId, quote, controller.signal);
    if (controller.signal.aborted) return;
    setBusy(null);
    if (!result.ok) {
      setError(failMessage(result.errorCode, m.giftReplacementSubmitFailed));
      return;
    }
    resetDraft();
    if (result.letter) onLetter(result.letter);
    else onReload();
  }

  async function withdraw() {
    if (!pending || busy) return;
    const controller = startAction();
    setBusy("withdraw");
    setError(undefined);
    const result = await withdrawSellerGiftReplacement(sellerPartyId, requestId, pending.proposalId, pending.proposalVersion, controller.signal);
    if (controller.signal.aborted) return;
    setBusy(null);
    if (!result.ok) {
      setError(failMessage(result.errorCode, m.giftReplacementWithdrawFailed));
      return;
    }
    if (result.letter) onLetter(result.letter);
    else onReload();
  }

  function confirmPick(rows: PromotionReferenceRow[]) {
    const row = rows[0];
    if (!row) return;
    if (proposedKind === "offer") {
      setPicked({ kind: "offer", label: [row.offer?.productTitle, row.offer?.variantLabel].filter(Boolean).join(" · ") || m.sourceError, offerId: row.id });
    } else {
      const bundle = row.bundle;
      const components = bundle?.components ?? [];
      const referenceOfferId = components[0]?.offerId;
      if (!bundle || !referenceOfferId || typeof bundle.bundleRevision !== "number") return;
      setPicked({ kind: "bundle", label: (row.label && row.label !== row.id ? row.label : m.sourceError) + " · " + m.termsScopeBundle + " " + qty(bundle.bundleRevision, locale.culture), bundleId: row.id, bundleRevision: bundle.bundleRevision, referenceOfferId });
    }
    setQuote(null);
    setAgreed(false);
    setError(undefined);
    setPickerOpen(false);
  }

  if (!showPanel) return null;

  const history = letter.giftReplacementHistory.filter(item => item.proposalId !== pending?.proposalId);

  return (
    <section className="mt-6 space-y-4 rounded-2xl border border-gray-200 bg-white p-4" data-testid="seller-gift-replacement-panel">
      <div>
        <h3 className="text-sm font-semibold">{m.giftReplacementHeading}</h3>
        <p className="mt-1 text-sm text-muted">{m.giftReplacementIntro}</p>
      </div>

      {!letter.allowSellerGiftReplacement ? (
        <p className="rounded-xl border border-gray-200 bg-gray-50 p-3 text-sm text-muted" data-testid="seller-gift-replacement-not-allowed">
          {m.giftReplacementNotAllowed}
        </p>
      ) : null}

      {pending ? (
        <div className="space-y-3 rounded-xl border border-amber-200 bg-amber-50 p-3" data-testid="seller-gift-replacement-pending">
          <div className="flex flex-wrap items-center justify-between gap-2">
            <p className="text-sm font-semibold text-amber-900">{m.giftReplacementPending}</p>
            <span className="rounded-full border border-amber-300 bg-white px-2 py-0.5 text-xs font-medium text-amber-800">
              {statusLabel(pending.status, m)}
            </span>
          </div>
          <ProposalComparison giftTitle={giftTitle} proposal={pending} locale={locale} m={m} />
          <p className="text-sm text-amber-900">{m.giftReplacementPendingNotice}</p>
          <div className="flex flex-wrap items-center gap-3">
            <Button type="button" tone="secondary" disabled={busy !== null} onClick={() => void withdraw()} data-testid="seller-gift-replacement-withdraw">
              {busy === "withdraw" ? m.submitting : m.giftReplacementWithdraw}
            </Button>
            {error ? <p className="text-sm text-danger" role="alert">{error}</p> : null}
          </div>
        </div>
      ) : null}

      {letter.canProposeGiftReplacement && !pending ? (
        letter.replaceableGiftRows.length === 0 ? (
          <p className="text-sm text-muted" data-testid="seller-gift-replacement-no-rows">{m.giftReplacementNoRows}</p>
        ) : (
          <div className="space-y-3" data-testid="seller-gift-replacement-form">
            <div className="grid gap-3 sm:grid-cols-2">
              <label className="block text-sm">
                <span className="font-medium">{m.giftReplacementSelectRow}</span>
                <select
                  className="mt-1 w-full rounded-lg border border-gray-300 bg-white p-2 text-sm"
                  value={selectedRowId}
                  disabled={busy !== null}
                  onChange={event => { setSelectedRowId(event.target.value); setQuote(null); setAgreed(false); setError(undefined); }}
                  data-testid="seller-gift-replacement-row"
                >
                  {letter.replaceableGiftRows.map(row => (
                    <option key={row.giftRowId} value={row.giftRowId}>
                      {kindLabel(row.rowKind, m)} · {giftTitle(row)} · {qty(row.quantity, locale.culture)}
                    </option>
                  ))}
                </select>
              </label>
              <label className="block text-sm">
                <span className="font-medium">{m.giftReplacementChooseKind}</span>
                <select
                  className="mt-1 w-full rounded-lg border border-gray-300 bg-white p-2 text-sm"
                  value={proposedKind}
                  disabled={busy !== null}
                  onChange={event => {
                    setProposedKind(event.target.value === "bundle" ? "bundle" : "offer");
                    setPicked(null);
                    setQuote(null);
                    setAgreed(false);
                    setError(undefined);
                  }}
                  data-testid="seller-gift-replacement-kind"
                >
                  <option value="offer">{m.giftReplacementKindOffer}</option>
                  <option value="bundle">{m.giftReplacementKindBundle}</option>
                </select>
              </label>
            </div>

            <div className="flex flex-wrap items-center gap-2">
              <Button type="button" tone="secondary" disabled={busy !== null} onClick={() => setPickerOpen(true)} data-testid="seller-gift-replacement-pick">
                {picked ? m.giftReplacementChange : proposedKind === "bundle" ? m.giftReplacementPickBundle : m.giftReplacementPickOffer}
              </Button>
              {picked ? <span className="break-all text-sm font-medium" data-testid="seller-gift-replacement-picked">{picked.label}</span> : null}
            </div>

            {pickerOpen ? (
              <div data-testid="seller-gift-replacement-picker">
                <CampaignCatalogReferencePicker
                  kind={proposedKind}
                  title={proposedKind === "bundle" ? m.giftReplacementPickBundle : m.giftReplacementPickOffer}
                  single
                  offerPurpose="gift"
                  requiredCurrency={currency || undefined}
                  lane="seller"
                  sellerId={sellerPartyId}
                  request={referenceRequest}
                  onConfirm={confirmPick}
                  onClose={() => setPickerOpen(false)}
                />
              </div>
            ) : null}

            {!picked ? (
              <p className="text-sm text-muted">
                {proposedKind === "bundle" ? m.giftReplacementBundleRequired : m.giftReplacementOfferRequired}
              </p>
            ) : (
              <div className="flex flex-wrap items-center gap-2">
                <Button type="button" tone="secondary" disabled={!selectedRow || busy !== null || !picked} onClick={() => void loadQuote()} data-testid="seller-gift-replacement-quote">
                  {busy === "quote" ? m.giftReplacementQuoting : m.giftReplacementGetQuote}
                </Button>
              </div>
            )}

            {error && !pending ? <p className="text-sm text-danger" role="alert">{error}</p> : null}

            {quote ? (
              <div className="space-y-3" data-testid="seller-gift-replacement-quote">
                <div className="grid gap-3 sm:grid-cols-2">
                  <SideDetails giftTitle={giftTitle} side={quote.original} title={m.giftReplacementOriginal} culture={locale.culture} m={m} testId="seller-gift-replacement-original" />
                  <SideDetails giftTitle={giftTitle} side={quote.proposed} title={m.giftReplacementProposed} culture={locale.culture} m={m} testId="seller-gift-replacement-proposed" />
                </div>
                <p className="text-xs text-muted">
                  {m.giftReplacementDeadline}: <span className="tabular-nums">{formatSellerParticipationDate(quote.responseDeadline, locale, true)}</span>
                </p>
                <label className="flex items-start gap-2 text-sm">
                  <input
                    type="checkbox"
                    className="mt-0.5"
                    checked={agreed}
                    disabled={busy !== null}
                    onChange={event => setAgreed(event.target.checked)}
                    data-testid="seller-gift-replacement-agree"
                  />
                  <span>{m.giftReplacementAgree}</span>
                </label>
                <p className="text-xs text-muted">{m.giftReplacementConditionalNote}</p>
                <div className="flex flex-wrap items-center gap-3">
                  <Button type="button" tone="primary" disabled={!agreed || busy !== null} onClick={() => void submit()} data-testid="seller-gift-replacement-submit">
                    {busy === "submit" ? m.giftReplacementSubmitting : m.giftReplacementSubmit}
                  </Button>
                </div>
              </div>
            ) : null}
          </div>
        )
      ) : null}

      {letter.effectiveGiftReplacement ? (
        <div className="space-y-3 rounded-xl border border-emerald-200 bg-emerald-50 p-3" data-testid="seller-gift-replacement-effective">
          <p className="text-sm font-semibold text-emerald-900">{m.giftReplacementEffective}</p>
          <p className="text-sm text-emerald-900">{m.giftReplacementEffectiveNote}</p>
          <div className="grid gap-3 sm:grid-cols-2">
            {letter.effectiveGiftReplacement.original ? (
              <SideDetails giftTitle={giftTitle} side={letter.effectiveGiftReplacement.original} title={m.giftReplacementOriginal} culture={locale.culture} m={m} testId="seller-gift-replacement-effective-original" />
            ) : null}
            {letter.effectiveGiftReplacement.proposed ? (
              <SideDetails giftTitle={giftTitle} side={letter.effectiveGiftReplacement.proposed} title={m.giftReplacementProposed} culture={locale.culture} m={m} testId="seller-gift-replacement-effective-proposed" />
            ) : null}
          </div>
          <p className="text-xs text-muted">
            {m.giftReplacementProposalVersion}: {letter.effectiveGiftReplacement.proposalVersion} ·{" "}
            {formatSellerParticipationDate(letter.effectiveGiftReplacement.approvedAt, locale, true)}
          </p>
        </div>
      ) : null}

      {history.length > 0 || letter.allowSellerGiftReplacement ? (
        <div className="border-t border-gray-100 pt-3" data-testid="seller-gift-replacement-history">
          <h4 className="text-sm font-semibold">{m.giftReplacementHistory}</h4>
          {history.length === 0 ? (
            <p className="mt-1 text-sm text-muted">{m.giftReplacementNoHistory}</p>
          ) : (
            <ul className="mt-2 space-y-2">
              {history.map(item => (
                <li key={item.proposalId} className="rounded-xl border border-gray-200 p-3 text-sm">
                  <div className="flex flex-wrap items-center justify-between gap-2">
                    <span className="font-medium">{statusLabel(item.status, m)}</span>
                    <span className="text-xs text-muted">
                      {m.giftReplacementProposalVersion} {item.proposalVersion} · {formatSellerParticipationDate(item.submittedAt, locale, true)}
                    </span>
                  </div>
                  <p className="mt-1 break-all text-xs text-muted" dir="auto">
                    {giftSides(item).map(giftTitle).join(" → ")}
                    {" · "}{minor(item.proposedTotalMinor, item.currency, locale.culture, item.currencyDecimalPlaces)}
                  </p>
                  {item.original || item.proposed ? (
                    <div className="mt-2 grid gap-2 sm:grid-cols-2">
                      {item.original ? <SideDetails giftTitle={giftTitle} side={item.original} title={m.giftReplacementOriginal} culture={locale.culture} m={m} testId="seller-gift-replacement-history-original" /> : null}
                      {item.proposed ? <SideDetails giftTitle={giftTitle} side={item.proposed} title={m.giftReplacementProposed} culture={locale.culture} m={m} testId="seller-gift-replacement-history-proposed" /> : null}
                    </div>
                  ) : null}
                </li>
              ))}
            </ul>
          )}
        </div>
      ) : null}
    </section>
  );
}
