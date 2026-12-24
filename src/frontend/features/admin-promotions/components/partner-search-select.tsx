"use client";

import { useEffect, useMemo, useRef, useState } from "react";
import { SearchableSelect } from "../../../design-system";
import { partnerReferenceMessagesFor } from "../../../lib/i18n/partner-reference-messages.ts";
import { CampaignCustomerApiError } from "../api/campaign-customer-selection-api.ts";
import {
  createPartnerReferenceApi, partnerReferenceLabel, type PartnerReferenceRow,
} from "../api/partner-reference-api.ts";

export type PartnerSearchSelectProps = {
  request: (path: string, init: RequestInit) => Promise<Response>;
  value: string | null;
  onChange: (partyId: string) => void;
  culture: string;
  label?: string;
  disabled?: boolean;
  testId?: string;
  /** Partners already selected in another row of the same plan; never offered again here. */
  excludeIds?: ReadonlySet<string>;
};

type ResolveState =
  | { status: "idle" }
  | { status: "loading"; id: string }
  | { status: "valid"; id: string; label: string }
  | { status: "invalid"; id: string }
  | { status: "error"; id: string; error: unknown };

/** Central server-search partner combobox: 20 initial rows, scroll continuation, code/name labels only. */
export function PartnerSearchSelect({ request, value, onChange, culture, label, disabled, testId, excludeIds }: PartnerSearchSelectProps) {
  const copy = partnerReferenceMessagesFor(culture);
  const api = useMemo(() => createPartnerReferenceApi(request), [request]);
  const [search, setSearch] = useState("");
  const [term, setTerm] = useState("");
  const [rows, setRows] = useState<PartnerReferenceRow[]>([]);
  const [total, setTotal] = useState(0);
  const [page, setPage] = useState(0);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<unknown>(null);
  const [resolved, setResolved] = useState<ResolveState>({ status: "idle" });
  const generation = useRef(0);

  useEffect(() => {
    const handle = window.setTimeout(() => setTerm(search.trim()), 250);
    return () => window.clearTimeout(handle);
  }, [search]);

  useEffect(() => {
    const ticket = ++generation.current;
    setLoading(true);
    setError(null);
    api.search({ search: term, page: 1 }).then(result => {
      if (generation.current !== ticket) return;
      setRows(result.items);
      setTotal(result.totalCount);
      setPage(result.page);
    }).catch(reason => {
      if (generation.current !== ticket) return;
      setError(reason);
      setRows([]);
      setTotal(0);
      setPage(0);
    }).finally(() => {
      if (generation.current === ticket) setLoading(false);
    });
    return () => { generation.current++; };
  }, [api, term]);

  // Resolve the selected identity independently of the current search page. A selection that the
  // server neither lists nor resolves is reported as invalid (never silently dropped or replaced), a
  // failed request as unavailable/denied, and a pending resolve as loading — each with localized copy.
  // A changed value clears the previous label so stale options/labels never flash in a new context.
  useEffect(() => {
    if (!value) { setResolved({ status: "idle" }); return; }
    const found = rows.find(row => row.partyId === value);
    if (found) { setResolved({ status: "valid", id: value, label: partnerReferenceLabel(found) }); return; }
    let cancelled = false;
    setResolved({ status: "loading", id: value });
    api.resolve([value]).then(items => {
      if (cancelled) return;
      const hit = items.find(item => item.partyId === value);
      setResolved(hit ? { status: "valid", id: value, label: partnerReferenceLabel(hit) } : { status: "invalid", id: value });
    }).catch(reason => {
      if (!cancelled) setResolved({ status: "error", id: value, error: reason });
    });
    return () => { cancelled = true; };
  }, [api, rows, value]);

  const loadMore = () => {
    if (loading || !page || rows.length >= total || page >= 100000) return;
    const ticket = generation.current;
    setLoading(true);
    setError(null);
    api.search({ search: term, page: page + 1 }).then(result => {
      if (generation.current !== ticket) return;
      setRows(previous => {
        const known = new Set(previous.map(row => row.partyId));
        return [...previous, ...result.items.filter(row => !known.has(row.partyId))];
      });
      setTotal(result.totalCount);
      setPage(result.page);
    }).catch(reason => {
      if (generation.current === ticket) setError(reason);
    }).finally(() => {
      if (generation.current === ticket) setLoading(false);
    });
  };

  const options = useMemo(() => rows
    .filter(row => !excludeIds?.has(row.partyId))
    .map(row => {
      const text = partnerReferenceLabel(row);
      return { value: row.partyId, label: text, searchText: text };
    }), [rows, excludeIds]);

  // The trigger shows the resolved label for a valid selection; an invalid/unavailable selection keeps
  // its identity visible with explicit copy instead of collapsing to an empty placeholder.
  const current = resolved.status !== "idle" && resolved.id === value ? resolved : null;
  const selectedLabel = current?.status === "valid" ? current.label
    : current?.status === "invalid" ? copy.partnerInvalid
      : current?.status === "error" ? copy.partnerUnavailable
        : undefined;

  return <div className="min-w-0 space-y-1">
    <SearchableSelect
      options={options}
      value={value ?? ""}
      onChange={onChange}
      label={label ?? copy.partnerSearchLabel}
      placeholder={copy.partnerPlaceholder}
      searchLabel={copy.partnerSearchLabel}
      emptyLabel={error !== null ? copy.contractUnavailable : copy.partnerEmpty}
      disabled={disabled}
      testId={testId}
      fitViewport
      onSearchChange={setSearch}
      onLoadMore={rows.length < total ? loadMore : undefined}
      loadMoreLabel={copy.partnerLoadMore}
      loading={loading}
      loadingLabel={copy.partnerLoading}
      selectedLabel={selectedLabel}
    />
    {error !== null && <p role="alert" className="text-xs text-danger">
      {error instanceof CampaignCustomerApiError && [401, 403].includes(error.status) ? copy.contractDenied : copy.contractUnavailable}
    </p>}
    {value && current?.status === "invalid" ? <p role="alert" className="text-xs text-danger" data-testid={testId ? testId + "-invalid" : undefined}>{copy.partnerInvalid}</p> : null}
    {value && current?.status === "error" ? <p role="alert" className="text-xs text-danger" data-testid={testId ? testId + "-unavailable" : undefined}>
      {current.error instanceof CampaignCustomerApiError && [401, 403].includes(current.error.status) ? copy.contractDenied : copy.partnerUnavailable}
    </p> : null}
    {value && current?.status === "loading" ? <p className="text-xs text-muted" role="status">{copy.partnerLoading}</p> : null}
  </div>;
}
