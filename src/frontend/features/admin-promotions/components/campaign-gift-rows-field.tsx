"use client";

import { useEffect, useState } from "react";
import { Button, Input, Select } from "../../../design-system";
import { promotionReferenceMessagesFor } from "../../../lib/i18n/messages.ts";
import type { PartnerReferenceMessages } from "../../../lib/i18n/partner-reference-messages.ts";
import type { CampaignContractGiftRowInput } from "../api/campaign-contract-api.ts";
import {
  loadPromotionReferencePage, loadBundleReferenceRevisions, bundleReferenceIdentity, PROMOTION_REFERENCE_PAGE_SIZE,
  type PromotionReferenceRow, type PromotionReferenceRequest,
} from "../api/condition-reference-api.ts";
import { loadSellerReferencePage } from "../api/seller-promotion-reference-api.ts";
import { contractGiftRowKinds, newContractGiftRow } from "../api/contract-draft.ts";
import { CampaignCatalogReferencePicker } from "./campaign-catalog-reference-picker.tsx";
import { catalogReferenceLabel, catalogReferenceNumber } from "./catalog-reference-display.ts";
import { exactBundleReferenceConstraint, referenceOfferEligible, referenceIdentity } from "../api/campaign-reference-admission.ts";

const SELECTED_GIFT_PAGE_SIZE = 8;

export const offerName = (row?: PromotionReferenceRow): string =>
  [row?.offer?.productTitle, row?.offer?.variantLabel].filter(Boolean).join(" · ") || row?.label || "";
export const offerSeller = (row?: PromotionReferenceRow): string =>
  row?.offer?.sellerLabel ?? row?.price?.sellerId ?? "";
export const offerPrice = (row?: PromotionReferenceRow): string =>
  row?.price?.amount != null ? String(row.price.amount) : "";
export const offerCurrency = (row?: PromotionReferenceRow): string => row?.price?.currency ?? "";
export const bundleSeller = (row?: PromotionReferenceRow): string =>
  row?.bundle?.sellerLabel ?? row?.bundle?.sellerPartyId ?? "";
export const bundleMemberOfferIds = (row?: PromotionReferenceRow): string[] =>
  (row?.bundle?.components ?? [])
    .filter(component => row?.bundle?.sellerPartyId
      && component.sellerPartyId.toLowerCase() === row.bundle.sellerPartyId.toLowerCase())
    .map(component => component.offerId);

/** Bounded actor/identity-scoped metadata read. An unavailable request or stale snapshot is never displayed. */
export function useReferenceRows(offerIds: readonly string[], bundleKeys: readonly string[], request?: PromotionReferenceRequest | null,
  lane: "admin" | "seller" = "admin", sellerId?: string): Record<string, PromotionReferenceRow> {
  type Snapshot = { request: PromotionReferenceRequest | null | undefined; key: string; rows: Record<string, PromotionReferenceRow> };
  const [loaded, setLoaded] = useState<Snapshot | null>(null);
  const offerKey = [...new Set(offerIds.map(referenceIdentity).filter(Boolean))].sort().join(",");
  const bundleKey = [...new Set(bundleKeys.filter(Boolean))].sort().join(",");
  const key = JSON.stringify([offerKey, bundleKey, lane, sellerId]);
  useEffect(() => {
    if (request === null || (lane === "seller" && !request) || (!offerKey && !bundleKey)) return;
    let cancelled = false;
    void (async () => {
      const rows: Record<string, PromotionReferenceRow> = {};
      const ids = offerKey ? offerKey.split(",") : [];
      try {
        const groupRows: PromotionReferenceRow[] = [];
        for (let index = 0; index < ids.length; index += PROMOTION_REFERENCE_PAGE_SIZE) {
          const chunk = ids.slice(index, index + PROMOTION_REFERENCE_PAGE_SIZE);
          const allowed = new Set(chunk);
          const result = lane === "seller"
            ? await loadSellerReferencePage("offer", "", 1, chunk, "gift", request!, { sellerId })
            : await loadPromotionReferencePage("offer", "", 1, chunk, "gift", request ?? undefined);
          const identities = result.rows.map(row => referenceIdentity(row.id));
          if (new Set(identities).size !== identities.length || identities.some(id => !allowed.has(id))) throw new Error("reference-unavailable");
          groupRows.push(...result.rows);
        }
        groupRows.forEach(row => { rows[referenceIdentity(row.id)] = row; });
      } catch { /* unavailable identities stay unavailable */ }
      try {
        const bundles = await loadBundleReferenceRevisions(bundleKey ? bundleKey.split(",") : [], request, lane, sellerId);
        bundles.forEach(row => { rows[bundleReferenceIdentity(row.id, row.bundle?.bundleRevision)] = row; });
      } catch { /* do not substitute the current revision */ }
      if (!cancelled) setLoaded({ request, key, rows });
    })();
    return () => { cancelled = true; };
  }, [offerKey, bundleKey, key, request, lane, sellerId]);
  return request !== null && loaded !== null && loaded.request === request && loaded.key === key ? loaded.rows : {};
}

type GiftPickerRequest = { rowId: string; mode: "offer" | "bundle" }
  | { rowId: string; mode: "reference-offer"; bundleId: string; revision: number; sellerId: string; includeIds: readonly string[] };

export function GiftRowsField(props: {
  rows: CampaignContractGiftRowInput[];
  allowedKinds: readonly string[];
  minRows: number;
  maxRows: number;
  lockQuantity: boolean;
  busy: boolean;
  copy: PartnerReferenceMessages;
  culture: string;
  currency: string;
  optionLabel: (token: string | null) => string;
  addLabel: string;
  removeLabel: string;
  onChange: (rows: CampaignContractGiftRowInput[]) => void;
}) {
  const { rows, allowedKinds, minRows, maxRows, lockQuantity, busy, copy, culture, currency, optionLabel, onChange } = props;
  const m = promotionReferenceMessagesFor(culture);
  const [page, setPage] = useState(1);
  const [picker, setPicker] = useState<GiftPickerRequest | null>(null);
  const references = useReferenceRows(
    rows.map(row => row.offerId ?? ""),
    rows.map(row => row.rowKind === "bundle" ? bundleReferenceIdentity(row.bundleId, row.bundleRevision) : ""));
  const referenceFor = (id: string | null | undefined) => {
    const key = id?.trim().toLowerCase();
    return key ? references[key] : undefined;
  };
  const pageCount = Math.max(1, Math.ceil(rows.length / SELECTED_GIFT_PAGE_SIZE));
  const currentPage = Math.min(page, pageCount);
  const start = (currentPage - 1) * SELECTED_GIFT_PAGE_SIZE;
  const visible = rows.slice(start, start + SELECTED_GIFT_PAGE_SIZE);
  const update = (rowId: string, patch: Partial<CampaignContractGiftRowInput>) =>
    onChange(rows.map(row => row.rowId === rowId ? { ...row, ...patch } : row));
  const remove = (rowId: string) => {
    const next = rows.filter(item => item.rowId !== rowId);
    onChange(next);
    setPicker(current => current?.rowId === rowId ? null : current);
    const nextPageCount = Math.max(1, Math.ceil(next.length / SELECTED_GIFT_PAGE_SIZE));
    if (currentPage > nextPageCount) setPage(nextPageCount);
  };
  const changeKind = (rowId: string, kind: string) => {
    setPicker(null);
    onChange(rows.map(row => row.rowId === rowId
      ? kind === "bundle"
        ? { rowId: row.rowId, rowKind: "bundle", offerId: "", bundleId: "", bundleRevision: 1, quantity: row.quantity }
        : { rowId: row.rowId, rowKind: "offer", offerId: "", bundleId: null, bundleRevision: null, quantity: row.quantity }
      : row));
  };
  const referenceConstraintFor = (row: CampaignContractGiftRowInput) =>
    row.rowKind === "bundle" && row.bundleId
      ? exactBundleReferenceConstraint(referenceFor(bundleReferenceIdentity(row.bundleId, row.bundleRevision)), { bundleId: row.bundleId, revision: row.bundleRevision, currency })
      : null;
  const openReferenceOfferPicker = (row: CampaignContractGiftRowInput) => {
    const constraint = referenceConstraintFor(row);
    if (!constraint || !row.bundleId || !row.bundleRevision) return;
    setPicker({ rowId: row.rowId, mode: "reference-offer", bundleId: row.bundleId, revision: row.bundleRevision, ...constraint });
  };
  const selectedCount = m.refSelectedCount
    .replace("{count}", String(rows.length)).replace("{limit}", String(maxRows));
  const pageStatus = m.refPageStatus
    .replace("{page}", String(currentPage)).replace("{pages}", String(pageCount));
  return <div className="space-y-2">
    {rows.length === 0
      ? <p className="text-xs text-muted">{m.refGiftEmpty}</p>
      : <div className="overflow-x-auto rounded-lg border border-border" data-testid="gift-selected-table-wrap">
        <table className="w-full min-w-[760px] border-collapse text-start text-xs" data-testid="gift-selected-table">
          <thead>
            <tr className="bg-secondary/40 text-[11px] text-muted">
              <th scope="col" className="px-2 py-1.5 text-start font-bold">{m.refNameColumn}</th>
              <th scope="col" className="px-2 py-1.5 text-start font-bold">{copy.contractGiftRowKind}</th>
              <th scope="col" className="px-2 py-1.5 text-start font-bold">{m.refSellerColumn}</th>
              <th scope="col" className="px-2 py-1.5 text-start font-bold">{m.refPriceColumn}</th>
              <th scope="col" className="px-2 py-1.5 text-start font-bold">{m.refCurrencyColumn}</th>
              <th scope="col" className="px-2 py-1.5 text-start font-bold">{copy.contractGiftRowQuantity}</th>
              <th scope="col" className="px-2 py-1.5 text-start font-bold" />
            </tr>
          </thead>
          <tbody>
            {visible.map((row, rowIndex) => {
              const i = start + rowIndex;
              const isBundle = row.rowKind === "bundle";
              const offerRef = referenceFor(row.offerId);
              const bundleRef = isBundle ? referenceFor(bundleReferenceIdentity(row.bundleId, row.bundleRevision)) : undefined;
              const referenceOfferRef = isBundle ? offerRef : undefined;
              const constraint = referenceConstraintFor(row);
              const offerIssue = !isBundle && offerRef && (
                (offerRef.offer?.status ?? "").toLowerCase() !== "active" || offerRef.offer?.giftCapable !== true
                || !(offerRef.price && offerRef.price.amount !== null && offerRef.price.amount > 0)
                || !/^[A-Z]{3}$/.test(offerRef.price.currency)
                || (Boolean(currency) && offerRef.price.currency !== currency));
              const bundleIssue = isBundle && Boolean(row.bundleId) && !constraint;
              const referenceIssue = isBundle && referenceOfferRef && constraint
                && !referenceOfferEligible(referenceOfferRef, { purpose: "gift", currency, sellerId: constraint.sellerId, includeIds: constraint.includeIds });
              return <tr key={row.rowId} className="border-t border-border align-top"
                data-testid={"gift-selected-row-" + i} data-gift-kind={row.rowKind}>
                <td className="px-2 py-1.5">
                  {isBundle
                    ? <div className="space-y-1">
                      <p className="font-medium break-words">{row.bundleId ? catalogReferenceLabel(constraint ? bundleRef?.label : undefined, row.bundleId, copy.contractReferenceUnavailable) : m.refDash}</p>
                      {bundleRef?.bundle && <p className="text-[11px] text-muted">
                        rev {row.bundleRevision ?? m.refDash}{constraint ? " · " + optionLabel(bundleRef.bundle.compositionMode ?? null) : ""}
                      </p>}
                      <Button type="button" tone="secondary" disabled={busy} data-testid={"gift-bundle-pick-" + i}
                        onClick={() => setPicker({ rowId: row.rowId, mode: "bundle" })}>
                        {row.bundleId ? copy.contractChange : copy.contractSelectBundle}
                      </Button>
                      {bundleIssue && <p role="alert" className="text-[11px] text-danger">{bundleRef ? m.refBundleInvalid : copy.contractReferenceUnavailable}</p>}
                      <div className="space-y-1 rounded-ds border border-border p-1.5">
                        <p className="text-[11px] text-muted">{copy.contractReferenceOfferPick}</p>
                        <p className="break-words">{row.offerId ? catalogReferenceLabel(offerName(referenceOfferRef), row.offerId, copy.contractReferenceUnavailable) : m.refDash}</p>
                        {referenceOfferRef && <p className="text-[11px] text-muted">
                          {catalogReferenceLabel(offerSeller(referenceOfferRef), referenceOfferRef.price?.sellerId, copy.contractReferenceUnavailable)} · {catalogReferenceNumber(referenceOfferRef.price?.amount, culture, m.refDash)} {offerCurrency(referenceOfferRef) || m.refDash}
                        </p>}
                        <Button type="button" tone="secondary" disabled={busy || !constraint}
                          data-testid={"gift-reference-offer-pick-" + i}
                          onClick={() => openReferenceOfferPicker(row)}>
                          {row.offerId ? copy.contractChange : copy.contractReferenceOfferPick}
                        </Button>
                        {referenceIssue && <p role="alert" className="text-[11px] text-danger">{m.refReferenceOfferInvalid}</p>}
                      </div>
                    </div>
                    : <div className="space-y-1">
                      <p className="font-medium break-words">{row.offerId ? catalogReferenceLabel(offerName(offerRef), row.offerId, copy.contractReferenceUnavailable) : m.refDash}</p>
                      <Button type="button" tone="secondary" disabled={busy} data-testid={"gift-offer-pick-" + i}
                        onClick={() => setPicker({ rowId: row.rowId, mode: "offer" })}>
                        {row.offerId ? copy.contractChange : copy.contractSelectOffer}
                      </Button>
                      {offerIssue && <p role="alert" className="text-[11px] text-danger">{m.refOfferInvalid}</p>}
                    </div>}
                </td>
                <td className="px-2 py-1.5">
                  <Select value={row.rowKind} disabled={busy || allowedKinds.length < 2}
                    id={"gift-kind-" + i} data-testid={"gift-kind-" + i}
                    onChange={event => changeKind(row.rowId, event.target.value)}>
                    {contractGiftRowKinds.filter(kind => allowedKinds.includes(kind))
                      .map(kind => <option key={kind} value={kind}>{optionLabel(kind)}</option>)}
                  </Select>
                </td>
                <td className="px-2 py-1.5 break-words">{isBundle
                  ? (row.bundleId ? catalogReferenceLabel(constraint ? bundleSeller(bundleRef) : undefined, bundleRef?.bundle?.sellerPartyId, copy.contractReferenceUnavailable) : m.refDash)
                  : (row.offerId ? catalogReferenceLabel(offerSeller(offerRef), offerRef?.price?.sellerId, copy.contractReferenceUnavailable) : m.refDash)}</td>
                <td className="px-2 py-1.5 tabular-nums">{isBundle
                  ? catalogReferenceNumber(referenceOfferRef?.price?.amount, culture, m.refDash)
                  : catalogReferenceNumber(offerRef?.price?.amount, culture, m.refDash)}</td>
                <td className="px-2 py-1.5">{isBundle
                  ? (constraint ? bundleRef?.bundle?.currency || m.refDash : m.refDash)
                  : (offerCurrency(offerRef) || m.refDash)}</td>
                <td className="px-2 py-1.5">
                  <Input type="number" min={1} step={1} dir="ltr" className="!w-20" disabled={busy || lockQuantity}
                    id={"gift-qty-" + i} data-testid={"gift-qty-" + i} value={row.quantity}
                    onChange={event => update(row.rowId, { quantity: Number(event.target.value) })} />
                </td>
                <td className="px-2 py-1.5">
                  <Button type="button" tone="secondary" disabled={busy || rows.length <= minRows}
                    data-testid={"gift-remove-" + i} onClick={() => remove(row.rowId)}>{props.removeLabel}</Button>
                </td>
              </tr>;
            })}
          </tbody>
        </table>
      </div>}
    {pageCount > 1 && <div className="flex flex-wrap items-center justify-between gap-2 text-[11px]">
      <span className="text-muted tabular-nums" data-testid="gift-page-status">{pageStatus}</span>
      <div className="flex items-center gap-1.5">
        <Button type="button" tone="secondary" disabled={currentPage <= 1}
          data-testid="gift-page-prev" onClick={() => setPage(Math.max(1, currentPage - 1))}>{m.refPagePrev}</Button>
        <Button type="button" tone="secondary" disabled={currentPage >= pageCount}
          data-testid="gift-page-next" onClick={() => setPage(Math.min(pageCount, currentPage + 1))}>{m.refPageNext}</Button>
      </div>
    </div>}
    <div className="flex flex-wrap items-center justify-between gap-2">
      <span className="text-[11px] text-muted tabular-nums" data-testid="gift-selected-count">{selectedCount}</span>
      <Button type="button" tone="secondary" disabled={busy || rows.length >= maxRows}
        data-testid="gift-row-add"
        onClick={() => onChange([...rows, newContractGiftRow(allowedKinds.includes("bundle") && allowedKinds.length === 1 ? "bundle" : "offer")])}>
        {props.addLabel}
      </Button>
    </div>
    {picker && (() => {
      const row = rows.find(item => item.rowId === picker.rowId);
      if (!row) return null;
      if (picker.mode === "offer") {
        const existingIds = new Set(rows.filter(item => item.rowId !== row.rowId && item.rowKind === "offer" && item.offerId)
          .map(item => (item.offerId ?? "").toLowerCase()));
        const current = referenceFor(row.offerId);
        return <CampaignCatalogReferencePicker
          kind="offer" single offerPurpose="gift" requiredCurrency={currency} disabled={busy}
          title={copy.contractOfferPickerTitle}
          existingIds={existingIds}
          initialSelected={current ? [current] : undefined}
          onConfirm={selected => {
            const picked = selected[0];
            if (!picked) return;
            update(row.rowId, { offerId: picked.id, bundleId: null, bundleRevision: null });
            setPicker(null);
          }}
          onClose={() => setPicker(null)} />;
      }
      if (picker.mode === "bundle") {
        const existingIds = new Set(rows.filter(item => item.rowId !== row.rowId && item.rowKind === "bundle" && item.bundleId)
          .map(item => (item.bundleId ?? "").toLowerCase()));
        const current = referenceFor(bundleReferenceIdentity(row.bundleId, row.bundleRevision));
        return <CampaignCatalogReferencePicker
          kind="bundle" single requiredCurrency={currency} disabled={busy}
          title={copy.contractBundlePickerTitle}
          existingIds={existingIds}
          initialSelected={current ? [current] : undefined}
          onConfirm={selected => {
            const picked = selected[0];
            if (!picked) return;
            update(row.rowId, { bundleId: picked.id, bundleRevision: picked.bundle!.bundleRevision!, offerId: "" });
            setPicker(null);
          }}
          onClose={() => setPicker(null)} />;
      }
      if (picker.mode !== "reference-offer" || row.bundleId !== picker.bundleId || row.bundleRevision !== picker.revision) return null;
      const constraint = referenceConstraintFor(row);
      if (!constraint || referenceIdentity(constraint.sellerId) !== referenceIdentity(picker.sellerId)) return null;
      const current = referenceFor(row.offerId);
      return <CampaignCatalogReferencePicker
        kind="offer" single offerPurpose="gift" requiredCurrency={currency} requiredSellerId={constraint.sellerId} disabled={busy}
        title={copy.contractReferenceOfferPick}
        includeIds={constraint.includeIds}
        initialSelected={current ? [current] : undefined}
        onConfirm={selected => {
          const picked = selected[0];
          if (!picked || !referenceOfferEligible(picked, { purpose: "gift", currency, sellerId: constraint.sellerId, includeIds: constraint.includeIds })) return;
          update(row.rowId, { offerId: picked.id });
          setPicker(null);
        }}
        onClose={() => setPicker(null)} />;
    })()}
  </div>;
}
