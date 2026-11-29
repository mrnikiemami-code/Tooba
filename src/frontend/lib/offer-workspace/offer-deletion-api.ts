export type OfferDeleteIntent = {
  offerId: string;
  expectedVersion: string | null;
  operationId: string;
  sellerPartyId?: string;
};
export type OfferDeleteItemResult = {
  offerId: string;
  status: string;
  errorCode: string | null;
  operationId: string | null;
};

const failed = (item: OfferDeleteIntent, code = "offer.delete.failed"): OfferDeleteItemResult =>
  ({ offerId: item.offerId, status: "failed", errorCode: code, operationId: item.operationId });

export const deletionSucceeded = (row: OfferDeleteItemResult) =>
  row.status === "deleted" || row.status === "replayed";

function asRecord(value: unknown): Record<string, unknown> {
  return value && typeof value === "object" ? value as Record<string, unknown> : {};
}

function resultFor(item: OfferDeleteIntent, raw: unknown): OfferDeleteItemResult {
  const row = asRecord(raw);
  // Never infer success from HTTP 200 or a missing body. Require identity and operation receipt.
  if (row.offerId !== item.offerId || row.operationId !== item.operationId || typeof row.status !== "string")
    return failed(item);
  return { offerId: item.offerId, status: row.status,
    errorCode: typeof row.errorCode === "string" ? row.errorCode : null, operationId: item.operationId };
}

export function createOfferDeletionClient(prefix: string, headers: () => Record<string, string>, prepare?: () => Promise<unknown>) {
  async function submit(path: string, body: unknown) {
    await prepare?.();
    const response = await fetch(prefix + path, {
      method: "POST", headers: { ...headers(), "Content-Type": "application/json" }, body: JSON.stringify(body),
    });
    return { ok: response.ok, body: asRecord(await response.json().catch(() => null)) };
  }
  return {
    async single(item: OfferDeleteIntent): Promise<OfferDeleteItemResult> {
      try {
        const { ok, body } = await submit("/" + encodeURIComponent(item.offerId) + "/delete", item);
        return ok ? resultFor(item, body) : failed(item, typeof body.errorCode === "string" ? body.errorCode : undefined);
      } catch { return failed(item); }
    },
    async bulk(items: OfferDeleteIntent[]): Promise<OfferDeleteItemResult[]> {
      try {
        const { ok, body } = await submit("/delete-bulk", { items });
        if (!ok) return items.map(item => failed(item, typeof body.errorCode === "string" ? body.errorCode : undefined));
        const rows = Array.isArray(body.items) ? body.items : [];
        return items.map(item => resultFor(item, rows.find(row => asRecord(row).offerId === item.offerId)));
      } catch { return items.map(item => failed(item)); }
    },
  };
}
