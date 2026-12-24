"use client";

import { useEffect, useMemo, useRef, useState } from "react";
import { SearchableSelect } from "../../../design-system";
import { partnerReferenceMessagesFor } from "../../../lib/i18n/partner-reference-messages.ts";
import { CampaignCustomerApiError } from "../api/campaign-customer-selection-api.ts";
import {
  createPartnerReferenceApi, currentPartnerSnapshot, isPartnerPartyId, partnerReferenceLabel,
  type PartnerReferenceRow, type PartnerRequestSnapshot,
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
  | { status: "loading" }
  | { status: "valid"; label: string }
  | { status: "invalid" }
  | { status: "error"; error: unknown };

type SearchState = { rows: PartnerReferenceRow[]; total: number; page: number; loading: boolean; error: unknown };
const EMPTY_ROWS: PartnerReferenceRow[] = [];

/** Central server-search partner combobox: 20 initial rows, scroll continuation, code/name labels only. */
export function PartnerSearchSelect({ request, value, onChange, culture, label, disabled, testId, excludeIds }: PartnerSearchSelectProps) {
  const copy = partnerReferenceMessagesFor(culture);
  const api = useMemo(() => createPartnerReferenceApi(request), [request]);
  const [search, setSearch] = useState("");
  const [term, setTerm] = useState("");
  const [searchResult, setSearchResult] = useState<PartnerRequestSnapshot<SearchState> | null>(null);
  const [resolution, setResolution] = useState<PartnerRequestSnapshot<ResolveState> | null>(null);
  const generation = useRef(0);
  const selectedId = value?.trim().toLowerCase() ?? "";

  // Invalidate stale data during render, not only in an effect. The previous actor/query must not
  // supply options or labels while the current request is pending, even for the same selected id.
  const currentSearch = search.trim() === term ? currentPartnerSnapshot(searchResult, request, term) : undefined;
  const rows = currentSearch?.rows ?? EMPTY_ROWS;
  const total = currentSearch?.total ?? 0;
  const page = currentSearch?.page ?? 0;
  const loading = currentSearch?.loading ?? true;
  const error = currentSearch?.error ?? null;
  const current = selectedId ? currentPartnerSnapshot(resolution, request, selectedId) : undefined;
  const resolving = Boolean(selectedId) && (!current || current.status === "loading");

  useEffect(() => {
    const handle = window.setTimeout(() => setTerm(search.trim()), 250);
    return () => window.clearTimeout(handle);
  }, [search]);

  useEffect(() => {
    const ticket = ++generation.current;
    setSearchResult({ request, key: term, value: { rows: [], total: 0, page: 0, loading: true, error: null } });
    api.search({ search: term, page: 1 }).then(result => {
      if (generation.current !== ticket) return;
      setSearchResult({ request, key: term, value: { rows: result.items, total: result.totalCount, page: result.page, loading: false, error: null } });
    }).catch(reason => {
      if (generation.current !== ticket) return;
      setSearchResult({ request, key: term, value: { rows: [], total: 0, page: 0, loading: false, error: reason } });
    });
    return () => { generation.current++; };
  }, [api, request, term]);

  // Resolve the selected identity independently of search pages. Keep the input identity intact;
  // missing/inactive, transport error and loading are separate localized states.
  useEffect(() => {
    if (!selectedId) { setResolution(null); return; }
    if (!isPartnerPartyId(selectedId)) {
      setResolution({ request, key: selectedId, value: { status: "invalid" } });
      return;
    }
    let cancelled = false;
    setResolution({ request, key: selectedId, value: { status: "loading" } });
    api.resolve([selectedId]).then(items => {
      if (cancelled) return;
      const hit = items.find(item => item.partyId === selectedId);
      setResolution({ request, key: selectedId, value: hit
        ? { status: "valid", label: partnerReferenceLabel(hit) }
        : { status: "invalid" } });
    }).catch(reason => {
      if (!cancelled) setResolution({ request, key: selectedId, value: { status: "error", error: reason } });
    });
    return () => { cancelled = true; };
  }, [api, request, selectedId]);

  const loadMore = () => {
    if (!currentSearch || loading || !page || rows.length >= total || page >= 100000) return;
    const ticket = generation.current;
    setSearchResult({ request, key: term, value: { ...currentSearch, loading: true, error: null } });
    api.search({ search: term, page: page + 1 }).then(result => {
      if (generation.current !== ticket) return;
      const known = new Set(rows.map(row => row.partyId));
      setSearchResult({ request, key: term, value: {
        rows: [...rows, ...result.items.filter(row => !known.has(row.partyId))],
        total: result.totalCount, page: result.page, loading: false, error: null,
      } });
    }).catch(reason => {
      if (generation.current === ticket) {
        setSearchResult({ request, key: term, value: { ...currentSearch, loading: false, error: reason } });
      }
    });
  };

  // SearchableSelect gives its selected option precedence over selectedLabel. Do not let a search
  // row mask an invalid, unavailable or still-resolving identity.
  const selectedIsValid = current?.status === "valid";
  const options = useMemo(() => rows
    .filter(row => !excludeIds?.has(row.partyId) && (row.partyId !== selectedId || selectedIsValid))
    .map(row => {
      const text = partnerReferenceLabel(row);
      return { value: row.partyId, label: text, searchText: text };
    }), [rows, excludeIds, selectedId, selectedIsValid]);
  const selectedLabel = current?.status === "valid" ? current.label
    : current?.status === "invalid" ? copy.partnerInvalid
      : current?.status === "error" ? copy.partnerUnavailable
        : resolving ? copy.partnerLoading : undefined;

  return <div className="min-w-0 space-y-1">
    <SearchableSelect
      options={options}
      value={selectedId}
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
    {selectedId && current?.status === "invalid" ? <p role="alert" className="text-xs text-danger" data-testid={testId ? testId + "-invalid" : undefined}>{copy.partnerInvalid}</p> : null}
    {selectedId && current?.status === "error" ? <p role="alert" className="text-xs text-danger" data-testid={testId ? testId + "-unavailable" : undefined}>
      {current.error instanceof CampaignCustomerApiError && [401, 403].includes(current.error.status) ? copy.contractDenied : copy.partnerUnavailable}
    </p> : null}
    {resolving ? <p className="text-xs text-muted" role="status">{copy.partnerLoading}</p> : null}
  </div>;
}
