import { notFound } from "next/navigation";
import { CustomerAudienceScreen, type AudienceOwner } from "../../../features/admin-customer-audience";

/** Platform management and explicit admin-seller owner scope; the Host independently authorizes it. */
export default async function AdminCustomerAudiencePage({ searchParams }: { searchParams: Promise<{ sellerPartyId?: string }> }) {
  const { sellerPartyId } = await searchParams;
  if (sellerPartyId !== undefined && (!/^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(sellerPartyId) || sellerPartyId === "00000000-0000-0000-0000-000000000000")) notFound();
  const owner: AudienceOwner = sellerPartyId ? { kind: "admin-seller", sellerPartyId: sellerPartyId.toLowerCase() } : { kind: "platform" };
  return <CustomerAudienceScreen owner={owner} />;
}
