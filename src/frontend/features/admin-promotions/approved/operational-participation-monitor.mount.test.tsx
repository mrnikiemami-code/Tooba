import "../../order-carrier-execution/install-jsdom-globals.ts";
import assert from "node:assert/strict";
import { createElement } from "react";
import test from "node:test";
import { click, mount, q, waitFor } from "../../order-carrier-execution/test-dom-harness.ts";
import { useRegistryLocale } from "../../../lib/i18n/locale-context.tsx";
import { promotionPreviewMessagesFor } from "../../../lib/i18n/promotion-preview-messages.ts";
import type { CampaignParticipationRequest } from "../api/campaign-participation-api.ts";
import { OperationalParticipationMonitor } from "./operational-participation-monitor.tsx";
import { PromotionPartnerRuntimeContext } from "./partner-runtime-context.tsx";

const campaignId = "aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa";
const sellerPartyId = "bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbbb";
const revision = 7;
const json = (data: unknown) => new Response(JSON.stringify(data), { status: 200 });
const campaign = { id: campaignId, version: revision };

function Workspace({ request }: { request: CampaignParticipationRequest }) {
  const registry = useRegistryLocale();
  const messages = promotionPreviewMessagesFor(registry.locale.culture);
  return createElement(PromotionPartnerRuntimeContext.Provider, { value: { kind: "operational", request, lane: "admin" } },
    createElement(OperationalParticipationMonitor, {
      campaign, messages, registry, fmt: new Intl.NumberFormat(registry.locale.culture),
    }));
}

test("F05: the approved seller dialog excludes only after confirmation and rereads the current revision", async () => {
  let excluded = false;
  let summaries = 0;
  let pages = 0;
  let writes = 0;
  const request: CampaignParticipationRequest = async (path, init) => {
    const url = new URL(path, "https://test.invalid");
    assert.ok(url.pathname.includes(campaignId));
    if (init.method === "POST") {
      assert.ok(url.pathname.endsWith("/participation/exclude"));
      assert.deepEqual(JSON.parse(String(init.body)), { campaignRevision: revision, sellerPartyId });
      writes++;
      excluded = true;
      return json({ campaignId, campaignRevision: revision, sellerPartyId, status: "excluded" });
    }
    if (url.pathname.endsWith("/participation/recipients")) {
      pages++;
      assert.equal(url.searchParams.get("revision"), String(revision));
      assert.equal(url.searchParams.get("page"), "1");
      return json({ campaignId, confirmedRevision: revision, page: 1, pageSize: 20, totalCount: 1,
        rows: [{ sellerPartyId, displayName: "Seller A", roles: ["selling"],
          status: excluded ? "excluded" : "pending", canExclude: !excluded }] });
    }
    assert.ok(url.pathname.endsWith("/participation"));
    summaries++;
    return json({ campaignId, status: "confirmed", confirmedRevision: revision,
      responseDeadline: "2030-01-01T00:00:00Z", totalRecipients: 1, pending: excluded ? 0 : 1,
      accepted: 0, declined: 0, expired: 0, excluded: excluded ? 1 : 0, superseded: 0 });
  };
  const mounted = await mount(createElement(Workspace, { request }));
  try {
    await waitFor(() => !!mounted.container.querySelector('[data-testid="participation-eligible-count"]'));
    await click(q(mounted.container, '[data-testid="participation-view-sellers"]'));
    const action = '[data-testid="participation-exclude-seller"]';
    await waitFor(() => {
      const button = document.querySelector<HTMLButtonElement>(action);
      return !!button && !button.disabled;
    });
    await click(q(document, action));
    const confirmation = q(document, '[data-testid="participation-exclude-confirmation"]');
    assert.match(confirmation.textContent ?? "", /Seller A/);
    assert.equal(writes, 0);
    await click(q(confirmation, "button:last-child"));
    await waitFor(() => writes === 1 && summaries >= 2 && pages >= 2
      && !document.querySelector(action));
    assert.equal(writes, 1);
    await waitFor(() => !!document.querySelector('[data-testid="participation-seller-list"]')?.textContent?.includes("Seller A"));
  } finally {
    await mounted.unmount();
  }
});
