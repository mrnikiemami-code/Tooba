import { ADMIN_ACTOR_STORAGE_KEY, ADMIN_DEV_ACTOR_HEADER, adminRequestHeaders } from "../../../lib/admin/admin-result";
import { prepareAdminDevActor } from "../admin-api";
import { createOfferDeletionClient } from "../../../lib/offer-workspace/offer-deletion-api";

export const adminOfferDeletion = createOfferDeletionClient("/v1/admin/offers", () => ({
  ...adminRequestHeaders(),
  [ADMIN_DEV_ACTOR_HEADER]: typeof window === "undefined" ? "" : window.localStorage.getItem(ADMIN_ACTOR_STORAGE_KEY) ?? "",
}), prepareAdminDevActor);
