import type { PreviewCampaign } from "./preview-model-campaign.ts";
import type { PreviewParticipationConsequence, PreviewParticipationState } from "./preview-model-participation.ts";

type ReviewResult =
  | { ok: true; changed: boolean; participation: PreviewParticipationState }
  | { ok: false; reason: "scope" | "deadline" | "future" };

/** Preview only: registration is not delivery. Actual invitations are an authoritative server workflow. */
export function previewPrepareParticipationRequest(
  campaign: Pick<PreviewCampaign, "validFrom" | "participation">,
  scope: Pick<PreviewParticipationConsequence, "candidates" | "candidatesPending" | "candidateTotal" | "scopeUnconfigured" | "scopeFailed" | "scopeLoading">,
  fingerprint: string,
  nowIso: string,
): ReviewResult {
  if (!fingerprint || scope.scopeUnconfigured || scope.scopeFailed || scope.scopeLoading || scope.candidatesPending ||
      !scope.candidates.length || (scope.candidateTotal ?? scope.candidates.length) !== scope.candidates.length) {
    return { ok: false, reason: "scope" };
  }
  const old = campaign.participation ?? {};
  // A replay of the exact approved preview revision is harmless, even after its window closed.
  if (old.requestSentAt && old.requestFingerprint === fingerprint) return { ok: true, changed: false, participation: old };
  const deadline = Date.parse(old.responseDeadline ?? "");
  const start = Date.parse(campaign.validFrom);
  const now = Date.parse(nowIso);
  if (![deadline, start, now].every(Number.isFinite) || deadline >= start) return { ok: false, reason: "deadline" };
  if (deadline <= now) return { ok: false, reason: "future" };
  // Keep earlier acceptance fingerprints for the existing terms-changed indicator. Never restore a
  // prior rejection as a response to a new revision. The server workflow must keep an immutable audit.
  const responses = Object.fromEntries(Object.entries(old.responses ?? {}).filter(([, row]) => row.response === "accepted"));
  return { ok: true, changed: true, participation: {
    ...old, responses, requestSentAt: nowIso, requestFingerprint: fingerprint,
  } };
}
