"use client";

import { useEffect, useState } from "react";
import { capabilityPermissionIds, createAdminAccessApi, createSellerAccessApi, hasCapability } from "../../app/access-control/access-control-api";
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
  const [capabilities, setCapabilities] = useState<Set<string> | null>(null);
  useEffect(() => {
    let current = true;
    setCapabilities(null);
    const request = (owner.kind === "seller" ? createSellerAccessApi() : createAdminAccessApi()).getMyCapabilities();
    void request.then(effective => {
      if (current) setCapabilities(capabilityPermissionIds(effective));
    }).catch(() => { if (current) setCapabilities(null); });
    return () => { current = false; };
  }, [owner]);

  if (!registry.available) return null;
  // manage is granted only for the active administration surface; the seller panel gets it from its role scope.
  const canManage = capabilities !== null && hasCapability(capabilities, "customeraudience.manage");
  const canAssign = capabilities !== null && hasCapability(capabilities, "customeraudience.assign")
    && hasCapability(capabilities, "order.view");
  return (
    <div className="min-w-0" dir={registry.locale.direction} data-testid="customer-audience-screen">
      <CustomerAudienceReferences owner={owner} canManage={canManage} canAssign={canAssign} />
    </div>
  );
}
