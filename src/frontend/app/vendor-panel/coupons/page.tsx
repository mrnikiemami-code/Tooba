import { CouponsList } from "./coupons-list";
import { SellerCommercialCampaignReview } from "./commercial-campaign-review";

/** Existing coupons remain unchanged; explicit S08 review uses the authenticated seller context. */
export default async function VendorCouponsPage({ searchParams }: { searchParams: Promise<{ s08Workspace?: string }> }) {
  const { s08Workspace } = await searchParams;
  return s08Workspace === "1" ? <SellerCommercialCampaignReview /> : <CouponsList />;
}
