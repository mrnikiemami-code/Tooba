"use client";

import Link from "next/link";
import { useParams } from "next/navigation";
import { useEffect, useRef, useState } from "react";
import { Button, ErrorState } from "../../../../design-system";
import { useRegistryLocale, useLocalizedPath } from "../../../../lib/i18n/locale-context";
import { sellerParticipationMessagesFor, formatSellerParticipationDate } from "../../../../lib/i18n/seller-participation-messages";
import { readSellerPartyId, type HostReadSource } from "../../seller-api";
import { ParticipationTermsPanel } from "../participation-terms-panel";
import { ParticipationGiftReplacementPanel } from "../participation-gift-replacement-panel";
import {
  formatParticipationRole,
  formatParticipationStatus,
  loadSellerParticipationLetter,
  respondSellerParticipation,
  type SellerParticipationLetter,
} from "../../seller-participation-api";

/**
 * نامهٔ درخواست مشارکت برای گیرندهٔ احرازشده. تأیید/رد فقط تا پیش از مهلت و در وضعیت pending،
 * فقط برای همین فروشنده ممکن است؛ در غیر این صورت فقط‌خواندنی است.
 */
export default function VendorParticipationLetterPage() {
  const params = useParams<{ requestId: string }>();
  const requestId = params.requestId;
  const { locale } = useRegistryLocale();
  const localizePath = useLocalizedPath();
  const m = sellerParticipationMessagesFor(locale.culture);
  const [sellerPartyId, setSellerPartyId] = useState<string>("");
  const [source, setSource] = useState<HostReadSource | "loading">("loading");
  const [letter, setLetter] = useState<SellerParticipationLetter | null>(null);
  const [denied, setDenied] = useState(false);
  const [submitting, setSubmitting] = useState(false);
  const [respondError, setRespondError] = useState<string | undefined>(undefined);
  const [loadToken, setLoadToken] = useState(0);
  const respondRef = useRef<AbortController | null>(null);

  useEffect(() => {
    setSellerPartyId(readSellerPartyId(window.location.search) ?? "");
  }, []);

  useEffect(() => {
    if (!sellerPartyId || !requestId) {
      setSource("error");
      return;
    }
    const controller = new AbortController();
    setSource("loading");
    void loadSellerParticipationLetter(sellerPartyId, requestId, controller.signal).then((result) => {
      if (controller.signal.aborted) return;
      setSource(result.source);
      setLetter(result.letter);
      setDenied(Boolean(result.denied));
    });
    return () => controller.abort();
  }, [sellerPartyId, requestId, loadToken]);

  useEffect(() => () => respondRef.current?.abort(), [sellerPartyId, requestId]);

  function retry() {
    if (!sellerPartyId || !requestId) return;
    setSource("loading");
    setLoadToken(token => token + 1);
  }

  function applyLetter(updated: SellerParticipationLetter) {
    setLetter(updated);
    setSource("host");
  }

  async function respond(accept: boolean) {
    if (!sellerPartyId || !requestId || submitting || !letter?.canRespond || (accept && (!letter.canAccept || letter.pendingGiftReplacement !== null))) return;
    respondRef.current?.abort();
    const controller = new AbortController();
    respondRef.current = controller;
    setSubmitting(true);
    setRespondError(undefined);
    const result = await respondSellerParticipation(sellerPartyId, requestId, accept, controller.signal);
    if (controller.signal.aborted) return;
    setSubmitting(false);
    if (!result.ok) {
      setRespondError(result.errorCode === "seller.authorization.denied" ? m.denied : result.errorCode === "promotion.participation.terms_unavailable" ? m.termsUnavailable : result.errorCode === "promotion.participation.gift_replacement_rejected" || result.errorCode === "promotion.participation.gift_replacement_missing" ? m.giftReplacementStale : m.respondFailed);
      return;
    }
    if (result.letter) {
      applyLetter(result.letter);
    } else {
      retry();
    }
  }

  if (denied) {
    return (
      <main data-testid="seller-auth-denied">
        <ErrorState title={m.denied} detail={m.deniedDetail} onRetry={retry} retryLabel={m.retry} />
        <Link className="mt-4 inline-flex text-primary underline" href={localizePath("/vendor-panel/participation")}>
          {m.backToList}
        </Link>
      </main>
    );
  }

  const statusPill = letter ? (
    <span className="inline-flex rounded-full border border-gray-200 bg-gray-50 px-2.5 py-1 text-xs font-medium text-gray-700">
      {formatParticipationStatus(letter.status, locale.culture)}
    </span>
  ) : null;

  return (
    <main className="space-y-4">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div>
          <p className="text-sm text-muted">{m.title} / {m.letterHeading}</p>
          <h1 className="mt-1 text-2xl font-semibold tracking-tight">{letter?.campaignName ?? "…"}</h1>
        </div>
        <Link className="text-sm text-primary underline-offset-4 hover:underline" href={localizePath("/vendor-panel/participation")}>
          {m.backToList}
        </Link>
      </div>

      {source === "error" ? (
        <ErrorState title={m.loadFailed} detail={m.loadFailed} onRetry={retry} retryLabel={m.retry} />
      ) : source === "loading" || !letter ? (
        <p className="text-muted">{m.sourceLoading}…</p>
      ) : (
        <section className="max-w-3xl rounded-2xl border border-gray-200 bg-white p-5 shadow-sm">
          <div className="flex items-center justify-between gap-3 border-b border-gray-100 pb-4">
            <h2 className="text-base font-semibold">{m.letterHeading}</h2>
            {statusPill}
          </div>

          <dl className="mt-4 grid gap-3 text-sm sm:grid-cols-2">
            <div>
              <dt className="text-muted">{m.effectiveRange}</dt>
              <dd className="mt-1 font-medium tabular-nums">
                {formatSellerParticipationDate(letter.effectiveFrom, locale)} — {formatSellerParticipationDate(letter.effectiveTo, locale)}
              </dd>
            </div>
            <div>
              <dt className="text-muted">{m.deadline}</dt>
              <dd className="mt-1 font-medium tabular-nums" data-testid="seller-participation-response-deadline">{formatSellerParticipationDate(letter.responseDeadline, locale, true)}</dd>
            </div>
            <div>
              <dt className="text-muted">{m.roles}</dt>
              <dd className="mt-1 font-medium">
                {letter.roles.length > 0 ? letter.roles.map(role => formatParticipationRole(role, locale.culture)).join("، ") : "—"}
              </dd>
            </div>
            <div>
              <dt className="text-muted">{m.createdAt}</dt>
              <dd className="mt-1 font-medium tabular-nums">{formatSellerParticipationDate(letter.createdAt, locale)}</dd>
            </div>
            {letter.respondedAt ? (
              <div>
                <dt className="text-muted">{m.respondedAt}</dt>
                <dd className="mt-1 font-medium tabular-nums">{formatSellerParticipationDate(letter.respondedAt, locale)}</dd>
              </div>
            ) : null}
          </dl>

          {letter.termsStale ? (
            <p className="mt-4 rounded-xl border border-amber-200 bg-amber-50 p-3 text-sm text-amber-800" data-testid="seller-participation-terms-stale">
              {m.termsStaleNotice}
            </p>
          ) : null}

          {letter.terms ? (
            <ParticipationTermsPanel
              terms={letter.terms}
              locale={locale}
              m={m}
              sellerPartyId={sellerPartyId}
              requestId={requestId}
              giftReplacement={(
                <ParticipationGiftReplacementPanel
                  sellerPartyId={sellerPartyId}
                  requestId={requestId}
                  letter={letter}
                  locale={locale}
                  m={m}
                  onLetter={applyLetter}
                  onReload={retry}
                />
              )}
            />
          ) : (
            <ParticipationGiftReplacementPanel
              sellerPartyId={sellerPartyId}
              requestId={requestId}
              letter={letter}
              locale={locale}
              m={m}
              onLetter={applyLetter}
              onReload={retry}
            />
          )}

          <div className="mt-6 border-t border-gray-100 pt-4">
            {letter.canRespond && !letter.canAccept && letter.pendingGiftReplacement === null ? <p className="mb-3 text-sm text-muted" data-testid="seller-participation-terms-unavailable">{m.termsUnavailable}</p> : null}
            {letter.pendingGiftReplacement !== null ? <p className="mb-3 text-sm text-muted" data-testid="seller-participation-accept-blocked">{m.giftReplacementPendingNotice}</p> : null}
            {letter.canRespond ? (
              <div className="flex flex-wrap items-center gap-3">
                {letter.canAccept && letter.pendingGiftReplacement === null ? <Button type="button" tone="primary" disabled={submitting} onClick={() => void respond(true)} data-testid="seller-participation-accept">
                  {submitting ? m.submitting : m.accept}
                </Button> : null}
                <Button
                  type="button"
                  tone="secondary"
                  disabled={submitting}
                  onClick={() => void respond(false)}
                  data-testid="seller-participation-decline"
                >
                  {m.decline}
                </Button>
                {respondError ? <p className="text-sm text-danger">{respondError}</p> : null}
              </div>
            ) : (
              <p className="text-sm text-muted" data-testid="seller-participation-readonly">
                {letter.status === "pending" ? m.notOpenNotice : m.readOnlyNotice}
              </p>
            )}
          </div>
        </section>
      )}
    </main>
  );
}
