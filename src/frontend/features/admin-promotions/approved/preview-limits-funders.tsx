"use client";

/**
 * OWNER-LIMITS-FORM-FINAL — funder commitment caps (design preview only).
 * Rows are derived from the effective funding resolver: platform, the shared per-seller default, and
 * each named partner that actually funds an authored benefit. The seller default applies independently
 * to each affected seller; per-seller exceptions are edited inside the existing read-only roster
 * dialog, never a second picker or a hand-typed identity. Malformed cap text lives in the parent's
 * invalid state so it survives closing the dialog or switching tabs and blocks save/review/simulation
 * until the amount is corrected or the override is reset.
 */

import { useCallback, useMemo, useState } from "react";
import { AppGridSelectionDialog, Button, MoneyInput } from "../../../design-system";
import type { GridColumnDef, GridServerQuery } from "../../../design-system/data-grid/types";
import { useLocale, useRegistryLocale } from "../../../lib/i18n/locale-context.tsx";
import type { PromotionLimitsFormMessages } from "../../../lib/i18n/promotion-limits-form-messages.ts";
import type { PreviewCampaign } from "./preview-model-campaign.ts";
import type { PreviewEdition } from "./preview-model-final-preview.ts";
import type { ParticipationRosterQuery } from "./preview-funding-participation.tsx";
import { previewFunderRows } from "./preview-limits-funder-model.ts";
import { usePartnerDisplayNames } from "./preview-item-scope-resolution.ts";
import { usePromotionPartnerRuntime } from "./partner-runtime-context.tsx";
import {
  previewFunderLimitOf,
  previewRemoveFunderLimit,
  previewUpsertFunderLimit,
  type PreviewLimitsV2,
} from "./preview-limits-model.ts";

type SellerRow = { id: string; name: string };

const exceptionKey = (sellerId: string): string => `seller-exception:${sellerId}`;
const funderKey = (rowKey: string): string => `funder:${rowKey}`;

function SellerExceptionsDialog({
  rosterQuery, limits, decimals, currencyLabel, culture, direction, m, fmt, invalidCaps, onInvalidCapChange, onLimits, onClose,
}: {
  rosterQuery: ParticipationRosterQuery;
  limits: PreviewLimitsV2;
  decimals: number;
  currencyLabel: string;
  culture: string;
  direction: "rtl" | "ltr";
  m: PromotionLimitsFormMessages;
  fmt: Intl.NumberFormat;
  invalidCaps: Record<string, string>;
  onInvalidCapChange: (key: string, text: string | null) => void;
  onLimits: (limits: PreviewLimitsV2) => void;
  onClose: () => void;
}) {
  const locale = useLocale();
  const [editing, setEditing] = useState<string | null>(null);
  const queryAdapter = useCallback(async (query: GridServerQuery): Promise<{ rows: SellerRow[]; total: number }> => {
    const page = await rosterQuery({ search: (query.search ?? "").trim(), page: query.page, pageSize: query.pageSize });
    return { rows: page.rows.map((row) => ({ id: row.sellerId, name: row.displayName?.trim() || m.sellerNameUnavailable })), total: page.total };
  }, [rosterQuery, m.sellerNameUnavailable]);
  const columns = useMemo<GridColumnDef<SellerRow>[]>(() => {
    const actionCell = (row: SellerRow) => {
      const override = previewFunderLimitOf(limits, "seller", row.id);
      if (editing === row.id || override) {
        const key = exceptionKey(row.id);
        return (
          <div className="flex items-center gap-1">
            <MoneyInput value={override?.capMinor ?? null} culture={culture} decimalPlaces={decimals} testId={`limit-exception-${row.id}`}
              ariaLabel={m.funderCap} placeholder={m.noLimit} suffix={currencyLabel || undefined}
              invalidText={invalidCaps[key] ?? null} onInvalidTextChange={(text) => onInvalidCapChange(key, text)}
              onChange={(value, valid) => { if (valid) onLimits(previewUpsertFunderLimit(limits, "seller", row.id, value)); }} />
            <Button type="button" tone="ghost" className="px-2 text-[11px]" onClick={() => {
              setEditing(null);
              onInvalidCapChange(key, null);
              onLimits(previewRemoveFunderLimit(limits, "seller", row.id));
            }}>{m.funderResetDefault}</Button>
          </div>
        );
      }
      return <Button type="button" tone="secondary" className="min-h-8 px-2 text-[11px]" onClick={() => setEditing(row.id)}>{m.funderSetCap}</Button>;
    };
    return [
      { id: "name", header: m.seller, accessor: (row) => row.name, width: 320, minWidth: 160, sortable: false, filterable: false, hideable: false, resizable: false, reorderable: false },
      { id: "cap", header: m.funderCap, accessor: (row) => previewFunderLimitOf(limits, "seller", row.id)?.capMinor ?? "", cell: actionCell, width: 300, minWidth: 200, sortable: false, filterable: false, hideable: false, resizable: false, reorderable: false },
    ];
  }, [limits, editing, invalidCaps, onInvalidCapChange, culture, decimals, currencyLabel, m, onLimits]);
  return <AppGridSelectionDialog<SellerRow>
    open onClose={onClose} onConfirm={() => undefined}
    title={m.funderExceptions}
    columns={columns} queryAdapter={queryAdapter}
    locale={locale} direction={direction} culture={culture}
    gridId="promotion-limits-seller-exceptions" testId="limit-seller-exceptions"
    allLabel={m.seller} selectedLabel={m.seller} confirmLabel={m.close} cancelLabel={m.close} emptyLabel={m.funderNoException}
    pickerOptions={{ pageSize: 8, searchDebounceMs: 300 }}
    readOnly={{ closeLabel: m.close, countLabel: (total) => `${fmt.format(total)} ${m.seller}` }}
  />;
}

export function PreviewLimitsFunders({
  campaign, edition, culture, direction, limits, currencyLabel, decimals, eligibleCount, rosterQuery,
  invalidCaps = {}, onInvalidCapChange, onLimits, m, fmt,
}: {
  campaign: PreviewCampaign;
  edition: PreviewEdition;
  culture: string;
  direction: "rtl" | "ltr";
  limits: PreviewLimitsV2;
  currencyLabel: string;
  decimals: number;
  eligibleCount: number;
  rosterQuery?: ParticipationRosterQuery;
  invalidCaps?: Record<string, string>;
  onInvalidCapChange?: (key: string, text: string | null) => void;
  onLimits: (limits: PreviewLimitsV2) => void;
  m: PromotionLimitsFormMessages;
  fmt: Intl.NumberFormat;
}) {
  const [showExceptions, setShowExceptions] = useState(false);
  const registry = useRegistryLocale();
  const operationalPartners = usePromotionPartnerRuntime().kind === "operational";
  const { rows, derived } = previewFunderRows(campaign, edition, registry, operationalPartners);
  // Real registry code — name for identified partner funders; the pure row model only resolves the
  // design sample directory, so a real GUID arrives here with a null label and is resolved live.
  const partnerNames = usePartnerDisplayNames(rows.filter((row) => row.kind === "partner" && row.identityId).map((row) => row.identityId!), culture);
  const changeInvalid = useCallback((key: string, text: string | null) => onInvalidCapChange?.(key, text), [onInvalidCapChange]);
  if (derived.unreadable) {
    return <p className="py-2 text-xs text-danger" data-testid="promotion-preview-limits-funders-unreadable">{m.funderUnreadable}</p>;
  }
  const label = (kind: "platform" | "seller" | "partner", partnerLabel: string | null, identityId: string | null) =>
    kind === "platform" ? m.funderPlatform : kind === "seller" ? m.funderSellerDefault : (identityId ? partnerNames[identityId] : undefined) || partnerLabel || m.funderPartner;
  return (
    <div className="space-y-2">
      {rows.length === 0 ? (
        <p className="py-2 text-xs text-muted" data-testid="promotion-preview-limits-funders-empty">{m.funderNone}</p>
      ) : (
        <table className="w-full min-w-0 table-fixed border-collapse text-sm" data-testid="promotion-preview-limits-funders">
          <colgroup><col className="w-auto" /><col className="w-64" /></colgroup>
          <thead>
            <tr className="border-b border-border text-xs text-muted">
              <th className="py-1.5 text-start font-medium">{m.funderParty}</th>
              <th className="py-1.5 text-start font-medium">{m.funderCap}</th>
            </tr>
          </thead>
          <tbody>
            {rows.map((row) => {
              const key = funderKey(row.key);
              return (
                <tr key={row.key} className="border-b border-border/60 align-middle" data-testid={`promotion-preview-limits-funder-${row.key}`}>
                  <td className="py-2 pe-2 align-middle">
                    <span className="text-foreground">{label(row.kind, row.partnerLabel, row.identityId)}</span>
                    {row.kind === "seller" ? <p className="text-[11px] text-muted">{m.funderDefaultHint}</p> : null}
                    {row.kind === "seller" ? (
                      <Button type="button" tone="secondary" className="min-h-8 shrink-0 px-2 text-[11px]"
                        data-testid="promotion-preview-limits-seller-exceptions"
                        disabled={!rosterQuery} onClick={() => setShowExceptions(true)}>{m.funderExceptions}</Button>
                    ) : null}
                  </td>
                  <td className="py-2 align-middle">
                    <div className="flex items-center gap-2">
                      <MoneyInput value={row.capMinor} culture={culture} decimalPlaces={decimals} testId={`limit-funder-${row.key}`}
                        ariaLabel={`${label(row.kind, row.partnerLabel, row.identityId)} · ${m.funderCap}`} placeholder={m.noLimit} suffix={currencyLabel || undefined}
                        invalidText={invalidCaps[key] ?? null} onInvalidTextChange={(text) => changeInvalid(key, text)}
                        onChange={(value, valid) => { if (valid) onLimits(previewUpsertFunderLimit(limits, row.kind, row.identityId, value)); }} />

                    </div>
                  </td>
                </tr>
              );
            })}
          </tbody>
        </table>
      )}
      {rows.some((row) => row.kind === "seller") ? (
        <p className="text-[11px] text-muted" data-testid="promotion-preview-limits-funders-eligible">
          {fmt.format(eligibleCount)} · {m.seller}
          {!rosterQuery ? <span className="text-danger"> — {m.funderUnavailable}</span> : null}
        </p>
      ) : null}
      {showExceptions && rosterQuery ? (
        <SellerExceptionsDialog rosterQuery={rosterQuery} limits={limits} decimals={decimals} currencyLabel={currencyLabel}
          culture={culture} direction={direction} m={m} fmt={fmt} invalidCaps={invalidCaps} onInvalidCapChange={changeInvalid}
          onLimits={onLimits} onClose={() => setShowExceptions(false)} />
      ) : null}
    </div>
  );
}
