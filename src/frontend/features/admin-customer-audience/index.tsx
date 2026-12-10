"use client";

import { useEffect, useState } from "react";
import { createAdminAccessApi, createSellerAccessApi, hasGlobalOwnerCapability } from "../../app/access-control/access-control-api";
import { useRegistryLocale } from "../../lib/i18n/locale-context";
import type { AudienceOwner } from "./api/audience-api.ts";
import { CustomerAudienceReferences } from "./components/customer-audience-references.tsx";

export type { AudienceOwner } from "./api/audience-api.ts";

/**
 * CustomerAudience management screen for one owner scope. Capabilities here are UI affordance only;
 * every mutation re-checks the canonical server authorization on the owner route.
 */
export function CustomerAudienceScreen({ owner }: { owner: AudienceOwner }) {
  const registry = useRegistryLocale();
  const [capabilities, setCapabilities] = useState<Awaited<ReturnType<ReturnType<typeof createAdminAccessApi>["getMyCapabilities"]>> | null>(null);
  useEffect(() => {
    let current = true;
    setCapabilities(null);
    const request = (owner.kind === "seller" ? createSellerAccessApi() : createAdminAccessApi()).getMyCapabilities();
    void request.then(effective => {
      if (current) setCapabilities(effective);
    }).catch(() => { if (current) setCapabilities(null); });
    return () => { current = false; };
  }, [owner]);

  if (!registry.available) return null;
  // manage is granted only for the active administration surface; the seller panel gets it from its role scope.
  const view = hasGlobalOwnerCapability(capabilities, "customeraudience.view");
  const canManage = view && hasGlobalOwnerCapability(capabilities, "customeraudience.manage");
  const canReadMembers = view && hasGlobalOwnerCapability(capabilities, "order.view");
  const canAssign = canReadMembers && hasGlobalOwnerCapability(capabilities, "customeraudience.assign");
  return (
    <div className="min-w-0" dir={registry.locale.direction} data-testid="customer-audience-screen">
      <CustomerAudienceReferences key={owner.kind === "admin-seller" ? owner.sellerPartyId : owner.kind} owner={owner} canManage={canManage} canReadMembers={canReadMembers} canAssign={canAssign} />
    </div>
  );
}
