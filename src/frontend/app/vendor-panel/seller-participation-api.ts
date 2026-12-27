import { sellerParticipationRoleLabel, sellerParticipationStatusLabel } from "../../lib/i18n/seller-participation-messages.ts";
/**
 * کلاینت Host برای صندوق درخواست‌های مشارکت فروشنده.
 * هر خواندن/پاسخ فقط با SellerPartyId مجاز همین Actor است؛ Host مرز را حل می‌کند.
 */

import {
  currentActor,
  isDeniedStatus,
  readJson,
  readProp,
  sellerHeaders,
  type HostReadSource,
} from "./seller-api.ts";

import type {
  SellerParticipationInboxPage,
  SellerParticipationScopeReference,
  SellerParticipationScopePage,
  SellerParticipationTerms,
  SellerGiftReplacementQuote,
  SellerGiftReplacementSelection,
  SellerParticipationLetter,
} from "./seller-participation-types.ts";
import { asRecord, scopeGuid, guidOrNull, mapGiftReplacementQuote, mapSellerParticipationInbox, mapSellerParticipationLetter } from "./seller-participation-mappers.ts";
export { mapSellerParticipationInbox, mapSellerParticipationLetter } from "./seller-participation-mappers.ts";
export type {
  SellerParticipationInboxRow,
  SellerParticipationInboxPage,
  SellerParticipationFundingAllocation,
  SellerParticipationFundingPlan,
  SellerParticipationFunderLimit,
  SellerParticipationLimits,
  SellerParticipationTermsDocument,
  SellerParticipationScopeReference,
  SellerParticipationScopeGroup,
  SellerParticipationScopePage,
  SellerParticipationConditionNode,
  SellerParticipationConditionSummary,
  SellerParticipationTerms,
  SellerGiftReplacementShare,
  SellerGiftReplacementSide,
  SellerGiftReplacementRow,
  SellerGiftReplacementProposal,
  SellerGiftReplacementAgreement,
  SellerGiftReplacementQuote,
  SellerGiftReplacementSelection,
  SellerParticipationLetter,
} from "./seller-participation-types.ts";
export type {
  SellerParticipationGiftRow,
  SellerParticipationSetPriceTarget,
  SellerParticipationCombinationItem,
  SellerParticipationTierComponent,
  SellerParticipationBenefitCap,
  SellerParticipationTierCap,
  SellerParticipationTier,
  SellerParticipationBenefit,
} from "./seller-participation-benefit-types.ts";

/** Resource labels use the current registry culture at UI call sites. */
export function formatParticipationStatus(status: string, culture = "fa-IR"): string {
  return sellerParticipationStatusLabel(status, culture);
}
export function formatParticipationRole(role: string, culture = "fa-IR"): string {
  return sellerParticipationRoleLabel(role, culture);
}

/** صندوق درخواست‌های مشارکت همین فروشنده. */
export async function loadSellerParticipationInbox(
  sellerPartyId: string,
  options?: { status?: string; page?: number; pageSize?: number },
): Promise<{ source: HostReadSource; page: SellerParticipationInboxPage | null; message?: string; denied?: boolean }> {
  try {
    const params = new URLSearchParams();
    if (options?.status && options.status !== "all") params.set("status", options.status);
    params.set("page", String(options?.page ?? 1));
    params.set("pageSize", String(options?.pageSize ?? 20));
    const response = await fetch(`/v1/seller/promotion-participation-requests?${params.toString()}`, {
      headers: sellerHeaders(sellerPartyId, currentActor()),
    });
    if (isDeniedStatus(response.status)) {
      return { source: "error", page: null, message: "seller.authorization.denied", denied: true };
    }
    if (!response.ok) {
      return { source: "error", page: null, message: "seller-participation-http-" + String(response.status) };
    }
    const page = mapSellerParticipationInbox(await readJson(response));
    return page
      ? { source: "host", page }
      : { source: "error", page: null, message: "seller-participation-invalid" };
  } catch {
    return { source: "error", page: null, message: "host-unreachable" };
  }
}

/** نامهٔ کامل یک درخواست؛ برای فروشندهٔ دیگر 404 است. */
export async function loadSellerParticipationLetter(
  sellerPartyId: string,
  requestId: string,
  signal?: AbortSignal,
): Promise<{ source: HostReadSource; letter: SellerParticipationLetter | null; message?: string; denied?: boolean }> {
  try {
    const response = await fetch(`/v1/seller/promotion-participation-requests/${encodeURIComponent(requestId)}`, {
      headers: sellerHeaders(sellerPartyId, currentActor()),
      signal,
    });
    if (isDeniedStatus(response.status) || response.status === 404) {
      return { source: "error", letter: null, message: "seller.participation.missing", denied: true };
    }
    if (!response.ok) {
      return { source: "error", letter: null, message: "seller-participation-http-" + String(response.status) };
    }
    const letter = mapSellerParticipationLetter(await readJson(response));
    return letter
      ? { source: "host", letter }
      : { source: "error", letter: null, message: "seller-participation-invalid" };
  } catch {
    return { source: "error", letter: null, message: "host-unreachable" };
  }
}

/** Exact revision-bound scope page; rejects mismatched echoes and incomplete pages. */
export async function loadSellerParticipationScopePage(sellerPartyId: string, requestId: string,
  terms: Pick<SellerParticipationTerms, "revisionId" | "termsFingerprint">, kind: string,
  selection: SellerParticipationScopeReference, page: number): Promise<SellerParticipationScopePage> {
  if (!scopeGuid(requestId) || !scopeGuid(terms.revisionId) || !scopeGuid(selection.selectionSetId)
      || !/^[0-9a-f]{64}$/.test(terms.termsFingerprint) || !Number.isSafeInteger(page) || page < 1
      || page > Math.ceil(selection.memberCount / 20)) throw new Error("invalid-scope-page");
  const query = new URLSearchParams({ revisionId: terms.revisionId, termsFingerprint: terms.termsFingerprint,
    kind, selectionSetId: selection.selectionSetId, setRevision: String(selection.setRevision),
    memberCount: String(selection.memberCount), page: String(page) });
  const response = await fetch(`/v1/seller/promotion-participation-requests/${encodeURIComponent(requestId)}/scope-members?${query}`, {
    headers: sellerHeaders(sellerPartyId, currentActor()),
  });
  if (!response.ok) throw new Error("scope-page-unavailable");
  const data = asRecord(await readJson(response));
  if (!data) throw new Error("invalid-scope-page");
  const get = (camel: string, pascal: string) => readProp(data, camel, pascal);
  const raw = get("ids", "Ids");
  if (get("revisionId", "RevisionId") !== terms.revisionId || get("termsFingerprint", "TermsFingerprint") !== terms.termsFingerprint
      || get("kind", "Kind") !== kind || get("selectionSetId", "SelectionSetId") !== selection.selectionSetId
      || get("setRevision", "SetRevision") !== selection.setRevision || get("memberCount", "MemberCount") !== selection.memberCount
      || get("page", "Page") !== page || get("pageSize", "PageSize") !== 20 || !Array.isArray(raw)
      || raw.length !== Math.min(20, selection.memberCount - (page - 1) * 20)
      || raw.some(id => typeof id !== "string" || !scopeGuid(id)) || new Set(raw).size !== raw.length)
    throw new Error("invalid-scope-page");
  const relevant = get("sellerRelevantIds", "SellerRelevantIds");
  if (relevant != null && (!Array.isArray(relevant) || new Set(relevant).size !== relevant.length
      || relevant.some(id => typeof id !== "string" || !raw.includes(id)))) throw new Error("invalid-scope-page");
  return { page, pageSize: 20, ids: raw as string[], sellerRelevantIds: relevant == null ? null : relevant as string[] };
}

/** پاسخ به درخواست مشارکت (تأیید/رد) فقط توسط گیرندهٔ احرازشده. */
export async function respondSellerParticipation(
  sellerPartyId: string,
  requestId: string,
  accept: boolean,
  signal?: AbortSignal,
): Promise<{ ok: true; letter: SellerParticipationLetter | null } | { ok: false; errorCode: string; denied?: boolean }> {
  const action = accept ? "accept" : "decline";
  try {
    const response = await fetch(
      `/v1/seller/promotion-participation-requests/${encodeURIComponent(requestId)}/${action}`,
      { method: "POST", headers: sellerHeaders(sellerPartyId, currentActor()), signal },
    );
    if (isDeniedStatus(response.status)) {
      return { ok: false, errorCode: "seller.authorization.denied", denied: true };
    }
    if (!response.ok) {
      const body = (await response.json().catch(() => null)) as { errorCode?: string } | null;
      return { ok: false, errorCode: body?.errorCode ?? `seller.participation.${action}-failed` };
    }
    return { ok: true, letter: mapSellerParticipationLetter(await readJson(response)) };
  } catch {
    return { ok: false, errorCode: "host-unreachable" };
  }
}

async function readSellerErrorCode(response: Response, fallback: string): Promise<string> {
  const body = (await response.json().catch(() => null)) as { errorCode?: string } | null;
  return typeof body?.errorCode === "string" && body.errorCode.length > 0 ? body.errorCode : fallback;
}

/** Server-revalidated comparison quote for one replacement; writes nothing. */
export async function quoteSellerGiftReplacement(
  sellerPartyId: string,
  requestId: string,
  selection: SellerGiftReplacementSelection,
  signal?: AbortSignal,
): Promise<{ ok: true; quote: SellerGiftReplacementQuote } | { ok: false; errorCode: string; denied?: boolean }> {
  if (!scopeGuid(sellerPartyId) || !scopeGuid(requestId) || !scopeGuid(selection.giftRowId)
      || (selection.proposedRowKind !== "offer" && selection.proposedRowKind !== "bundle")
      || !scopeGuid(selection.proposedReferenceOfferId)
      || (selection.proposedRowKind === "bundle"
        ? !selection.proposedBundleId || !scopeGuid(selection.proposedBundleId)
          || !Number.isSafeInteger(selection.proposedBundleRevision) || (selection.proposedBundleRevision ?? 0) < 1
        : selection.proposedBundleId !== null || selection.proposedBundleRevision !== null))
    return { ok: false, errorCode: "seller-participation-invalid-selection" };
  try {
    const response = await fetch(
      `/v1/seller/promotion-participation-requests/${encodeURIComponent(requestId)}/gift-replacement/quote`,
      {
        method: "POST",
        headers: sellerHeaders(sellerPartyId, currentActor(), { "Content-Type": "application/json" }),
        body: JSON.stringify({
          giftRowId: selection.giftRowId,
          proposedRowKind: selection.proposedRowKind,
          proposedReferenceOfferId: selection.proposedReferenceOfferId,
          proposedBundleId: selection.proposedBundleId,
          proposedBundleRevision: selection.proposedBundleRevision,
        }),
        signal,
      },
    );
    if (isDeniedStatus(response.status)) {
      return { ok: false, errorCode: "seller.authorization.denied", denied: true };
    }
    if (!response.ok) {
      return { ok: false, errorCode: await readSellerErrorCode(response, "seller.participation.gift-replacement-quote-failed") };
    }
    const quote = mapGiftReplacementQuote(await readJson(response));
    if (!quote || quote.requestId !== requestId.toLowerCase()
        || quote.sellerPartyId !== sellerPartyId.toLowerCase()
        || quote.giftRowId !== selection.giftRowId.toLowerCase()
        || quote.original.giftRowId !== quote.giftRowId || quote.proposed.giftRowId !== quote.giftRowId
        || quote.original.benefitId !== quote.benefitId || quote.proposed.benefitId !== quote.benefitId
        || quote.original.quantity !== quote.proposed.quantity
        || quote.proposed.rowKind !== selection.proposedRowKind
        || quote.proposed.referenceOfferId !== selection.proposedReferenceOfferId.toLowerCase()
        || quote.proposed.bundleId !== (selection.proposedBundleId?.toLowerCase() ?? null)
        || quote.proposed.bundleRevision !== selection.proposedBundleRevision) {
      return { ok: false, errorCode: "seller-participation-invalid" };
    }
    return { ok: true, quote };
  } catch {
    return { ok: false, errorCode: "host-unreachable" };
  }
}

/** Submits the seller's explicit agreement to the exact displayed quotation terms. */
export async function submitSellerGiftReplacement(
  sellerPartyId: string,
  requestId: string,
  quote: SellerGiftReplacementQuote,
  signal?: AbortSignal,
): Promise<{ ok: true; letter: SellerParticipationLetter | null } | { ok: false; errorCode: string; denied?: boolean }> {
  if (!scopeGuid(sellerPartyId) || !scopeGuid(requestId)
      || quote.requestId !== requestId.toLowerCase()
      || quote.sellerPartyId !== sellerPartyId.toLowerCase()
      || !guidOrNull(quote.proposed.referenceOfferId)) {
    return { ok: false, errorCode: "seller-participation-invalid-selection" };
  }
  try {
    const response = await fetch(
      `/v1/seller/promotion-participation-requests/${encodeURIComponent(requestId)}/gift-replacement`,
      {
        method: "POST",
        headers: sellerHeaders(sellerPartyId, currentActor(), { "Content-Type": "application/json" }),
        body: JSON.stringify({
          giftRowId: quote.giftRowId,
          proposedRowKind: quote.proposed.rowKind,
          proposedReferenceOfferId: quote.proposed.referenceOfferId,
          proposedBundleId: quote.proposed.bundleId,
          proposedBundleRevision: quote.proposed.bundleRevision,
          originalTermsFingerprint: quote.originalTermsFingerprint,
          proposedTermsFingerprint: quote.proposedTermsFingerprint,
          termsFingerprint: quote.termsFingerprint,
        }),
        signal,
      },
    );
    if (isDeniedStatus(response.status)) {
      return { ok: false, errorCode: "seller.authorization.denied", denied: true };
    }
    if (!response.ok) {
      return { ok: false, errorCode: await readSellerErrorCode(response, "seller.participation.gift-replacement-submit-failed") };
    }
    return { ok: true, letter: mapSellerParticipationLetter(await readJson(response)) };
  } catch {
    return { ok: false, errorCode: "host-unreachable" };
  }
}

/** Withdraws the authenticated seller's own pending proposal bound to its exact version. */
export async function withdrawSellerGiftReplacement(
  sellerPartyId: string,
  requestId: string,
  proposalId: string,
  proposalVersion: number,
  signal?: AbortSignal,
): Promise<{ ok: true; letter: SellerParticipationLetter | null } | { ok: false; errorCode: string; denied?: boolean }> {
  if (!scopeGuid(sellerPartyId) || !scopeGuid(requestId) || !scopeGuid(proposalId)
      || !Number.isSafeInteger(proposalVersion) || proposalVersion < 1) {
    return { ok: false, errorCode: "seller-participation-invalid-selection" };
  }
  try {
    const response = await fetch(
      `/v1/seller/promotion-participation-requests/${encodeURIComponent(requestId)}/gift-replacement/${encodeURIComponent(proposalId)}/withdraw`,
      {
        method: "POST",
        headers: sellerHeaders(sellerPartyId, currentActor(), { "Content-Type": "application/json" }),
        body: JSON.stringify({ proposalVersion }),
        signal,
      },
    );
    if (isDeniedStatus(response.status)) {
      return { ok: false, errorCode: "seller.authorization.denied", denied: true };
    }
    if (!response.ok) {
      return { ok: false, errorCode: await readSellerErrorCode(response, "seller.participation.gift-replacement-withdraw-failed") };
    }
    return { ok: true, letter: mapSellerParticipationLetter(await readJson(response)) };
  } catch {
    return { ok: false, errorCode: "host-unreachable" };
  }
}
