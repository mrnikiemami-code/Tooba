import { canSimulateActualCampaign, simulateCampaignCart, simulateCampaignScenario, type SimulatorCartInput, type SimulatorScenarioInput, type SimulatorResult } from "../api/campaign-simulator-api.ts";
import { giftReferenceKey, readGiftReplacementNames, type GiftReferenceIdentity } from "../api/gift-replacement-reference-labels.ts";
import { PROMOTION_REFERENCE_PAGE_SIZE } from "../api/condition-reference-api.ts";
import { adminCommercialCampaignOwner } from "../api/commercial-campaign-api.ts";
import type { PromotionWorkspaceController, WorkspaceListStatus, WorkspaceOpenResult, WorkspaceOpenStatus } from "../approved/workspace-controller.ts";
import type { PreviewCampaign, PreviewCampaignListRow } from "../approved/preview-model-campaign.ts";
import { isGuid } from "./preview-ids.ts";
import {
  confirmOperationalCampaign,
  createOperationalCampaign,
  issuesOf,
  listOperationalCampaigns,
  loadOperationalCampaign,
  saveOperationalCampaign,
  type OpenedWorkspace,
  type OperationalRuntime,
} from "./operational-controller.ts";

const newUuid = (): string => globalThis.crypto.randomUUID();

type RegisteredEdit = { opened: OpenedWorkspace; runtime: OperationalRuntime; campaignId: string };

export function createPromotionWorkspaceController(
  runtime: OperationalRuntime, notify?: () => void,
): PromotionWorkspaceController {
  const state = {
    listStatus: "loading" as WorkspaceListStatus,
    listError: null as string | null,
    listWarning: null as string | null,
    openStatus: "idle" as WorkspaceOpenStatus,
    openError: null as string | null,
    saving: false,
    saveError: null as string | null,
    confirming: false,
    confirmError: null as string | null,
    listVersion: 0,
    campaigns: [] as PreviewCampaignListRow[],
    totalCount: 0,
  };
  const sellerScoped = runtime.owner.kind === "platform" && runtime.listScope === "seller-owned";
  let listToken = 0;
  const openedEdits = new Map<string, RegisteredEdit>();
  const campaignRuntimes = new Map<string, OperationalRuntime>();
  const ownerByCampaignId = new Map<string, string>();

  function sellerRuntime(campaignId: string): OperationalRuntime | null {
    if (!sellerScoped || !isGuid(campaignId)) return null;
    const owner = campaignRuntimes.get(campaignId.toLowerCase())?.owner
      ?? (() => {
        const seller = ownerByCampaignId.get(campaignId.toLowerCase());
        return seller && isGuid(seller) ? adminCommercialCampaignOwner(seller) : null;
      })();
    if (!owner || owner.kind !== "admin-seller") return null;
    return { ...runtime, owner, edition: "marketplace-seller", listScope: "platform", lane: "admin" };
  }

  function runtimeForCampaign(campaignId: string): OperationalRuntime | null {
    if (isGuid(campaignId)) {
      const registered = campaignRuntimes.get(campaignId.toLowerCase());
      if (registered) return registered;
    }
    return sellerScoped ? sellerRuntime(campaignId) : runtime;
  }

  function rememberRows(rows: readonly PreviewCampaignListRow[]) {
    if (!sellerScoped) return;
    for (const row of rows) {
      const id = row.id.toLowerCase();
      ownerByCampaignId.delete(id);
      if (isGuid(row.ownerSellerId)) ownerByCampaignId.set(id, row.ownerSellerId.toLowerCase());
    }
  }

  function register(result: WorkspaceOpenResult & { opened?: OpenedWorkspace }, effective: OperationalRuntime,
    campaignId?: string): WorkspaceOpenResult {
    const { opened, ...publicResult } = result;
    const id = campaignId ?? result.campaign?.id;
    if (result.campaign && id) campaignRuntimes.set(id.toLowerCase(), effective);
    if (!opened || !result.campaign || result.issues.length) return publicResult;
    const editToken = newUuid();
    openedEdits.set(editToken, { opened, runtime: effective, campaignId: result.campaign.id.toLowerCase() });
    if (openedEdits.size > 8) openedEdits.delete(openedEdits.keys().next().value!);
    return { ...publicResult, editToken };
  }

  async function refreshList(): Promise<void> {
    const token = ++listToken;
    state.listStatus = "loading";
    state.listError = null;
    state.listWarning = null;
    notify?.();
    try {
      const result = await listOperationalCampaigns(runtime);
      if (token !== listToken) return;
      rememberRows(result.campaigns);
      state.campaigns = result.campaigns;
      state.totalCount = result.totalCount;
      state.listStatus = "ready";
      // Partial load failures must stay visible instead of silently omitting rows from the list.
      state.listWarning = result.issues.length > 0 ? [...new Set(result.issues)].join(" • ") : null;
    } catch (error) {
      if (token !== listToken) return;
      state.listStatus = "error";
      state.listError = issuesOf(error).join(" • ");
    }
    state.listVersion += 1;
    notify?.();
  }

  // Resolve display labels only for references returned by the authorized simulation,
  // using the existing bounded exact-revision reference reader. Labels cannot alter results.
  async function nameSimulatorReferences(result: SimulatorResult, effective: OperationalRuntime): Promise<SimulatorResult> {
    const rows: GiftReferenceIdentity[] = [
      ...(result.economics?.lines ?? []).map(l => ({ rowKind: l.bundleId ? "bundle" : "offer",
        referenceOfferId: l.referenceOfferId ?? "", bundleId: l.bundleId, bundleRevision: l.bundleRevision })),
      ...(result.economics?.gifts ?? []).map(g => ({ rowKind: g.bundleId ? "bundle" : "offer",
        referenceOfferId: g.referenceOfferId, bundleId: g.bundleId ?? null, bundleRevision: g.bundleRevision ?? null })),
      ...(result.giftChoices ?? []).flatMap(c => c.options.map(o => ({ rowKind: o.rowKind,
        referenceOfferId: o.offerId ?? "", bundleId: o.bundleId ?? null, bundleRevision: o.bundleRevision ?? null }))),
    ];
    const keys = [...new Set(rows.map(giftReferenceKey).filter(Boolean))];
    const referenceNames: Record<string, string> = {};
    const window = 4 * PROMOTION_REFERENCE_PAGE_SIZE;
    for (let i = 0; i < keys.length; i += window)
      Object.assign(referenceNames, await readGiftReplacementNames(keys.slice(i, i + window), effective.request, "admin"));
    return { ...result, referenceNames };
  }

  return {
    operational: true,
    canCreate: true,
    get listStatus() { return state.listStatus; },
    get listError() { return state.listError; },
    get listWarning() { return state.listWarning; },
    get openStatus() { return state.openStatus; },
    get openError() { return state.openError; },
    get saving() { return state.saving; },
    get saveError() { return state.saveError; },
    get confirming() { return state.confirming; },
    get confirmError() { return state.confirmError; },
    get listVersion() { return state.listVersion; },
    get campaigns() { return state.campaigns; },
    reloadList() { void refreshList(); },
    async readListQuery(query) {
      const result = await listOperationalCampaigns(runtime, query.page, query);
      rememberRows(result.campaigns);
      return { rows: result.campaigns, total: result.totalCount };
    },
    async readListPage(page) {
      if (page === 1 && state.listStatus === "ready")
        return { rows: [...state.campaigns], total: state.totalCount };
      const result = await listOperationalCampaigns(runtime, page);
      rememberRows(result.campaigns);
      return { rows: result.campaigns, total: result.totalCount };
    },
    async openCampaign(campaignId: string): Promise<WorkspaceOpenResult> {
      state.openStatus = "loading";
      state.openError = null;
      notify?.();
      const effective = runtimeForCampaign(campaignId);
      if (!effective) {
        const result = { campaign: null, issues: ["campaign.owner-required"] };
        state.openStatus = "error";
        state.openError = result.issues.join(" • ");
        notify?.();
        return result;
      }
      const result = register(await loadOperationalCampaign(effective, campaignId), effective, campaignId);
      state.openStatus = result.campaign ? "ready" : "error";
      state.openError = result.campaign ? null : result.issues.join(" • ");
      notify?.();
      return result;
    },
    async createCampaign(name: string, ownerSellerId?: string | null): Promise<WorkspaceOpenResult> {
      state.openStatus = "loading";
      state.openError = null;
      notify?.();
      const marketplaceAdmin = runtime.owner.kind === "platform" && runtime.edition === "marketplace-platform";
      const effective: OperationalRuntime | null = ownerSellerId != null
        ? marketplaceAdmin && isGuid(ownerSellerId) ? { ...runtime, owner: adminCommercialCampaignOwner(ownerSellerId), edition: "marketplace-seller", listScope: "platform" } : null
        : sellerScoped && ownerSellerId === undefined ? null : { ...runtime, listScope: "platform" };
      const result = effective
        ? register(await createOperationalCampaign(effective, name), effective)
        : { campaign: null, issues: ["campaign.owner-required"] };
      state.openStatus = result.campaign ? "ready" : "error";
      state.openError = result.campaign ? null : result.issues.join(" • ");
      notify?.();
      if (result.campaign || result.writeCommitted) await refreshList();
      return result;
    },
    async saveCampaign(campaign: PreviewCampaign, description: string | undefined, editToken?: string | null): Promise<WorkspaceOpenResult> {
      state.saving = true;
      state.saveError = null;
      notify?.();
      const edit = editToken ? openedEdits.get(editToken) : undefined;
      const effective = edit?.runtime ?? runtimeForCampaign(campaign.id);
      try {
        const result = effective
          ? register(await saveOperationalCampaign(effective, campaign, description, edit?.opened), effective, campaign.id)
          : { campaign: null, issues: ["campaign.owner-required"] };
        if (editToken && result.writeCommitted) openedEdits.delete(editToken);
        state.saveError = result.campaign ? null : result.issues.join(" • ");
        if (result.campaign || result.writeCommitted) await refreshList();
        return result;
      } finally { state.saving = false; notify?.(); }
    },
    async confirmCampaign(campaign: PreviewCampaign): Promise<WorkspaceOpenResult> {
      state.confirming = true;
      state.confirmError = null;
      notify?.();
      const effective = runtimeForCampaign(campaign.id);
      try {
        const result = effective
          ? register(await confirmOperationalCampaign(effective, campaign), effective, campaign.id)
          : { campaign: null, issues: ["campaign.owner-required"] };
        state.confirmError = result.campaign ? null : result.issues.join(" • ");
        if (result.campaign || result.writeCommitted) await refreshList();
        return result;
      } finally { state.confirming = false; notify?.(); }
    },
    ...(runtime.owner.kind === "seller" ? {} : {
      canSimulateActualCampaign(campaignId: string, editToken: string) {
        const edit = openedEdits.get(editToken);
        return !!edit && edit.campaignId === campaignId.toLowerCase() && edit.runtime.owner.kind !== "seller"
          && canSimulateActualCampaign(edit.opened.contract);
      },
      async simulateCampaign(campaignId: string, editToken: string, cart: SimulatorCartInput) {
        const edit = openedEdits.get(editToken);
        if (!edit || edit.campaignId !== campaignId.toLowerCase() || edit.runtime.owner.kind === "seller")
          throw new RangeError("contract.stale");
        return nameSimulatorReferences(await simulateCampaignCart(edit.runtime.owner, edit.runtime.request, edit.opened.contract, cart), edit.runtime);
      },
      async simulateHypothetical(campaignId: string, editToken: string, scenario: SimulatorScenarioInput) {
        const edit = openedEdits.get(editToken);
        if (!edit || edit.campaignId !== campaignId.toLowerCase() || edit.runtime.owner.kind === "seller")
          throw new RangeError("contract.stale");
        return nameSimulatorReferences(await simulateCampaignScenario(edit.runtime.owner, edit.runtime.request, edit.opened.contract, scenario), edit.runtime);
      },
    }),
    clearSaveError() {
      state.saveError = null;
      notify?.();
    },
  };
}
