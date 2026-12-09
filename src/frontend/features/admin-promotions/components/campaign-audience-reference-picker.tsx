"use client";

import { useCallback, useEffect, useMemo, useState } from "react";
import { AppGridSelectionDialog, AppMultiSelect, Button } from "../../../design-system";
import type { GridColumnDef, GridServerQuery } from "../../../design-system/data-grid/types.ts";
import { promotionReferenceMessagesFor } from "../../../lib/i18n/messages.ts";
import { useRegistryLocale } from "../../../lib/i18n/locale-context.tsx";
import { promotionCustomerMessagesFor } from "../../../lib/i18n/promotion-customer-messages.ts";
import { createCampaignAudienceReferenceApi, type CampaignAudienceKind, type CampaignAudienceReference } from "../api/campaign-audience-reference-api.ts";
import type { CampaignCustomerTreeScope } from "../api/campaign-customer-selection-api.ts";
import type { CampaignCustomerTreeNode } from "../api/campaign-customer-tree-api.ts";

type Request = (path: string, init: RequestInit) => Promise<Response>;
const EMPTY: CampaignCustomerTreeNode[] = [];

export function useCampaignAudienceLabels(scope: CampaignCustomerTreeScope, request: Request, nodes: readonly CampaignCustomerTreeNode[] = EMPTY, languageId?: string) {
  const key = JSON.stringify(nodes.filter(n => n.kind === "membership_level" || n.kind === "customer_group")
    .map(n => [n.kind, n.id]).sort((a, b) => a[1].localeCompare(b[1])));
  const [state, setState] = useState<{ key: string; values: ReadonlyMap<string, CampaignAudienceReference> }>({ key: "", values: new Map() });
  useEffect(() => {
    let current = true;
    const entries = JSON.parse(key) as [CampaignAudienceKind, string][];
    if (!entries.length) return;
    const api = createCampaignAudienceReferenceApi(scope, request, languageId);
    void (async () => {
      const values = new Map<string, CampaignAudienceReference>();
      for (const kind of ["membership_level", "customer_group"] as const) {
        const ids = entries.filter(entry => entry[0] === kind).map(entry => entry[1]);
        for (let i = 0; i < ids.length; i += 200) {
          try { for (const row of await api.resolve(kind, ids.slice(i, i + 200))) values.set(row.id, row); }
          catch { /* Unknown/denied references are visibly unavailable; never fabricate a label. */ }
        }
      }
      if (current) setState({ key, values });
    })();
    return () => { current = false; };
  }, [key, scope, request, languageId]);
  return state.key === key ? state.values : new Map<string, CampaignAudienceReference>();
}

export function CampaignAudienceReferencePicker({ scope, request, kind, existingIds, maximum, disabled, onConfirm, onClose }: {
  scope: CampaignCustomerTreeScope; request: Request; kind: CampaignAudienceKind; existingIds: ReadonlySet<string>;
  maximum: number; disabled: boolean; onConfirm: (ids: readonly string[]) => void; onClose: () => void;
}) {
  const { locale } = useRegistryLocale();
  const m = promotionReferenceMessagesFor(locale.culture);
  const copy = promotionCustomerMessagesFor(locale.culture);
  const label = kind === "membership_level" ? copy.membershipLevel : copy.customerGroups;
  const api = useMemo(() => createCampaignAudienceReferenceApi(scope, request, locale.languageId), [scope, request, locale.languageId]);
  const [first, setFirst] = useState<{ rows: CampaignAudienceReference[]; total: number } | null>(null);
  const [failed, setFailed] = useState(false);
  const [attempt, setAttempt] = useState(0);
  const [selected, setSelected] = useState<string[]>([]);
  useEffect(() => {
    let current = true;
    setFirst(null); setFailed(false); setSelected([]);
    void api.page(kind, 1).then(result => { if (current) setFirst(result); }).catch(() => { if (current) setFailed(true); });
    return () => { current = false; };
  }, [api, kind, attempt]);
  const queryAdapter = useCallback((q: GridServerQuery) => {
    if (q.pageSize !== 20 || Object.keys(q.filters ?? {}).length || q.advancedFilter?.conditions.length) throw new Error(m.refInvalidPage);
    return api.page(kind, q.page, q.search ?? "");
  }, [api, kind, m.refInvalidPage]);
  const columns = useMemo<GridColumnDef<CampaignAudienceReference>[]>(() => [{
    id: "label", header: m.refColumn, accessor: row => row.label, width: 440, minWidth: 160,
    sortable: false, filterable: false, hideable: false, resizable: false, reorderable: false,
  }], [m.refColumn]);
  const allowed = (ids: readonly string[]) => ids.length > 0 && ids.length <= maximum
    && new Set(ids).size === ids.length && ids.every(id => !existingIds.has(id));
  const confirm = (ids: readonly string[]) => { if (!disabled && allowed(ids)) onConfirm(ids); };
  if (failed) return <div role="alert" className="space-y-2"><p>{m.refLoadFailed}</p><Button type="button" onClick={() => setAttempt(n => n + 1)}>{copy.selectionRetry}</Button>
    <Button type="button" tone="ghost" onClick={onClose}>{m.refCancel}</Button></div>;
  if (!first) return <p role="status">{copy.preparingSelection}</p>;
  if (first.total <= 20) return <div className="min-w-0 space-y-2">
    <AppMultiSelect options={first.rows.map(row => ({ value: row.id, label: row.label, searchText: row.code, disabled: existingIds.has(row.id) }))}
      value={selected} onChange={ids => setSelected(ids)} label={label} searchLabel={copy.searchValues} emptyLabel={m.refEmpty}
      disabled={disabled} selectedCountLabel={n => n.toLocaleString(locale.culture) + m.refSelectedSuffix}
      filterLabels={{ all: m.refAll, selected: m.refSelected }}
      bulkLabels={{ selectAll: m.refSelectAll, deselectAll: m.refDeselectAll, selectVisible: m.refSelectVisible, deselectVisible: m.refDeselectVisible }}
      testId="s08-audience-small" />
    <Button type="button" disabled={disabled || !allowed(selected)} onClick={() => confirm(selected)} data-testid="s08-audience-confirm">{m.refConfirm}</Button>
    <Button type="button" tone="ghost" onClick={onClose}>{m.refCancel}</Button>
  </div>;
  return <AppGridSelectionDialog open={!disabled} onClose={onClose} onConfirm={rows => confirm(rows.map(row => row.id))}
    title={label} description={m.refDescription} columns={columns} queryAdapter={queryAdapter}
    locale={locale.language === "fa" ? "fa" : "en"} direction={locale.direction} culture={locale.culture}
    gridId={"promotion.customer-audience." + kind} testId="s08-audience-grid"
    allLabel={m.refAll} selectedLabel={m.refSelected} confirmLabel={m.refConfirm} cancelLabel={m.refCancel}
    emptyLabel={m.refEmpty} clearLabel={m.refClear} rowNoun={{ fa: m.refRowNoun, en: m.refRowNoun }}
    pickerOptions={{ pageSize: 20, single: maximum === 1, searchDebounceMs: 300 }}
    validateSelection={rows => allowed(rows.map(row => row.id)) ? null : m.refFix}
    boundedMatching={maximum > 1 ? {
      maximum, label: copy.selectAllResultsMatchingFilters, limitLabel: m.refRefineSearch, errorLabel: m.refLoadFailed,
      read: async (query, total) => {
        const collected: CampaignAudienceReference[] = [];
        for (let page = 1; page <= Math.ceil(total / 20); page++) {
          const result = await queryAdapter({ ...query, page, pageSize: 20 });
          if (result.total !== total) throw new Error("reference-count-changed");
          collected.push(...result.rows);
        }
        if (collected.length !== total || new Set(collected.map(row => row.id)).size !== total) throw new Error("reference-count-changed");
        return collected.filter(row => !existingIds.has(row.id));
      },
    } : undefined} />;
}
