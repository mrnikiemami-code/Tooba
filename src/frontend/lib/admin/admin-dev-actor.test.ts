import assert from "node:assert/strict";
import { test } from "node:test";
import { ADMIN_ACTOR_STORAGE_KEY } from "./admin-result.ts";
import { ADMIN_DEV_ACTOR_EVENT, prepareAdminDevActor } from "./admin-dev-actor.ts";

test("development actor preparation replaces a stale edition actor once per page load", async () => {
  const stale = "01a22980-a6ef-7000-9f35-a7ad86d995d2";
  const fresh = "01a036c2-970e-7000-8eb7-94bf5cc2d8db";
  const storage = new Map<string, string>([[ADMIN_ACTOR_STORAGE_KEY, stale]]);
  const listeners = new EventTarget();
  let events = 0;
  listeners.addEventListener(ADMIN_DEV_ACTOR_EVENT, () => { events += 1; });
  const fakeWindow = {
    localStorage: {
      getItem: (key: string) => storage.get(key) ?? null,
      setItem: (key: string, value: string) => { storage.set(key, value); },
    },
    dispatchEvent: (event: Event) => listeners.dispatchEvent(event),
  };
  const globals = globalThis as unknown as { window?: unknown; fetch?: unknown };
  const previousWindow = globals.window;
  const previousFetch = globals.fetch;
  let calls = 0;
  globals.window = fakeWindow;
  globals.fetch = async (path: string) => {
    calls += 1;
    assert.equal(path, "/v1/admin/dev-context");
    return { ok: true, json: async () => ({ actorUserId: fresh }) };
  };
  try {
    assert.equal(await prepareAdminDevActor(), true);
    assert.equal(storage.get(ADMIN_ACTOR_STORAGE_KEY), fresh);
    assert.equal(events, 1);
    assert.equal(await prepareAdminDevActor(), true);
    assert.equal(calls, 1, "the Host is asked once per page load");
  } finally {
    globals.window = previousWindow;
    globals.fetch = previousFetch;
  }
});
