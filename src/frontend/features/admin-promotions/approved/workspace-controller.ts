/**
 * Injected operational transport contract for the approved campaign workspace.
 * The approved presentation stays transport-agnostic; the page supplies a controller
 * backed by authoritative server APIs.
 */
import type { PreviewCampaign } from "./preview-model-campaign.ts";

export type WorkspaceListStatus = "loading" | "ready" | "error";
export type WorkspaceOpenStatus = "idle" | "loading" | "ready" | "error";

export type WorkspaceOpenResult = {
  campaign: PreviewCampaign | null;
  issues: string[];
};

export interface PromotionWorkspaceController {
  readonly operational: true;
  listStatus: WorkspaceListStatus;
  listError: string | null;
  openStatus: WorkspaceOpenStatus;
  openError: string | null;
  saving: boolean;
  saveError: string | null;
  /** Increments whenever the list is reloaded from the server. */
  listVersion: number;
  campaigns: readonly PreviewCampaign[];
  reloadList(): void;
  openCampaign(campaignId: string): Promise<WorkspaceOpenResult>;
  createCampaign(name: string): Promise<WorkspaceOpenResult>;
  saveCampaign(campaign: PreviewCampaign, description: string | undefined): Promise<WorkspaceOpenResult>;
  clearSaveError(): void;
}
