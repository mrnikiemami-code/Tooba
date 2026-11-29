import { currentActor, sellerHeaders } from "../seller-api";
import { createOfferDeletionClient } from "../../../lib/offer-workspace/offer-deletion-api";

export const sellerOfferDeletion = (sellerPartyId: string) =>
  createOfferDeletionClient("/v1/seller/offers", () => sellerHeaders(sellerPartyId, currentActor()));
