"use client";

import { useEffect, useMemo, useRef, useState } from "react";
import { Button, Field, Input } from "../../../design-system";
import { useRegistryLocale } from "../../../lib/i18n/locale-context";
import { partnerReferenceMessagesFor } from "../../../lib/i18n/partner-reference-messages.ts";
import { promotionCustomerMessagesFor } from "../../../lib/i18n/promotion-customer-messages.ts";
import { CampaignCustomerApiError, type CampaignCustomerOwner } from "../api/campaign-customer-selection-api.ts";
import {
  commercialCampaignCollectionPath, createCommercialCampaignApi,
  type CommercialCampaignCreate, type CommercialCampaignPage,
} from "../api/commercial-campaign-api.ts";
import { CampaignContractEditor } from "./campaign-contract-editor.tsx";
import { CommercialCampaignDateTime } from "./commercial-campaign-date-time.tsx";

export type CampaignContractWorkspaceProps = {
  owner: CampaignCustomerOwner;
  authenticatedSellerPartyId?: string;
  authorityKey: string;
  request: (path: string, init: RequestInit) => Promise<Response>;
};

/** Operational S11 promotions workspace: campaign list/create, then full contract authoring. */
export function CampaignContractWorkspace(props: CampaignContractWorkspaceProps) {
  return <ScopedContractWorkspace key={JSON.stringify([props.authorityKey, commercialCampaignCollectionPath(props.owner), props.authenticatedSellerPartyId])} {...props} />;
}

function ScopedContractWorkspace({ owner, authenticatedSellerPartyId, authorityKey, request }: CampaignContractWorkspaceProps) {
  const { locale } = useRegistryLocale();
  const copy = promotionCustomerMessagesFor(locale.culture);
  const contract = partnerReferenceMessagesFor(locale.culture);
  const number = new Intl.NumberFormat(locale.culture);
  const dates = new Intl.DateTimeFormat(locale.culture, { calendar: locale.calendar === "jalali" ? "persian" : "gregory", dateStyle: "medium", timeStyle: "short" });
  const collectionPath = commercialCampaignCollectionPath(owner);
  const api = useMemo(() => createCommercialCampaignApi(owner, request, authenticatedSellerPartyId), [collectionPath, request, authenticatedSellerPartyId]);
  const [page, setPage] = useState<CommercialCampaignPage | null>(null);
  const [selectedId, setSelectedId] = useState<string | null>(null);
  const [createOpen, setCreateOpen] = useState(false);
  const [name, setName] = useState("");
  const [from, setFrom] = useState("");
  const [to, setTo] = useState("");
  const [busy, setBusy] = useState(true);
  const [error, setError] = useState<unknown>(null);
  const [unknownCreate, setUnknownCreate] = useState(false);
  const pendingCreate = useRef<{ id: string; input: CommercialCampaignCreate } | null>(null);
  const locked = useRef(false);
  const generation = useRef(0);

  const run = async (action: (active: () => boolean) => Promise<void>) => {
    if (locked.current) return;
    locked.current = true;
    const ticket = ++generation.current;
    const active = () => generation.current === ticket;
    setBusy(true);
    setError(null);
    try { await action(active); }
    catch (reason) { if (active()) setError(reason); }
    finally { if (active()) { locked.current = false; setBusy(false); } }
  };
  const load = (nextPage = 1) => run(async active => {
    const next = await api.list(nextPage);
    if (!active()) return;
    setPage(next);
  });
  useEffect(() => {
    setPage(null);
    setSelectedId(null);
    void load();
    return () => { generation.current++; locked.current = false; };
  }, [api]);
  const valid = Boolean(name.trim()) && name.trim().length <= 256 && Number.isFinite(Date.parse(from))
    && (!to || (Number.isFinite(Date.parse(to)) && Date.parse(to) > Date.parse(from)));
  const submitCreation = (recovery: boolean) => {
    const pending = pendingCreate.current;
    if (!pending || busy) return;
    void run(async active => {
      let accepted = false;
      try {
        const receipt = await api.create(pending.input, pending.id);
        accepted = true;
        if (!active()) return;
        pendingCreate.current = null;
        setUnknownCreate(false);
        setCreateOpen(false);
        setName(""); setFrom(""); setTo("");
        setPage(null);
        setSelectedId(receipt.campaignId);
      } catch (reason) {
        if (active()) {
          if (recovery || accepted || !(reason instanceof CampaignCustomerApiError) || reason.status === 0
              || reason.status >= 500 || reason.status === 404 || reason.status === 409) {
            // Freeze the exact operation. No list-based guess and no new ID on recovery.
            setUnknownCreate(true); setCreateOpen(false); setPage(null);
          } else {
            pendingCreate.current = null;
          }
        }
        throw reason;
      }
    });
  };
  const create = () => {
    if (!valid || busy || unknownCreate || !createOpen || locked.current) return;
    pendingCreate.current = { id: crypto.randomUUID(), input: { name, effectiveFrom: from, effectiveTo: to || null } };
    submitCreation(false);
  };

  if (selectedId) return <CampaignContractEditor owner={owner} campaignId={selectedId} authorityKey={authorityKey}
    request={request} onExit={() => { setSelectedId(null); void load(1); }} />;

  return <section className="min-w-0 space-y-4 rounded-ds border border-border bg-surface p-4" dir={locale.direction} lang={locale.culture} data-testid="campaign-contract-workspace">
    <header className="flex flex-wrap items-center justify-between gap-2">
      <h1 className="text-lg font-semibold">{contract.contractWorkspaceTitle}</h1>
      <Button type="button" disabled={busy || unknownCreate || !page} onClick={() => { setCreateOpen(true); setError(null); }}
        data-testid="contract-new">{copy.commercialCampaignCreate}</Button>
    </header>
    <p className="text-sm text-muted">{contract.contractWorkspaceNote}</p>
    {busy && <p role="status">{copy.preparingSelection}</p>}
    {unknownCreate && <div role="alert" className="space-y-2 text-sm text-warning">
      <p>{copy.commercialCampaignUnknownCreate}</p>
      <Button type="button" tone="secondary" disabled={busy} onClick={() => submitCreation(true)}>{copy.commercialCampaignRecover}</Button>
    </div>}
    {error !== null && <div role="alert" className="space-y-2 text-sm text-danger">
      <p>{error instanceof CampaignCustomerApiError && [401, 403].includes(error.status) ? copy.selectionDenied
        : error instanceof CampaignCustomerApiError && error.status === 400 ? copy.commercialCampaignCreateValidation : copy.selectionUnavailable}</p>
      {!unknownCreate && !createOpen && <Button type="button" tone="secondary" disabled={busy} onClick={() => void load(page?.page ?? 1)}>{copy.selectionRetry}</Button>}
    </div>}
    {createOpen && <form className="space-y-3 rounded-ds border border-border p-3" onSubmit={event => { event.preventDefault(); create(); }}>
      <Field id="contract-create-name" label={copy.commercialCampaignName}><Input value={name} maxLength={256} required disabled={busy} onChange={event => setName(event.target.value)} /></Field>
      <div className="grid gap-3 sm:grid-cols-2">
        <CommercialCampaignDateTime id="contract-create-from" label={copy.commercialCampaignStart} value={from} onChange={setFrom} disabled={busy} />
        <CommercialCampaignDateTime id="contract-create-to" label={copy.commercialCampaignEnd} value={to} onChange={setTo} disabled={busy} />
      </div>
      <p className="text-xs text-muted">{copy.commercialCampaignLocalTime}</p>
      <div className="flex flex-wrap gap-2">
        <Button type="submit" disabled={busy || !valid || unknownCreate} data-testid="contract-create">{copy.commercialCampaignCreate}</Button>
        <Button type="button" tone="secondary" disabled={busy} onClick={() => { setCreateOpen(false); setName(""); setFrom(""); setTo(""); setError(null); }}>{copy.cancel}</Button>
      </div>
    </form>}
    {page && !createOpen && <>
      {page.rows.length ? <div className="divide-y divide-border rounded-ds border border-border">
        {page.rows.map(row => <article key={row.campaignId} className="flex min-w-0 flex-wrap items-center justify-between gap-3 p-3">
          <div className="min-w-0 space-y-1">
            <h2 className="break-words text-sm font-semibold">{row.name}</h2>
            <p className="text-xs text-muted">{dates.format(new Date(row.effectiveFrom))}{row.effectiveTo ? " — " + dates.format(new Date(row.effectiveTo)) : ""}</p>
            <p className="text-xs text-muted">{copy.commercialCampaignRevision}: {number.format(row.revision)}</p>
          </div>
          <Button type="button" tone="secondary" disabled={busy || unknownCreate} onClick={() => setSelectedId(row.campaignId)}
            data-testid={"contract-open-" + row.campaignId}>{contract.contractWorkspaceOpen}</Button>
        </article>)}
      </div> : <p className="text-sm text-muted">{copy.noResults}</p>}
      <div className="flex flex-wrap items-center justify-between gap-2">
        <Button type="button" tone="secondary" disabled={busy || page.page <= 1} onClick={() => void load(page.page - 1)}>{copy.commercialCampaignPrevious}</Button>
        <span className="text-sm text-muted">{number.format(page.page)} / {number.format(Math.max(1, Math.ceil(page.totalCount / 20)))}</span>
        <Button type="button" tone="secondary" disabled={busy || page.page >= 100000 || page.page * 20 >= page.totalCount}
          onClick={() => void load(page.page + 1)}>{copy.commercialCampaignNext}</Button>
      </div>
    </>}
  </section>;
}
