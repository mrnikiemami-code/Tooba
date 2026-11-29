import { adminRequestHeaders } from "../../../lib/admin/admin-result";
import { prepareAdminDevActor } from "../admin-api";
import { createOfferDeletionClient } from "../../../lib/offer-workspace/offer-deletion-api";

export const adminOfferDeletion = createOfferDeletionClient("/v1/admin/offers", () => ({
  ...adminRequestHeaders(),
  "Accept-Language": typeof document !== "undefined" ? document.documentElement.lang || "fa" : "fa",
}), prepareAdminDevActor);
