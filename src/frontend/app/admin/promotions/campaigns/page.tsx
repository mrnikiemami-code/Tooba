"use client";

import { createHostSavedViewStore } from "../../saved-view-store";
import { OperationalPromotionWorkspace } from "../../../../features/admin-promotions";

const createSavedViewStore = () => createHostSavedViewStore("grid.admin.campaigns.workspace");

/** Operational S11 promotion workspace: approved design bound to real Host APIs. */
export default function AdminPromotionCampaignsPage() {
  return <OperationalPromotionWorkspace createSavedViewStore={createSavedViewStore} />;
}
