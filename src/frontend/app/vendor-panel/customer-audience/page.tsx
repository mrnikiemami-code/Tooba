import { CustomerAudienceScreen } from "../../../features/admin-customer-audience";

/** Authenticated seller context only; no admin actor or request-body owner. */
export default function SellerCustomerAudiencePage() {
  return <CustomerAudienceScreen owner={{ kind: "seller" }} />;
}
