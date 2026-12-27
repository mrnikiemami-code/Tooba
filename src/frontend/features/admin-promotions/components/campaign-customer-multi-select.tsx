"use client";

import { useMemo, useRef } from "react";
import { AppMultiSelect, type AppGridServerSelectionCommit } from "../../../design-system";
import type { GridColumnDef } from "../../../design-system/data-grid/types.ts";
import { customerDisplayName } from "../../../lib/i18n/messages.ts";
import { useRegistryLocale } from "../../../lib/i18n/locale-context";
import { promotionCustomerMessagesFor, customerTargetText } from "../../../lib/i18n/promotion-customer-messages.ts";
import {
  CampaignCustomerApiError, campaignCustomerPath, createCampaignCustomerSelectionApi,
  type CampaignCustomerScope, type CampaignCustomerRow, type CampaignCustomerCommitted,
} from "../api/campaign-customer-selection-api.ts";
import { createCampaignCustomerSelectionAdapter, type CampaignCustomerSelectionCommit } from "../api/campaign-customer-selection-adapter.ts";

export type CampaignCustomerMultiSelectProps = {
  scope: CampaignCustomerScope;
  /** Stable authenticated panel/owner identity; changing it discards the mounted session instance. */
  authorityKey: string;
  /** Current acknowledged committed inspection, including the campaign and set revisions. */
  committed: CampaignCustomerCommitted;
  /** Existing authenticated transport, including current panel headers and credentials. */
  request: (path: string, init: RequestInit) => Promise<Response>;
  onChange: (receipt: CampaignCustomerSelectionCommit) => void;
  disabled?: boolean;
  testId?: string;
};

/** S07 reusable feature integration for an already saved direct-customer criterion.
 * S08 owns tree creation, criterion and campaign orchestration; this is not a second picker. */
export function CampaignCustomerMultiSelect(props: CampaignCustomerMultiSelectProps) {
  const key = JSON.stringify([props.authorityKey, campaignCustomerPath(props.scope), props.scope.side, props.scope.criterionId]);
  return <ScopedCampaignCustomerMultiSelect key={key} {...props} />;
}

function ScopedCampaignCustomerMultiSelect({ scope, committed, request, onChange, disabled, testId = "campaign-customer-select" }: CampaignCustomerMultiSelectProps) {
  const registry = useRegistryLocale();
  const { culture, direction, calendar } = registry.locale;
  const copy = useMemo(() => promotionCustomerMessagesFor(culture), [culture]);
  const latest = useRef({ committed, request, onChange });
  latest.current = { committed, request, onChange };
  const binding = useMemo(() => {
    const api = createCampaignCustomerSelectionApi(scope, (path, init) => latest.current.request(path, init));
    return createCampaignCustomerSelectionAdapter(api, () => ({
      campaignRevision: latest.current.committed.campaignRevision,
      setRevision: latest.current.committed.setRevision,
    }));
  }, []); // Outer keyed component enforces immutable criterion and authority scope.

  const format = useMemo(() => new Intl.NumberFormat(culture), [culture]);
  const date = useMemo(() => new Intl.DateTimeFormat(culture, {
    calendar: calendar === "jalali" ? "persian" : "gregory", dateStyle: "medium",
  }), [culture, calendar]);
  const columns = useMemo<GridColumnDef<CampaignCustomerRow>[]>(() => [
    { id: "name", header: copy.customer, accessor: row => row.displayName ?? "", cell: row => customerDisplayName(row.displayName, culture), width: 220, minWidth: 150, filterKind: "text", sortable: true, sticky: "start" },
    { id: "contact", header: copy.contact, accessor: row => row.contactMobile ?? "", width: 160, minWidth: 120, filterKind: "text" },
    { id: "orders", header: copy.orders, accessor: row => row.orderCount, cell: row => format.format(row.orderCount), width: 120, minWidth: 95, filterKind: "number", sortable: true },
    { id: "activity", header: copy.lastActivity, accessor: row => row.lastOrderAt ?? "", cell: row => row.lastOrderAt ? date.format(new Date(row.lastOrderAt)) : "—", width: 140, minWidth: 110, filterKind: "date", sortable: true },
    { id: "status", header: copy.status, accessor: row => row.status, cell: row => row.status === "Active" ? copy.active : row.status, width: 110, minWidth: 90, filterKind: "status", enumOptions: [{ value: "Active", label: copy.active }] },
  ], [copy, format, date, culture]);
  const labels = useMemo(() => ({
    selectAllMatchingLabel: copy.selectAllResultsMatchingFilters,
    resultCountLabel: (count: number) => customerTargetText(copy.valueCustomersMatchTheFilters, format.format(count)),
    description: () => "",
    confirmationTitle: copy.confirmSelectionOfAllMatching,
    confirmationDescription: (count: number) => customerTargetText(copy.allValueResultsMatchingThe, format.format(count)),
    confirmLabel: copy.selectAllMatchingResults,
    cancelLabel: copy.goBack,
    processingLabel: copy.preparingSelection,
    completedLabel: (count: number) => customerTargetText(copy.selectionCount, format.format(count)),
    clearLabel: copy.clearAllSelections,
    errorLabel: copy.selectionOperationFailed,
    sessionErrorLabel: copy.selectionSessionFailed,
    retryLabel: copy.selectionRetry,
    resolveError: (error: unknown) => {
      if (!(error instanceof CampaignCustomerApiError)) return copy.selectionOperationFailed;
      if (error.status === 401 || error.status === 403 || error.status === 404) return copy.selectionDenied;
      if (error.status === 409) return copy.selectionConflict;
      if (error.status === 0 || error.status >= 500) return copy.selectionUnavailable;
      return copy.selectionOperationFailed;
    },
  }), [copy, format]);

  const value = committed.selectionSetId ? { selectionId: committed.selectionSetId, selectedCount: committed.memberCount } : null;
  const acknowledge = (receipt: AppGridServerSelectionCommit) => {
    const result = receipt as CampaignCustomerSelectionCommit;
    if (!Number.isSafeInteger(result.campaignRevision) || !Number.isSafeInteger(result.setRevision)) {
      throw new Error("missing-campaign-customer-commit-revision");
    }
    latest.current.onChange(result);
  };

  return <AppMultiSelect<CampaignCustomerRow>
    mode="server" value={value} onChange={acknowledge}
    label={copy.directCustomerSelection} placeholder={copy.manageCustomers}
    disabled={disabled || committed.criterionId !== scope.criterionId || committed.side !== scope.side
      || (committed.memberCount > 0 && !committed.selectionSetId)}
    testId={testId}
    selectedCountLabel={count => customerTargetText(copy.selectionCount, format.format(count))}
    dialog={{
      columns, queryAdapter: binding.queryAdapter,
      direction, culture,
      gridId: "promotion.customer-selection." + scope.side,
      testId: testId + "-dialog", allLabel: copy.allCustomers, selectedLabel: copy.selectedCustomers,
      confirmLabel: copy.confirmSelection, cancelLabel: copy.cancel, emptyLabel: copy.noCustomersSelectedYet,
      rowNoun: { fa: copy.customerRowNoun, en: copy.customerRowNoun },
      serverSelection: { adapter: binding.adapter, labels },
    }}
  />;
}
