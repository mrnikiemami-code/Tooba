"use client";

import { useState } from "react";
import { Trash2, Warehouse } from "lucide-react";
import { IconButton, SearchableSelect } from "../../design-system";
import { QuantityInput } from "./quantity-input";
import type { OfferWorkspaceMessages } from "./messages";
import type { OfferInventoryLocationOption, OfferLocalInventoryDraft, OfferWorkspaceDetail } from "./types";
import { parseDecimal } from "./model";
import type { OfferFormatters } from "./i18n";
import styles from "./offer-workspace.module.css";
import { DirtyDot, SectionTitle } from "./tab-shared";

export interface InventoryTabProps {
  t: OfferWorkspaceMessages;
  format: OfferFormatters;
  detail: OfferWorkspaceDetail;
  onHand: Record<string, string>;
  reason: string;
  dirty: boolean;
  offeredQuantity?: string;
  canStageOfferedQuantity?: boolean;
  onOfferedQuantityChange?: (value: string) => void;
  onOnHandChange: (stockItemId: string, value: string) => void;
  onReasonChange: (value: string) => void;
  mode: "create" | "edit";
  onProvision?: (locationId: string) => Promise<void>;
  provisionDisabled?: boolean;
  localLocations?: OfferInventoryLocationOption[];
  localInventory?: OfferLocalInventoryDraft[];
  onLocalInventoryChange?: (locationId: string, patch: { onHand?: string }) => void;
  onLocalInventoryAdd?: (locationId: string) => void;
  onLocalInventoryRemove?: (locationId: string) => void;
}

export function InventoryTab(props: InventoryTabProps) {
  const { t, format, detail } = props;
  const totalOnHand = detail.onHand;
  const totalReserved = detail.reserved;
  const totalAvailable = detail.availableUnits;
  const noPositions = detail.inventoryLocations.length === 0;
  const preCreate = props.mode === "create" && noPositions;
  const selectedLocations = (props.localLocations ?? []).filter(location => props.localInventory?.some(row => row.locationId === location.locationId));

  if (preCreate) {
    return (
      <div className={styles.stack} data-testid="offer-tab-inventory">
        <section className={styles.card} style={{ overflow: "visible" }}>
          <header className={styles.cardHd}>
            <SectionTitle title={t.inventoryTitle} />
          </header>
          <div className={styles.cardBd}>
            {props.canStageOfferedQuantity || props.offeredQuantity?.trim() ? (
              <label className={styles.field} style={{ maxWidth: 420, marginBottom: 14 }}>
                <span className={styles.fieldLabel}>{t.inventoryOfferedQuantity}</span>
                <QuantityInput value={props.offeredQuantity ?? ""} onChange={value => props.onOfferedQuantityChange?.(value)} scale={detail.unitQuantityDecimalPlaces} format={format} testId="offer-offered-quantity-input" />
                <span className={styles.fieldHint}>{props.canStageOfferedQuantity ? t.inventoryOfferedHint : t.denied}</span>
              </label>
            ) : null}
            {selectedLocations.length > 0 ? <div className={styles.tableWrap}>
              <table className={styles.table}>
                <thead>
                  <tr>
                    <th>{t.inventoryLocation}</th>
                    <th>{t.inventoryOnHand}</th>
                    <th>{t.inventoryReserved}</th>
                    <th>{t.inventoryAvailable}</th>
                    <th className={styles.tableAction}><span className="sr-only">{t.inventoryRemoveLocation}</span></th>
                  </tr>
                </thead>
                <tbody>
                  {selectedLocations.map((location) => {
                    const draft = props.localInventory?.find((row) => row.locationId === location.locationId);
                    return (
                      <tr key={location.locationId} data-testid="offer-inventory-row" data-location-id={location.locationId}>
                        <td data-label={t.inventoryLocation}>
                          <span style={{ display: "block", fontWeight: 600 }}>{location.name || location.code}</span>
                          <span className={`${styles.resultMeta} hidden md:block`} dir="ltr">{location.code}</span>
                        </td>
                        <td data-label={t.inventoryOnHand}>
                          <QuantityInput compact value={draft?.onHand ?? ""} onChange={value => props.onLocalInventoryChange?.(location.locationId, { onHand: value })} scale={detail.unitQuantityDecimalPlaces} format={format} label={`${t.inventoryOnHand} ${location.name || location.code}`} testId="offer-inventory-input" />
                        </td>
                        <td data-label={t.inventoryReserved} className={styles.numCell}>—</td>
                        <td data-label={t.inventoryAvailable} className={styles.numCell}>—</td>
                        <td className={styles.tableAction}><IconButton className="bg-transparent text-danger" label={`${t.inventoryRemoveLocation} ${location.name || location.code}`} onClick={() => props.onLocalInventoryRemove?.(location.locationId)} data-testid="offer-inventory-remove-draft"><Trash2 size={16} aria-hidden /></IconButton></td>
                      </tr>
                    );
                  })}
                </tbody>
              </table>
            </div> : <div className={styles.empty} data-testid="offer-inventory-empty"><span className={styles.emptyIc}><Warehouse size={16} aria-hidden /></span><span className={styles.emptyT}>{t.inventoryEmpty}</span></div>}
            <AddInventoryPosition t={t} locations={(props.localLocations ?? []).filter(location => !selectedLocations.some(row => row.locationId === location.locationId))} onProvision={async locationId => { props.onLocalInventoryAdd?.(locationId); }} disabled={Boolean(props.provisionDisabled)} empty={selectedLocations.length === 0} />
          </div>
        </section>
      </div>
    );
  }
  return (
    <div className={styles.stack} data-testid="offer-tab-inventory">
      <section className={styles.card} style={{ overflow: "visible" }}>
        <header className={styles.cardHd}>
          <SectionTitle title={t.inventoryTitle} />
        </header>
        <div className={styles.cardBd}>
          <div className={styles.tiles} data-testid="offer-inventory-summary">
            <Tile label={t.inventoryPhysical} value={format.number(totalOnHand)} testId="offer-inventory-total-onhand" />
            <Tile label={t.inventoryReserved} value={format.number(totalReserved)} testId="offer-inventory-total-reserved" />
            <Tile label={t.inventoryAvailable} value={format.number(totalAvailable)} testId="offer-inventory-total-available" />
          </div>

          {detail.capabilities?.canEditOfferedQuantity ? (
            <label className={styles.field} style={{ marginTop: 14, maxWidth: 420 }}>
              <span className={styles.fieldLabel}>{t.inventoryOfferedQuantity}</span>
              <QuantityInput value={props.offeredQuantity ?? ""} onChange={value => props.onOfferedQuantityChange?.(value)} scale={detail.unitQuantityDecimalPlaces} format={format} testId="offer-offered-quantity-input" />
              <span className={styles.fieldHint}>{t.inventoryOfferedHint}</span>
            </label>
          ) : null}
          <div style={{ marginTop: 14 }}>
            {noPositions ? (
              <div className={styles.empty} data-testid="offer-inventory-empty">
                <span className={styles.emptyIc}><Warehouse size={16} aria-hidden /></span>
                <span className={styles.emptyT}>{t.inventoryEmpty}</span>
              </div>
            ) : (
              <div className={styles.tableWrap}>
                <table className={styles.table}>
                  <thead>
                    <tr>
                      <th>{t.inventoryLocation}</th>
                      <th>{t.inventoryOnHand}</th>
                      <th>{t.inventoryReserved}</th>
                      <th>{t.inventoryAvailable}</th>
                    </tr>
                  </thead>
                  <tbody>
                    {detail.inventoryLocations.map((row) => {
                      const value = parseDecimal(props.onHand[row.stockItemId]);
                      const invalid = value != null && (value < 0 || value < row.reserved);
                      return (
                        <tr key={row.stockItemId} data-testid="offer-inventory-row" data-stock-item-id={row.stockItemId}>
                          <td data-label={t.inventoryLocation}>
                            <span style={{ display: "block", fontWeight: 600 }}>{row.locationName || row.locationCode}</span>
                            <span className={`${styles.resultMeta} hidden md:block`} dir="ltr">{row.locationCode}</span>
                          </td>
                          <td data-label={t.inventoryOnHand}>
                            <QuantityInput compact value={props.onHand[row.stockItemId] ?? ""} onChange={value => props.onOnHandChange(row.stockItemId, value)} scale={detail.unitQuantityDecimalPlaces} format={format} disabled={detail.capabilities?.canEditPhysicalInventory !== true} invalid={invalid} label={`${t.inventoryOnHand} ${row.locationName || row.locationCode}`} testId="offer-inventory-input" />
                          </td>
                          <td data-label={t.inventoryReserved} className={styles.numCell} data-testid="offer-inventory-reserved">
                            {format.number(row.reserved)}
                          </td>
                          <td data-label={t.inventoryAvailable} className={styles.numCell} data-testid="offer-inventory-available">
                            {format.number(row.available)}
                          </td>
                        </tr>
                      );
                    })}
                  </tbody>
                </table>
              </div>
            )}
          </div>

          {props.mode === "edit" && props.onProvision && detail.capabilities?.canEditPhysicalInventory === true && detail.status !== "Archived" ? (
            <AddInventoryPosition t={t} locations={(props.localLocations ?? []).filter(location => !detail.inventoryLocations.some(row => row.locationId === location.locationId))} onProvision={props.onProvision} disabled={Boolean(props.provisionDisabled)} empty={noPositions} />
          ) : null}
          {detail.capabilities?.canEditPhysicalInventory === true && detail.inventoryLocations.some(row => row.requiresAdjustmentReason !== false && parseDecimal(props.onHand[row.stockItemId]) !== row.onHand) ? <label className={styles.field} style={{ marginTop: 14, maxWidth: 420 }}>
            <span className={styles.fieldLabel}>
              {t.inventoryReason}
              <DirtyDot show={props.dirty} label={t.dirtyTab} />
            </span>
            <input
              className={styles.ctl}
              value={props.reason}
              onChange={(event) => props.onReasonChange(event.target.value)}
              data-testid="offer-inventory-reason"
            />
            <span className={styles.fieldHint}>{t.inventoryReasonHint}</span>
          </label> : null}

        </div>
      </section>
    </div>
  );
}

function AddInventoryPosition({ t, locations, onProvision, disabled, empty }: {
  t: OfferWorkspaceMessages;
  locations: OfferInventoryLocationOption[];
  onProvision: (locationId: string) => Promise<void>;
  disabled: boolean;
  empty: boolean;
}) {
  const [selected, setSelected] = useState("");
  const valid = locations.some(location => location.locationId === selected);
  if (!locations.length) return empty ? <p className={styles.resultMeta}>{t.inventoryNoEligible}</p> : null;
  return (
    <div className={styles.row} style={{ marginTop: 14, alignItems: "end" }}>
      <div className={styles.field} style={{ flex: "1 1 220px", maxWidth: 420 }}>
        <span className={styles.fieldLabel}>{t.inventoryLocation}</span>
        <SearchableSelect
          label={t.inventoryLocation} placeholder={t.select} searchLabel={t.search} emptyLabel={t.noResults}
          options={locations.map(location => ({ value: location.locationId, label: location.name && location.code ? location.name + " — " + location.code : location.name || location.code }))}
          value={valid ? selected : ""} onChange={setSelected} disabled={disabled} testId="offer-inventory-location-select"
        />
      </div>
      <button type="button" className={`${styles.btn} ${styles.btnPrimary}`} disabled={disabled || !valid} onClick={() => void onProvision(selected).then(() => { setSelected(""); })} data-testid="offer-inventory-add-position">{t.inventoryAddLocation}</button>
    </div>
  );
}

function Tile({ label, value, testId }: { label: string; value: string; testId: string }) {
  return (
    <div className={styles.tile}>
      <div className={styles.tileK}>{label}</div>
      <div className={styles.tileV} data-testid={testId}>{value}</div>
    </div>
  );
}
