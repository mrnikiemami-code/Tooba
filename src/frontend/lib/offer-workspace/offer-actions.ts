import type { MutableRefObject } from "react";
import { offerIntentScope, ownerWriteIntent } from "./owner-write-intent.ts";
import { draftFromDetail, changedInventoryRows, detailVersionChanged, parseDecimal, priceRevisionFor, priceRowFor, quantityAligned, validateDraft, validatePrice, type OfferWorkspaceDraft } from "./model.ts";
import { offerErrorText, type OfferWorkspaceMessages } from "./messages.ts";
import { validateCreatePrices } from "./create-price-draft.ts";
import { allowsOfferReturnChoice } from "./return-policy-contract.ts";
import type {
  OfferCommercialPatch,
  OfferCurrencyOption,
  OfferFulfillmentResponsibility,
  OfferProductOption,
  OfferSellerOption,
  OfferTabId,
  OfferVariantOption,
  OfferWorkspaceAdapter,
  OfferWorkspaceDetail,
} from "./types.ts";

export interface OfferActionsContext {
  adapter: OfferWorkspaceAdapter;
  t: OfferWorkspaceMessages;
  isEdit: boolean;
  readOnly?: boolean;
  detail: OfferWorkspaceDetail | null;
  draft: OfferWorkspaceDraft;
  selectedSeller: OfferSellerOption | null;
  selectedProduct: OfferProductOption | null;
  selectedVariant: OfferVariantOption | null;
  selectedChannel: string;
  localInventory: import("./types.ts").OfferLocalInventoryDraft[];
  createReady: boolean;
  returnPolicy?: import("./types.ts").OfferReturnPolicyReference | null;
  canStageOfferedQuantity?: boolean;
  identityReady: boolean;
  activeConflict: { offerId: string } | null;
  saving: boolean;
  saveRef: MutableRefObject<boolean>;
  saveNeedsReload: boolean;
  saveReloading: boolean;
  priceChanged: boolean;
  currencies?: OfferCurrencyOption[];
  currencyReferenceUnavailable?: boolean;
  commercialChanged: boolean;
  stockChanged: boolean;
  offeredChanged: boolean;
  shippingChanged: boolean;
  responsibility: OfferFulfillmentResponsibility | null;
  shippingTypeId: string;
  shippingMode: import("./types.ts").OfferShippingSelectionMode;
  shippingMethodIds: string[];
  shippingReferenceBlocked?: boolean;
  setDraft: (updater: (current: OfferWorkspaceDraft) => OfferWorkspaceDraft) => void;
  setDetail: (detail: OfferWorkspaceDetail) => void;
  setSaving: (value: boolean) => void;
  setSaveError: (value: string | null) => void;
  setSaveNotice: (value: string | null) => void;
  setSaveNeedsReload: (value: boolean) => void;
  setSaveRetryable: (value: boolean) => void;
  setSaveReloading: (value: boolean) => void;
  setTabError: (value: { tab: OfferTabId; code: string } | null) => void;
  setActiveTab: (tab: OfferTabId) => void;
  setActiveConflict: (value: { offerId: string } | null) => void;
  setShippingSaving: (value: boolean) => void;
  setShippingError: (value: string | null) => void;
  setShippingNotice: (value: string | null) => void;
  setShowCreateErrors: (value: boolean) => void;
  showBlocking: (kind: "duplicate" | "reload" | "error" | "confirm", title: string, text: string, offerId?: string) => void;
  applyLoadedDetail: (detail: OfferWorkspaceDetail) => void;
  completeCreate: (offerId: string) => void;
}

export function createOfferActions(ctx: OfferActionsContext) {
  function applyServerDetail(next: OfferWorkspaceDetail) {
    ctx.setDetail(next);
  }

  function applySavedDetail(next: OfferWorkspaceDetail, domain: "commercial" | "price") {
    ctx.setDetail(next);
    ctx.setDraft((current) => {
      if (domain === "commercial") {
        return {
          ...current,
          sellerSku: next.sellerSku ?? "",
          status: next.status,
          returnPolicyChoice: next.returnPolicyChoice,
          customReturnWindowDays: next.customReturnWindowDays != null ? String(next.customReturnWindowDays) : "",
          minimumOrderQuantity: next.minimumOrderQuantity != null ? String(next.minimumOrderQuantity) : "",
          maximumOrderQuantity: next.maximumOrderQuantity != null ? String(next.maximumOrderQuantity) : "",
        };
      }
      const saved = priceRowFor(next, current.currency);
      return { ...current, amount: saved && saved.status !== "Retired" ? String(saved.amount) : "", currency: current.currency || next.currency };
    });
  }

  function applySavedInventory(next: OfferWorkspaceDetail, stockItemId: string) {
    ctx.setDetail(next);
    ctx.setDraft((current) => {
      const saved = next.inventoryLocations.find((row) => row.stockItemId === stockItemId);
      return { ...current, inventoryOnHand: { ...current.inventoryOnHand, [stockItemId]: saved ? String(saved.onHand) : current.inventoryOnHand[stockItemId] ?? "" } };
    });
  }

  function finishSaveFailure(tab: OfferTabId, result: { errorCode: string; denied?: boolean }, savedAny: boolean) {
    const transient = result.errorCode === "host-unreachable" || result.errorCode === "concurrency.conflict" || result.errorCode.includes("revision_conflict") || result.errorCode.includes("response_mismatch");
    ctx.setActiveTab(tab);
    ctx.setTabError({ tab, code: result.errorCode || "save" });
    ctx.setSaveNeedsReload(transient);
    ctx.setSaveRetryable(!transient);
    const text = transient ? ctx.t.saveUnknown : result.denied ? ctx.t.denied : offerErrorText(ctx.t, result.errorCode);
    ctx.showBlocking(transient ? "reload" : "error", savedAny ? ctx.t.partialTitle : ctx.t.saveErrorTitle, savedAny ? `${text} ${ctx.t.partialSaved}` : text);
    if (savedAny) {
      ctx.setSaveNotice(ctx.t.partialSaved);
      ctx.setSaveRetryable(!transient);
    }
  }

  async function reloadAfterUnknown() {
    if (ctx.readOnly) return;
    if (ctx.saveReloading) return;
    if (!ctx.isEdit) { await runCreate(); return; }
    if (!ctx.adapter.loadDetail || !ctx.detail) return;
    ctx.setSaveReloading(true);
    try {
      const result = await ctx.adapter.loadDetail();
      if (!result.ok) {
        ctx.showBlocking("reload", ctx.t.saveErrorTitle, ctx.t.saveUnknown);
        return;
      }
      // Only merge fields whose server value is unchanged or already matches our intent.
      const merged = reconcileDraft(ctx.detail, result.detail, ctx.draft);
      const shippingSignature = (detail: OfferWorkspaceDetail) => [
        detail.fulfillmentResponsibility,
        detail.fulfillmentShippingTypeId ?? "",
        detail.fulfillmentShippingMode ?? "Automatic",
        [...(detail.fulfillmentShippingMethodIds ?? [])].sort(),
      ];
      const oldShipping = shippingSignature(ctx.detail);
      const nextShipping = shippingSignature(result.detail);
      const wantedShipping = [ctx.responsibility, ctx.shippingTypeId, ctx.shippingMode, [...ctx.shippingMethodIds].sort()];
      const shippingSafe = JSON.stringify(oldShipping) === JSON.stringify(nextShipping) || JSON.stringify(nextShipping) === JSON.stringify(wantedShipping);
      if (!merged || !shippingSafe) {
        ctx.showBlocking("error", ctx.t.saveErrorTitle, ctx.t.concurrentChange);
        return;
      }
      applyServerDetail(result.detail);
      ctx.setDraft(() => merged);
      ctx.setSaveNeedsReload(false);
      ctx.setSaveRetryable(true);
      ctx.setSaveError(null);
      ctx.setSaveNotice(ctx.t.reloaded);
    } catch {
      ctx.showBlocking("reload", ctx.t.saveErrorTitle, ctx.t.saveUnknown);
    } finally {
      ctx.setSaveReloading(false);
    }
  }

  async function runSave() {
    if (ctx.readOnly) return;
    if (!ctx.detail || ctx.saving || ctx.saveRef.current) return;
    if ((ctx.shippingChanged && ctx.detail.capabilities?.canAssignFulfillment !== true) || (ctx.stockChanged && ctx.detail.capabilities?.canEditPhysicalInventory !== true) || (ctx.offeredChanged && (ctx.detail.capabilities?.canEditOfferedQuantity !== true || !ctx.adapter.saveOfferedQuantity))) {
      ctx.showBlocking("error", ctx.t.saveErrorTitle, ctx.t.denied); return;
    }
    if (ctx.commercialChanged && ctx.detail.status !== "Active" && ctx.draft.status === "Active" && !ctx.adapter.loadDetail) {
      ctx.showBlocking("error", ctx.t.saveErrorTitle, ctx.t.saveUnknown); return;
    }
    if (ctx.saveNeedsReload) {
      ctx.showBlocking("reload", ctx.t.saveErrorTitle, ctx.t.concurrentChange);
      return;
    }
    if (ctx.shippingChanged && ctx.shippingReferenceBlocked) { ctx.setActiveTab("shipping"); ctx.showBlocking("error", ctx.t.saveErrorTitle, ctx.t.shippingMethodsError); return; }
    if (ctx.priceChanged && ctx.currencyReferenceUnavailable) { ctx.setActiveTab("pricing"); ctx.setSaveError(ctx.t.pricingUnavailable); return; }
    const errors = validateDraft(ctx.detail, ctx.draft, ctx.currencies);
    if (errors.length > 0) {
      const first = errors[0]!;
      ctx.setTabError({ tab: first.tab, code: first.code });
      ctx.setActiveTab(first.tab);
      ctx.setSaveError(offerErrorText(ctx.t, first.code));
      ctx.setSaveRetryable(true);
      return;
    }
    if (ctx.priceChanged && ctx.draft.amount.trim().length === 0 && !priceRowFor(ctx.detail, ctx.draft.currency)) {
      ctx.setTabError({ tab: "pricing", code: "offer.price.required" });
      ctx.setActiveTab("pricing");
      ctx.setSaveError(ctx.t.priceRequired);
      ctx.setSaveRetryable(true);
      return;
    }
    if (!ctx.commercialChanged && !ctx.priceChanged && !ctx.stockChanged && !ctx.offeredChanged && !ctx.shippingChanged) {
      ctx.setSaveNotice(ctx.t.noChanges);
      ctx.setSaveError(null);
      ctx.setTabError(null);
      return;
    }

    ctx.saveRef.current = true;
    ctx.setSaving(true);
    ctx.setSaveError(null);
    ctx.setSaveNotice(null);
    ctx.setTabError(null);
    ctx.setShippingError(null);
    ctx.setSaveNeedsReload(false);
    ctx.setSaveRetryable(true);
    let savedAny = false;
    let current = ctx.detail;
    const activateLast = ctx.commercialChanged && current.status !== "Active" && ctx.draft.status === "Active";
    const expectedAmount = parseDecimal(ctx.draft.amount);
    const retirePrice = ctx.priceChanged && ctx.draft.amount.trim() === "";
    const priceMatches = (next: OfferWorkspaceDetail) => {
      const row = priceRowFor(next, ctx.draft.currency);
      return retirePrice ? row?.status === "Retired" && (next.currency !== ctx.draft.currency || next.amount == null) : row?.status !== "Retired" && (row?.amount ?? null) === expectedAmount;
    };
    const expectedInventory = new Map<string, number | null>();
    if (ctx.stockChanged) {
      for (const row of changedInventoryRows(ctx.detail, ctx.draft)) expectedInventory.set(row.stockItemId, parseDecimal(ctx.draft.inventoryOnHand[row.stockItemId]));
    }

    try {
      const scope = offerIntentScope(ctx.adapter.role, current.sellerPartyId, current.offerId, current.channel);
      if (ctx.adapter.loadDetail) {
        const latest = await ctx.adapter.loadDetail();
        if (!latest.ok) {
          ctx.showBlocking("reload", ctx.t.saveErrorTitle, ctx.t.saveUnknown);
          ctx.setSaveNeedsReload(true);
          ctx.setSaveRetryable(false);
          return;
        }
        if (detailVersionChanged(ctx.detail, latest.detail)) {
          ctx.showBlocking("reload", ctx.t.saveErrorTitle, ctx.t.concurrentChange);
          ctx.setSaveNeedsReload(true);
          ctx.setSaveRetryable(false);
          return;
        }
      }

      if (ctx.commercialChanged && !activateLast) {
        const revision = current.revisions?.offer ?? current.offerRevision;
        if (!revision) return finishSaveFailure("conditions", { errorCode: "concurrency.conflict" }, savedAny);
        const result = await ctx.adapter.saveCommercial(buildCommercialPatch(current, ctx.draft), revision);
        if (!result.ok) return finishSaveFailure("conditions", result, savedAny);
        current = result.detail;
        applySavedDetail(result.detail, "commercial");
        savedAny = true;
      }

      if (ctx.priceChanged) {
        if (expectedAmount == null && !retirePrice) {
          ctx.setActiveTab("pricing");
          ctx.setSaveError(ctx.t.validationAmount);
          ctx.setSaveRetryable(true);
          return;
        }
        const revision = priceRevisionFor(current, ctx.draft.currency);
        if (!revision) return finishSaveFailure("pricing", { errorCode: "concurrency.conflict" }, savedAny);
        const intent = ownerWriteIntent(scope + ":price", revision, [expectedAmount, ctx.draft.currency]);
        const result = await ctx.adapter.savePrice({ amount: expectedAmount ?? 0, retire: retirePrice, currency: ctx.draft.currency, operationId: intent.operationId }, revision);
        if (!result.ok) return finishSaveFailure("pricing", result, savedAny);
        if (!priceMatches(result.detail)) return finishSaveFailure("pricing", { errorCode: "offer.price.response_mismatch" }, savedAny);
        intent.clear(); current = result.detail;
        applySavedDetail(result.detail, "price");
        savedAny = true;
      }

      if (ctx.offeredChanged) {
        const quantity = parseDecimal(ctx.draft.offeredQuantity);
        if (quantity == null || quantity < 0 || !ctx.adapter.saveOfferedQuantity) {
          ctx.setActiveTab("inventory");
          ctx.setSaveError(ctx.t.validationQty);
          ctx.setSaveRetryable(true);
          return;
        }
        const revision = current.revisions?.offeredQuantity ?? current.allocationRevision;
        if (!revision) return finishSaveFailure("inventory", { errorCode: "concurrency.conflict" }, savedAny);
        const intent = ownerWriteIntent(scope + ":allocation", revision, quantity);
        const result = await ctx.adapter.saveOfferedQuantity(quantity, revision, intent.operationId);
        if (!result.ok) return finishSaveFailure("inventory", result, savedAny);
        if (result.detail.offeredQuantity !== quantity) return finishSaveFailure("inventory", { errorCode: "offer.allocation.response_mismatch" }, savedAny);
        intent.clear(); current = result.detail;
        ctx.setDetail(result.detail);
        ctx.setDraft((current) => ({ ...current, offeredQuantity: result.detail.offeredQuantity != null ? String(result.detail.offeredQuantity) : "" }));
        savedAny = true;
      }

      if (ctx.stockChanged) {
        const changedRows = changedInventoryRows(ctx.detail, ctx.draft);
        for (const row of changedRows) {
          const revision = current.inventoryLocations.find((item) => item.stockItemId === row.stockItemId)?.revision;
          if (!revision) return finishSaveFailure("inventory", { errorCode: "concurrency.conflict" }, savedAny);
          const onHand = parseDecimal(ctx.draft.inventoryOnHand[row.stockItemId])!;
          const reason = row.requiresAdjustmentReason === false ? "" : ctx.draft.inventoryReason.trim();
          const intent = ownerWriteIntent(scope + ":physical:" + row.stockItemId, revision, [onHand, reason]);
          const result = await ctx.adapter.saveInventory({ stockItemId: row.stockItemId, onHand, reason, operationId: intent.operationId }, revision);
          if (!result.ok) return finishSaveFailure("inventory", result, savedAny);
          if (result.detail.inventoryLocations.find((item) => item.stockItemId === row.stockItemId)?.onHand !== onHand) return finishSaveFailure("inventory", { errorCode: "offer.inventory.response_mismatch" }, savedAny);
          intent.clear(); current = result.detail;
          applySavedInventory(result.detail, row.stockItemId);
          savedAny = true;
        }
        ctx.setDraft((current) => ({ ...current, inventoryReason: "" }));
      }

      if (ctx.shippingChanged && ctx.adapter.saveFulfillment) {
        ctx.setShippingSaving(true);
        const revision = current.revisions?.offer ?? current.offerRevision;
        if (!revision) { ctx.setShippingSaving(false); return finishSaveFailure("shipping", { errorCode: "concurrency.conflict" }, savedAny); }
        const requestedMethodIds = [...ctx.shippingMethodIds].sort();
        const result = await ctx.adapter.saveFulfillment({
          responsibility: ctx.responsibility,
          shippingTypeId: ctx.shippingTypeId || null,
          mode: ctx.shippingMode,
          methodIds: requestedMethodIds,
        }, revision);
        ctx.setShippingSaving(false);
        if (!result.ok) return finishSaveFailure("shipping", result, savedAny);
        const verification = ctx.adapter.loadDetail ? await ctx.adapter.loadDetail() : null;
        if (!verification || !verification.ok
          || verification.detail.fulfillmentResponsibility !== ctx.responsibility
          || (verification.detail.fulfillmentShippingTypeId ?? null) !== (ctx.shippingTypeId || null)
          || (verification.detail.fulfillmentShippingMode ?? "Automatic") !== ctx.shippingMode
          || JSON.stringify([...(verification.detail.fulfillmentShippingMethodIds ?? [])].sort()) !== JSON.stringify(requestedMethodIds)) {
          ctx.setShippingError(ctx.t.perTabError);
          return finishSaveFailure("shipping", { errorCode: "seller.shipping.response_mismatch" }, savedAny);
        }
        current = verification.detail;
        ctx.setDetail(current);
        ctx.setShippingNotice(ctx.t.shippingSaved);
        savedAny = true;
      }

      if (ctx.adapter.loadDetail) {
        const verification = await ctx.adapter.loadDetail();
        if (!verification.ok) {
          ctx.showBlocking("reload", ctx.t.saveErrorTitle, ctx.t.saveUnknown);
          ctx.setSaveNeedsReload(true);
          ctx.setSaveRetryable(false);
          return;
        }
        const expectedMin = ctx.draft.minimumOrderQuantity.trim() ? parseDecimal(ctx.draft.minimumOrderQuantity) : null;
        const expectedMax = ctx.draft.maximumOrderQuantity.trim() ? parseDecimal(ctx.draft.maximumOrderQuantity) : null;
        const expectedDays = ctx.draft.returnPolicyChoice === "Custom" ? parseDecimal(ctx.draft.customReturnWindowDays) : null;
        const commercialMatches = (actual: OfferWorkspaceDetail) => (
          (actual.sellerSku ?? null) === (ctx.draft.sellerSku.trim() || null)
          && actual.status === ctx.draft.status
          && actual.returnPolicyChoice === ctx.draft.returnPolicyChoice
          && (actual.customReturnWindowDays ?? null) === expectedDays
          && (actual.minimumOrderQuantity ?? null) === expectedMin
          && (actual.maximumOrderQuantity ?? null) === expectedMax);
        const commercialMismatch = ctx.commercialChanged && !activateLast && (
          (verification.detail.sellerSku ?? null) !== (ctx.draft.sellerSku.trim() || null)
          || verification.detail.status !== ctx.draft.status
          || verification.detail.returnPolicyChoice !== ctx.draft.returnPolicyChoice
          || (verification.detail.customReturnWindowDays ?? null) !== expectedDays
          || (verification.detail.minimumOrderQuantity ?? null) !== expectedMin
          || (verification.detail.maximumOrderQuantity ?? null) !== expectedMax);
        const mismatch =
          verification.detail.offerId !== ctx.detail.offerId
          || verification.detail.sellerPartyId !== ctx.detail.sellerPartyId
          || verification.detail.catalogVariantId !== ctx.detail.catalogVariantId
          || verification.detail.channel !== ctx.detail.channel
          || commercialMismatch
          || (ctx.offeredChanged && verification.detail.offeredQuantity !== parseDecimal(ctx.draft.offeredQuantity))
          || (ctx.priceChanged && !priceMatches(verification.detail))
          || (ctx.shippingChanged && (
            verification.detail.fulfillmentResponsibility !== ctx.responsibility
            || (verification.detail.fulfillmentShippingTypeId ?? null) !== (ctx.shippingTypeId || null)
            || (verification.detail.fulfillmentShippingMode ?? "Automatic") !== ctx.shippingMode
            || JSON.stringify([...(verification.detail.fulfillmentShippingMethodIds ?? [])].sort()) !== JSON.stringify([...ctx.shippingMethodIds].sort())))
          || (ctx.stockChanged && ctx.detail.inventoryLocations.some((row) => {
            const expected = expectedInventory.get(row.stockItemId);
            if (expected == null) return false;
            const actual = verification.detail.inventoryLocations.find((item) => item.stockItemId === row.stockItemId);
            return !actual || actual.onHand !== expected;
          }));
        if (mismatch) {
          ctx.showBlocking("reload", ctx.t.saveErrorTitle, ctx.t.saveUnknown);
          ctx.setSaveNeedsReload(true);
          ctx.setSaveRetryable(false);
          return;
        }
        if (activateLast) {
          // Never activate using a fresh revision borrowed from another writer.
          const baseline = ctx.detail;
          const actual = verification.detail;
          if (detailVersionChanged(current, actual)
            || actual.status !== baseline.status || actual.sellerSku !== baseline.sellerSku
            || actual.returnPolicyChoice !== baseline.returnPolicyChoice
            || actual.customReturnWindowDays !== baseline.customReturnWindowDays
            || actual.minimumOrderQuantity !== baseline.minimumOrderQuantity
            || actual.maximumOrderQuantity !== baseline.maximumOrderQuantity
            || (!ctx.shippingChanged && (actual.revisions?.offer ?? actual.offerRevision) !== (baseline.revisions?.offer ?? baseline.offerRevision)))
            return finishSaveFailure("conditions", { errorCode: "concurrency.conflict" }, savedAny);
          const revision = verification.detail.revisions?.offer ?? verification.detail.offerRevision;
          if (!revision) return finishSaveFailure("conditions", { errorCode: "concurrency.conflict" }, savedAny);
          const result = await ctx.adapter.saveCommercial(buildCommercialPatch(verification.detail, ctx.draft), revision);
          if (!result.ok) return finishSaveFailure("conditions", result, savedAny);
          savedAny = true;
          const activated = await ctx.adapter.loadDetail();
          if (!activated.ok || !commercialMatches(activated.detail)
            || detailVersionChanged(result.detail, activated.detail))
            return finishSaveFailure("conditions", { errorCode: "offer.create.response_mismatch" }, savedAny);
          ctx.applyLoadedDetail(activated.detail);
        } else {
          ctx.applyLoadedDetail(verification.detail);
        }
      }

      if (ctx.shippingChanged) ctx.setShippingNotice(ctx.t.shippingSaved);
      ctx.setSaveNotice(ctx.t.saved);
      ctx.setSaveError(null);
      ctx.setTabError(null);
    } catch {
      ctx.showBlocking("reload", ctx.t.saveErrorTitle, ctx.t.saveUnknown);
      ctx.setSaveNeedsReload(true);
      ctx.setSaveRetryable(false);
    } finally {
      ctx.saveRef.current = false;
      ctx.setSaving(false);
      ctx.setShippingSaving(false);
    }
  }

  async function runCreate() {
    if (ctx.readOnly) return;
    if (ctx.saving || ctx.saveRef.current) return;
    if (ctx.activeConflict) {
      ctx.showBlocking("duplicate", ctx.t.duplicateActiveTitle, ctx.t.duplicateActive);
      return;
    }
    if (!ctx.createReady || (ctx.adapter.role === "admin" && !ctx.selectedSeller) || !ctx.selectedVariant) {
      ctx.setShowCreateErrors(true);
      ctx.setSaveRetryable(true);
      return;
    }
    if (ctx.adapter.role === "admin" && ctx.shippingReferenceBlocked) { ctx.setActiveTab("shipping"); ctx.showBlocking("error", ctx.t.saveErrorTitle, ctx.t.shippingMethodsError); return; }
    if (ctx.priceChanged && ctx.currencyReferenceUnavailable) { ctx.setActiveTab("pricing"); ctx.setSaveError(ctx.t.pricingUnavailable); return; }
    const parsedAmount = ctx.draft.amount.trim() ? parseDecimal(ctx.draft.amount) : null;
    const pendingPrices = validateCreatePrices(ctx.draft, ctx.currencies ?? []);
    if (pendingPrices.error) {
      const code = pendingPrices.error;
      ctx.setTabError({ tab: "pricing", code });
      ctx.setActiveTab("pricing"); ctx.setSaveError(offerErrorText(ctx.t, code)); return;
    }
    const parsedMin = ctx.draft.minimumOrderQuantity.trim() ? parseDecimal(ctx.draft.minimumOrderQuantity) : null;
    const parsedMax = ctx.draft.maximumOrderQuantity.trim() ? parseDecimal(ctx.draft.maximumOrderQuantity) : null;
    if ((ctx.draft.minimumOrderQuantity.trim() && parsedMin == null) || (ctx.draft.maximumOrderQuantity.trim() && parsedMax == null)) {
      ctx.setActiveTab("conditions"); ctx.setSaveError(ctx.t.validationQty); return;
    }
    const dp = ctx.selectedProduct?.quantityDecimalPlaces ?? 0;
    const step = ctx.selectedProduct?.quantityStep ?? null;
    if ((parsedMin != null && !quantityAligned(parsedMin, dp, step)) || (parsedMax != null && !quantityAligned(parsedMax, dp, step))) {
      ctx.setActiveTab("conditions"); ctx.setSaveError(ctx.t.validationStep); return;
    }
    const stagedOffered = ctx.draft.offeredQuantity.trim() ? parseDecimal(ctx.draft.offeredQuantity) : null;
    if (ctx.draft.offeredQuantity.trim() && (!ctx.canStageOfferedQuantity || stagedOffered == null || stagedOffered < 0 || (stagedOffered > 0 && !quantityAligned(stagedOffered, dp, step)))) {
      ctx.setActiveTab("inventory"); ctx.setSaveError(ctx.canStageOfferedQuantity ? ctx.t.validationStep : ctx.t.denied); return;
    }
    const inventoryInputs = ctx.localInventory.filter((row) => row.onHand.trim().length > 0).map((row) => ({ ...row, parsed: parseDecimal(row.onHand) }));
    if (inventoryInputs.some((row) => row.parsed == null || row.parsed < 0 || (row.parsed > 0 && !quantityAligned(row.parsed, dp, step)))) {
      ctx.setActiveTab("inventory"); ctx.setSaveError(ctx.t.validationStep); return;
    }
    if (parsedMin != null && parsedMax != null && parsedMin > parsedMax) {
      ctx.setActiveTab("conditions"); ctx.setSaveError(ctx.t.validationQtyOrder); return;
    }
    if (ctx.adapter.loadReturnPolicy && !ctx.returnPolicy) {
      ctx.setActiveTab("conditions"); ctx.setSaveError(ctx.t.dataUnavailable); return;
    }
    if (!allowsOfferReturnChoice(ctx.returnPolicy ?? null, ctx.draft.returnPolicyChoice, parseDecimal(ctx.draft.customReturnWindowDays))) {
      ctx.setActiveTab("conditions"); ctx.setSaveError(ctx.t.validationReturnWindow); return;
    }
    ctx.saveRef.current = true;
    ctx.setSaving(true);
    ctx.setSaveError(null);
    ctx.setSaveNotice(null);
    ctx.setSaveNeedsReload(false);
    ctx.setSaveRetryable(true);
    try {
      const createInput = {
        sellerPartyId: ctx.selectedSeller?.sellerPartyId ?? ctx.adapter.fixedSeller?.sellerPartyId,
        catalogVariantId: ctx.selectedVariant.catalogVariantId,
        sellerSku: ctx.draft.sellerSku.trim() || null,
        channel: ctx.selectedChannel,
        status: ctx.draft.status,
        offeredQuantity: stagedOffered,
        inventory: inventoryInputs.map((row) => ({ locationId: row.locationId, onHand: row.parsed!, reason: "" })),
        amount: parsedAmount,
        currency: ctx.draft.currency,
        prices: pendingPrices.prices,
        returnPolicyChoice: ctx.draft.returnPolicyChoice,
        customReturnWindowDays: ctx.draft.returnPolicyChoice === "Custom" ? parseDecimal(ctx.draft.customReturnWindowDays) : null,
        minimumOrderQuantity: parseDecimal(ctx.draft.minimumOrderQuantity),
        maximumOrderQuantity: parseDecimal(ctx.draft.maximumOrderQuantity),
        responsibility: ctx.adapter.role === "admin" ? ctx.responsibility : null,
        shippingTypeId: ctx.adapter.role === "admin" ? ctx.shippingTypeId || null : null,
        shippingMode: ctx.adapter.role === "admin" ? ctx.shippingMode : "Automatic" as const,
        shippingMethodIds: ctx.adapter.role === "admin" ? ctx.shippingMethodIds : [],
      };
      if (!ctx.adapter.createAndSaveDraft && createInput.status !== "Draft") {
        ctx.showBlocking("error", ctx.t.saveErrorTitle, ctx.t.saveUnknown);
        return;
      }
      const result = ctx.adapter.createAndSaveDraft
        ? await ctx.adapter.createAndSaveDraft(createInput)
        : await ctx.adapter.createDraft({ sellerPartyId: createInput.sellerPartyId, catalogVariantId: createInput.catalogVariantId, sellerSku: createInput.sellerSku, channel: createInput.channel });
      if (!result.ok) {
        if ("createdOfferId" in result && result.createdOfferId) {
          ctx.showBlocking("error", ctx.t.partialTitle, `${offerErrorText(ctx.t, result.errorCode ?? "save")} ${ctx.t.partialSaved}`, String(result.createdOfferId));
          return;
        }
        if (result.errorCode === "offer.listing.duplicate_active" && ctx.adapter.findActiveOffer) {
          const sellerId = ctx.adapter.role === "seller" ? ctx.adapter.fixedSeller?.sellerPartyId : ctx.selectedSeller?.sellerPartyId;
          const existing = sellerId ? await ctx.adapter.findActiveOffer(sellerId, ctx.selectedVariant.catalogVariantId, ctx.selectedChannel) : null;
          if (existing) ctx.setActiveConflict(existing);
          else ctx.showBlocking("error", ctx.t.duplicateActiveTitle, ctx.t.duplicateActive);
          ctx.setSaveRetryable(false);
          return;
        }
        if (result.errorCode === "host-unreachable") {
          ctx.showBlocking("reload", ctx.t.saveErrorTitle, ctx.t.createUnknown);
          ctx.setSaveRetryable(false);
          ctx.setSaveNeedsReload(true);
          return;
        }
        ctx.showBlocking("error", ctx.t.saveErrorTitle, result.denied ? ctx.t.denied : offerErrorText(ctx.t, result.errorCode));
        ctx.setSaveRetryable(!result.denied);
        return;
      }
      // The create-and-apply contract has verified the durable read-back. Clear only this local draft.
      ctx.completeCreate(result.offerId);
    } catch {
      ctx.showBlocking("reload", ctx.t.saveErrorTitle, ctx.t.createUnknown);
      ctx.setSaveRetryable(false);
      ctx.setSaveNeedsReload(true);
    } finally {
      ctx.saveRef.current = false;
      ctx.setSaving(false);
    }
  }

  async function runProvisionPosition(locationId: string) {
    if (ctx.readOnly) return;
    const previous = ctx.detail;
    if (!ctx.isEdit || !previous || !ctx.adapter.provisionPosition || !ctx.adapter.loadDetail || !locationId
        || ctx.saving || ctx.saveRef.current || ctx.saveNeedsReload || previous.status === "Archived"
        || previous.capabilities?.canEditPhysicalInventory !== true
        || previous.inventoryLocations.some(row => row.locationId === locationId)) return;
    ctx.saveRef.current = true;
    ctx.setSaving(true);
    ctx.setSaveNotice(null);
    ctx.setSaveError(null);
    ctx.setTabError(null);
    try {
      const latest = await ctx.adapter.loadDetail();
      if (!latest.ok || detailVersionChanged(previous, latest.detail))
        return finishSaveFailure("inventory", { errorCode: "concurrency.conflict" }, false);
      const position = await ctx.adapter.provisionPosition(locationId);
      const reread = await ctx.adapter.loadDetail();
      if (!position || !reread.ok)
        return finishSaveFailure("inventory", { errorCode: "offer.inventory.response_mismatch" }, false);
      const next = reread.detail;
      const row = next.inventoryLocations.find(item => item.locationId === locationId && item.stockItemId === position.stockItemId);
      if (!row || !row.revision || row.onHand !== 0 || row.reserved !== 0
          || detailVersionChanged(previous, { ...next, inventoryLocations: next.inventoryLocations.filter(item => item.stockItemId !== row.stockItemId) }))
        return finishSaveFailure("inventory", { errorCode: "offer.inventory.response_mismatch" }, false);
      ctx.setDetail(next);
      ctx.setDraft(current => ({ ...current, inventoryOnHand: { ...current.inventoryOnHand, [row.stockItemId]: String(row.onHand) } }));
      ctx.setSaveNotice(ctx.t.saved);
    } catch {
      finishSaveFailure("inventory", { errorCode: "host-unreachable" }, false);
    } finally {
      ctx.saveRef.current = false;
      ctx.setSaving(false);
    }
  }

  return { runSave, runCreate, reloadAfterUnknown, runProvisionPosition };
}

function buildCommercialPatch(detail: OfferWorkspaceDetail, draft: OfferWorkspaceDraft): OfferCommercialPatch {
  return {
    sellerSku: draft.sellerSku.trim() || null,
    status: draft.status,
    returnPolicyChoice: draft.returnPolicyChoice,
    customReturnWindowDays: draft.returnPolicyChoice === "Custom" ? parseDecimal(draft.customReturnWindowDays) : null,
    minimumOrderQuantity: parseDecimal(draft.minimumOrderQuantity),
    maximumOrderQuantity: parseDecimal(draft.maximumOrderQuantity),
    clearOrderQuantityLimits: draft.minimumOrderQuantity.trim() === "" && draft.maximumOrderQuantity.trim() === "",
  };
}

/** Three-way merge for unknown outcomes. A conflicting owner edit is never retried automatically. */
export function reconcileDraft(previous: OfferWorkspaceDetail, latest: OfferWorkspaceDetail, desired: OfferWorkspaceDraft): OfferWorkspaceDraft | null {
  if (previous.offerId !== latest.offerId || previous.sellerPartyId !== latest.sellerPartyId || previous.catalogVariantId !== latest.catalogVariantId || previous.channel !== latest.channel) return null;
  const before = draftFromDetail(previous);
  const after = draftFromDetail(latest);
  const keys = ["sellerSku", "offeredQuantity", "returnPolicyChoice", "customReturnWindowDays", "minimumOrderQuantity", "maximumOrderQuantity", "status"] as const;
  const merged = { ...after, inventoryOnHand: { ...after.inventoryOnHand } };
  for (const key of keys) {
    if (desired[key] === before[key]) continue;
    if (after[key] !== before[key] && after[key] !== desired[key]) return null;
    merged[key] = desired[key];
  }
  // Currency and amount are a single intent; never merge a foreign-currency draft
  // against the store-primary amount or overwrite a changed currency revision.
  const previousPrice = priceRowFor(previous, desired.currency);
  const latestPrice = priceRowFor(latest, desired.currency);
  const wantedAmount = parseDecimal(desired.amount);
  const priceChanged = desired.amount.trim() !== "" ? previousPrice?.status === "Retired" || wantedAmount !== (previousPrice?.amount ?? null) || wantedAmount == null : previousPrice != null && previousPrice.status !== "Retired";
  if (priceChanged) {
    if ((previousPrice?.revision ?? null) !== (latestPrice?.revision ?? null)
        && (desired.amount.trim() === "" ? latestPrice?.status !== "Retired" : wantedAmount == null || latestPrice?.status === "Retired" || latestPrice?.amount !== wantedAmount)) return null;
    merged.currency = desired.currency;
    merged.amount = desired.amount;
  } else if (desired.currency) {
    merged.currency = desired.currency;
    merged.amount = latestPrice && latestPrice.status !== "Retired" ? String(latestPrice.amount) : "";
  }
  for (const [id, value] of Object.entries(desired.inventoryOnHand)) {
    if (value === before.inventoryOnHand[id]) continue;
    if (!(id in after.inventoryOnHand) || (after.inventoryOnHand[id] !== before.inventoryOnHand[id] && after.inventoryOnHand[id] !== value)) return null;
    merged.inventoryOnHand[id] = value;
  }
  merged.inventoryReason = desired.inventoryReason;
  return merged;
}
