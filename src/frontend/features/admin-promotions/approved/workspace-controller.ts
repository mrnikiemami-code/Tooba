import type { SimulatorCartInput, SimulatorScenarioInput, SimulatorResult } from "../api/campaign-simulator-api.ts";
import type { GridServerQuery } from "../../../design-system/data-grid/types.ts";
/**
 * Injected operational transport contract for the approved campaign workspace.
 * The approved presentation stays transport-agnostic; the page supplies a controller
 * backed by authoritative server APIs.
 */
import type { PreviewCampaign, PreviewCampaignListRow } from "./preview-model-campaign.ts";

export type WorkspaceListStatus = "loading" | "ready" | "error";
export type WorkspaceOpenStatus = "idle" | "loading" | "ready" | "error";

export type WorkspaceOpenResult = {
  campaign: PreviewCampaign | null;
  issues: string[];
  /** The owning server acknowledged a write, even when its independent reread fails. */
  writeCommitted?: true;
  /** Opaque controller-owned identity of the exact opened edit snapshot. */
  editToken?: string;
};

export interface PromotionWorkspaceController {
  readonly operational: true;
  listStatus: WorkspaceListStatus;
  listError: string | null;
  /** Non-blocking summary of rows that failed to load while others succeeded; never hides them silently. */
  listWarning: string | null;
  openStatus: WorkspaceOpenStatus;
  openError: string | null;
  saving: boolean;
  saveError: string | null;
  confirming: boolean;
  confirmError: string | null;
  /** Increments whenever the list is reloaded from the server. */
  listVersion: number;
  campaigns: readonly PreviewCampaignListRow[];
  /** Authoritative list page; no contract-detail reads. */
  readListPage?(page: number): Promise<{ rows: PreviewCampaignListRow[]; total: number }>;
  readListQuery?(query: GridServerQuery): Promise<{ rows: PreviewCampaignListRow[]; total: number }>;
  /** Creation requires a concrete authorized owner, chosen before a draft is persisted. */
  readonly canCreate?: boolean;
  reloadList(): void;
  openCampaign(campaignId: string): Promise<WorkspaceOpenResult>;
  createCampaign(name: string, ownerSellerId?: string | null): Promise<WorkspaceOpenResult>;
  saveCampaign(campaign: PreviewCampaign, description: string | undefined, editToken?: string | null): Promise<WorkspaceOpenResult>;
  /** Authorized draft → confirmed transition through the real campaign contract; publish/activation stay gated. */
  confirmCampaign(campaign: PreviewCampaign): Promise<WorkspaceOpenResult>;
  /** Exact persisted lifecycle capability; never infer from visual status. */
  canSimulateActualCampaign?(campaignId: string, editToken: string): boolean;
  /** Actual owned cart only; revision and owner come from the registered opened snapshot. */
  simulateCampaign?(campaignId: string, editToken: string, cart: SimulatorCartInput): Promise<SimulatorResult>;
  /** Independent hypothetical owner scenario; no live cart or checkout identity. */
  simulateHypothetical?(campaignId: string, editToken: string, scenario: SimulatorScenarioInput): Promise<SimulatorResult>;
  clearSaveError(): void;
}
