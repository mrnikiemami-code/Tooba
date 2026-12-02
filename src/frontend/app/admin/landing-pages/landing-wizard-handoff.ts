/** One-shot create-wizard intent across a route remount; never stores section config. */
type WizardStorage = Pick<Storage, "getItem" | "setItem" | "removeItem">;

const keyFor = (pageId: string) => `tooba.landing.openWizard.${pageId}`;

export function saveLandingWizardIntent(storage: WizardStorage, pageId: string, insertAt: number | null): void {
  storage.setItem(keyFor(pageId), JSON.stringify({ insertAt, mode: "create" }));
}

export function consumeLandingWizardIntent(storage: WizardStorage, pageId: string): { insertAt: number | null; mode: "create" } | null {
  const key = keyFor(pageId);
  const raw = storage.getItem(key);
  if (!raw) return null;
  storage.removeItem(key);
  try {
    const pending: unknown = JSON.parse(raw);
    if (!pending || typeof pending !== "object" || Array.isArray(pending)) return null;
    const value = pending as Record<string, unknown>;
    if (value.mode !== "create") return null;
    if (value.insertAt !== null && (typeof value.insertAt !== "number" || !Number.isInteger(value.insertAt))) return null;
    return { insertAt: value.insertAt, mode: "create" };
  } catch {
    return null;
  }
}
