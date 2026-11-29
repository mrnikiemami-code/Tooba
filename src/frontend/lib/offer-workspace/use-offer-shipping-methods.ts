import { useEffect, useState } from "react";
import type { OfferFulfillmentResponsibility, OfferShippingMethodOption, OfferShippingMethodOptionsPage, OfferShippingMethodPageRequest } from "./types.ts";

export interface OfferShippingMethodsLoader {
  loadShippingMethodOptions?: (input: {
    offerId?: string;
    sellerPartyId?: string | null;
    responsibility: OfferFulfillmentResponsibility | null;
    shippingTypeId: string | null;
  } & OfferShippingMethodPageRequest) => Promise<OfferShippingMethodOptionsPage | null>;
}

export function useOfferShippingMethods(args: {
  adapter: OfferShippingMethodsLoader & { role: "admin" | "seller"; offerId?: string };
  isEdit: boolean;
  sellerPartyId: string | null;
  responsibility: OfferFulfillmentResponsibility | null;
  shippingTypeId: string;
  selectedIds: string[];
  errorMessage: string;
}) {
  const { adapter, isEdit, sellerPartyId, responsibility, shippingTypeId, errorMessage } = args;
  const scope = JSON.stringify([isEdit, adapter.offerId, sellerPartyId, responsibility, shippingTypeId]);
  const selectedKey = JSON.stringify([...args.selectedIds].sort());
  const enabled = (adapter.role === "admin" || (isEdit && !!adapter.loadShippingMethodOptions)) && !!responsibility && !!shippingTypeId;
  const [request, setRequest] = useState({ scope: "", search: "", page: 1, attempt: 0 });
  const search = request.scope === scope ? request.search : "";
  const page = request.scope === scope ? request.page : 1;
  const attempt = request.scope === scope ? request.attempt : 0;
  const [result, setResult] = useState<{
    scope: string; adapter: typeof adapter; search: string; page: number; attempt: number;
    options: OfferShippingMethodOption[]; hasMore: boolean; error: string | null; typeLabel?: string;
  } | null>(null);
  const [selected, setSelected] = useState<{
    scope: string; adapter: typeof adapter; key: string; attempt: number;
    options: OfferShippingMethodOption[]; error: string | null;
  } | null>(null);
  useEffect(() => {
    if (!enabled) return;
    let active = true;
    const loader = adapter.loadShippingMethodOptions;
    const finish = (rows: OfferShippingMethodOption[], hasMore: boolean, error: string | null, typeLabel?: string) => {
      if (!active) return;
      setResult(previous => ({
        scope, adapter, search, page, attempt, hasMore, error, typeLabel,
        options: !error && page > 1 && previous?.scope === scope && previous.adapter === adapter && previous.search === search && previous.attempt === attempt && previous.page === page - 1
          ? [...new Map([...previous.options, ...rows].map(row => [row.methodId, row])).values()] : rows,
      }));
    };
    if (!loader) { finish([], false, errorMessage); return; }
    const timer = setTimeout(() => {
      void loader({ offerId: isEdit ? adapter.offerId : undefined, sellerPartyId, responsibility, shippingTypeId, search, page, pageSize: 100 })
        .then(response => {
          if (!response || response.responsibility !== responsibility || response.shippingTypeId !== shippingTypeId
              || (response.page !== undefined && response.page !== page)) finish([], false, errorMessage);
          else finish(response.methods, response.page !== undefined && page * (response.pageSize ?? 100) < (response.totalCount ?? 0), null, response.shippingTypeLabel);
        }).catch(() => finish([], false, errorMessage));
    }, search ? 180 : 0);
    return () => { active = false; clearTimeout(timer); };
  }, [adapter, enabled, scope, isEdit, sellerPartyId, responsibility, shippingTypeId, search, page, attempt, errorMessage]);
  useEffect(() => {
    if (!enabled) return;
    let active = true;
    const ids = JSON.parse(selectedKey) as string[];
    const finish = (options: OfferShippingMethodOption[], error: string | null) => {
      if (active) setSelected({ scope, adapter, key: selectedKey, attempt, options, error });
    };
    if (!ids.length) { finish([], null); return; }
    const loader = adapter.loadShippingMethodOptions;
    if (!loader) { finish([], errorMessage); return; }
    void (async () => {
      const rows: OfferShippingMethodOption[] = [];
      for (let offset = 0; offset < ids.length; offset += 100) {
        const includeIds = ids.slice(offset, offset + 100);
        const response = await loader({ offerId: isEdit ? adapter.offerId : undefined, sellerPartyId, responsibility, shippingTypeId, page: 1, pageSize: 100, includeIds });
        if (!active) return;
        if (!response || response.responsibility !== responsibility || response.shippingTypeId !== shippingTypeId) {
          finish([], errorMessage); return;
        }
        rows.push(...(response.selectedMethods ?? response.methods).filter(row => includeIds.includes(row.methodId)));
      }
      finish(rows, null);
    })().catch(() => finish([], errorMessage));
    return () => { active = false; };
  }, [adapter, enabled, scope, isEdit, sellerPartyId, responsibility, shippingTypeId, selectedKey, attempt, errorMessage]);

  const sameSearch = result?.scope === scope && result.adapter === adapter && result.search === search && result.attempt === attempt;
  const current = sameSearch && result.page === page ? result : null;
  const checked = selected?.scope === scope && selected.adapter === adapter && selected.key === selectedKey && selected.attempt === attempt ? selected : null;
  const pickerOptions = enabled && sameSearch ? result.options : [];
  const selectedOptions = enabled ? checked?.options ?? [] : [];
  return {
    options: [...new Map([...pickerOptions, ...selectedOptions].map(row => [row.methodId, row])).values()],
    pickerOptions, selectedOptions, shippingTypeLabel: current?.typeLabel,
    loading: enabled && !current,
    selectionLoading: enabled && args.selectedIds.length > 0 && !checked,
    error: enabled ? current?.error ?? checked?.error ?? null : null,
    selectionError: enabled ? checked?.error ?? null : null,
    hasMore: enabled && !!current?.hasMore,
    search: (value: string) => setRequest({ scope, search: value.slice(0, 200), page: 1, attempt }),
    loadMore: () => { if (current?.hasMore) setRequest({ scope, search, page: page + 1, attempt }); },
    retry: () => setRequest({ scope, search, page: 1, attempt: attempt + 1 }),
  };
}
