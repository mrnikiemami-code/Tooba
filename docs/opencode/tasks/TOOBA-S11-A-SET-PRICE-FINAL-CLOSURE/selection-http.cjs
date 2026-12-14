// Shared HTTP client for TOOBA-S11-A-SET-PRICE-SIMPLIFICATION-FINAL backend acceptance scripts.
const base = process.env.TOOBA_HOST || "http://localhost:5088";

async function devActor() {
  const response = await fetch(base + "/v1/admin/dev-context", { headers: { Accept: "application/json" } });
  const body = await response.json();
  return body.actorUserId;
}

function client(actor, prefix = "/v1/admin/promotion-benefit-offer-selections") {
  async function call(method, path, body) {
    const started = Date.now();
    const response = await fetch(base + prefix + path, {
      method,
      headers: { Accept: "application/json", "Content-Type": "application/json", "X-Tooba-Dev-Actor-User-Id": actor },
      body: body === undefined ? undefined : JSON.stringify(body),
    });
    const text = await response.text();
    let json = null;
    try { json = text ? JSON.parse(text) : null; } catch { /* non-json */ }
    return { status: response.status, json, bytes: Buffer.byteLength(text), ms: Date.now() - started,
      errorCode: json && typeof json === "object" ? json.errorCode : undefined };
  }
  return {
    raw: call,
    begin: (requestId, selectionSetId, expectedSetRevision, currency, specialPriceMinor) =>
      call("POST", "/edit-sessions", { requestId, selectionSetId, expectedSetRevision, currency, specialPriceMinor }),
    session: (sessionId) => call("GET", `/edit-sessions/${sessionId}`),
    candidates: (sessionId, expectedRevision, query) => call("POST", `/edit-sessions/${sessionId}/candidates/query`, { expectedRevision, query }),
    selected: (sessionId, expectedRevision, query) => call("POST", `/edit-sessions/${sessionId}/selected/query`, { expectedRevision, query }),
    probe: (sessionId, expectedRevision, ids) => call("POST", `/edit-sessions/${sessionId}/probe`, { expectedRevision, ids }),
    preview: (sessionId, expectedRevision, query) => call("POST", `/edit-sessions/${sessionId}/matching/preview`, { expectedRevision, query }),
    delta: (sessionId, expectedRevision, operationId, add, remove) => call("POST", `/edit-sessions/${sessionId}/delta`, { expectedRevision, operationId, add, remove }),
    selectAll: (sessionId, expectedRevision, operationId, query, expectedMatchingCount, confirmedFingerprint) =>
      call("POST", `/edit-sessions/${sessionId}/select-all`, { expectedRevision, operationId, query, expectedMatchingCount, confirmedFingerprint }),
    clear: (sessionId, expectedRevision, operationId) => call("POST", `/edit-sessions/${sessionId}/clear`, { expectedRevision, operationId }),
    confirm: (sessionId, expectedRevision) => call("POST", `/edit-sessions/${sessionId}/confirm`, { expectedRevision }),
    cancel: (sessionId, expectedRevision) => call("POST", `/edit-sessions/${sessionId}/cancel`, { expectedRevision }),
    getSet: (setId) => call("GET", `/sets/${setId}`),
    revalidate: (setId, expectedSetRevision, specialPriceMinor) => call("POST", `/sets/${setId}/revalidate`, { expectedSetRevision, specialPriceMinor }),
    removeInvalid: (setId, expectedSetRevision, specialPriceMinor, operationId) => call("POST", `/sets/${setId}/remove-invalid`, { expectedSetRevision, specialPriceMinor, operationId }),
  };
}

const query = (over = {}) => ({ page: 1, pageSize: 20, searchTerms: [], priceMin: null, priceMax: null, ...over });

module.exports = { base, devActor, client, query };
