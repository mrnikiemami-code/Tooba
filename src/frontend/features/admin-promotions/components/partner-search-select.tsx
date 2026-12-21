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
};

/** Central server-search partner combobox: 20 initial rows, scroll continuation, code/name labels only. */
export function PartnerSearchSelect({ request, value, onChange, culture, label, disabled, testId }: PartnerSearchSelectProps) {
  const copy = partnerReferenceMessagesFor(culture);
  const api = useMemo(() => createPartnerReferenceApi(request), [request]);
  const [search, setSearch] = useState("");
  const [term, setTerm] = useState("");
  const [rows, setRows] = useState<PartnerReferenceRow[]>([]);
  const [total, setTotal] = useState(0);
  const [page, setPage] = useState(0);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<unknown>(null);
  const [resolved, setResolved] = useState<{ id: string; label: string } | null>(null);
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

  useEffect(() => {
    if (!value) return;
    const found = rows.find(row => row.partyId === value);
    if (found) {
      setResolved({ id: value, label: partnerReferenceLabel(found) });
      return;
    }
    let cancelled = false;
    api.resolve([value]).then(items => {
      if (cancelled) return;
      const hit = items.find(item => item.partyId === value);
      setResolved(hit ? { id: value, label: partnerReferenceLabel(hit) } : null);
    }).catch(() => { if (!cancelled) setResolved(null); });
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

  const options = useMemo(() => rows.map(row => {
    const text = partnerReferenceLabel(row);
    return { value: row.partyId, label: text, searchText: text };
  }), [rows]);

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
      selectedLabel={value && resolved?.id === value ? resolved.label : undefined}
    />
    {error !== null && <p role="alert" className="text-xs text-danger">
      {error instanceof CampaignCustomerApiError && [401, 403].includes(error.status) ? copy.contractDenied : copy.contractUnavailable}
    </p>}
  </div>;
}
