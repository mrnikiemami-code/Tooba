import type { AdminResult } from "../admin/admin-api.ts";
import type { GridServerQuery } from "../../design-system/data-grid/types.ts";
import { toHostGridQuery } from "../../design-system/app-data-grid/grid-query-mapper.ts";
import {
  DEV_ACTOR_HEADER,
  readActorUserId,
  readSellerPartyId,
  SELLER_PARTY_HEADER,
  SELLER_PARTY_STORAGE_KEY,
} from "../vendor-panel/seller-api.ts";
import { type AdminStorySnapshot, recordOf, prop, text, nullableText, mapAdminStory } from "./story-projections.ts";
import { storyOccurrenceKey, newStoryOccurrenceKey } from "./story-occurrence.ts";

function resolveSellerPartyId(explicit?: string | null): string | null {
  if (explicit) return explicit;
  if (typeof window === "undefined") return null;
  return readSellerPartyId(window.location.search) ?? localStorage.getItem(SELLER_PARTY_STORAGE_KEY);
}

function resolveSellerActorId(): string | null {
  return readActorUserId();
}

function sellerStoryHeaders(sellerPartyId: string, json = false): Record<string, string> {
  const headers: Record<string, string> = {
    Accept: "application/json",
    [SELLER_PARTY_HEADER]: sellerPartyId,
  };
  if (json) headers["Content-Type"] = "application/json";
  const actor = resolveSellerActorId();
  if (actor) headers[DEV_ACTOR_HEADER] = actor;
  return headers;
}

type StoryMutationInput = {
  title: string;
  locale?: string | null;
  market?: string | null;
  coverMediaUrl?: string | null;
  coverMediaAssetId?: string | null;
  displayOrder?: number | null;
  ctaType?: string | null;
  ctaTarget?: string | null;
  expectedVersion?: number | null;
  occurrenceKey?: string | null;
  sellerPartyId?: string | null;
  startAt?: string | null;
  endAt?: string | null;
};

type StoryItemMutationInput = {
  mediaType: string;
  mediaAssetId?: string | null;
  mediaUrl?: string | null;
  caption?: string | null;
  durationMs?: number | null;
  ctaType?: string | null;
  ctaTarget?: string | null;
  expectedVersion?: number | null;
  occurrenceKey?: string | null;
};

async function sellerJsonResult(
  response: Response,
  map: (value: unknown) => AdminStorySnapshot | null,
): Promise<AdminResult<AdminStorySnapshot>> {
  if (response.status === 401 || response.status === 403) {
    return { state: "denied", data: null, status: response.status, message: "seller.authorization.denied" };
  }
  if (!response.ok) {
    return { state: "error", data: null, status: response.status, message: `seller.http.${response.status}` };
  }
  const payload = await response.json();
  const mapped = map(payload);
  if (!mapped) return { state: "error", data: null, status: response.status, message: "invalid-response" };
  return { state: "ok", data: mapped, status: response.status };
}

export async function listSellerStories(
  sellerPartyId?: string | null,
): Promise<AdminResult<AdminStorySnapshot[]>> {
  const partyId = resolveSellerPartyId(sellerPartyId);
  if (!partyId) {
    return { state: "error", data: null, status: 0, message: "seller.identity.missing" };
  }
  try {
    const response = await fetch("/v1/seller/stories", { headers: sellerStoryHeaders(partyId) });
    if (response.status === 401 || response.status === 403) {
      return { state: "denied", data: null, status: response.status, message: "seller.authorization.denied" };
    }
    if (!response.ok) {
      return { state: "error", data: null, status: response.status, message: `seller.http.${response.status}` };
    }
    const payload = await response.json();
    const rows = Array.isArray(payload)
      ? payload.map(mapAdminStory).filter((row): row is AdminStorySnapshot => row !== null)
      : [];
    return { state: "ok", data: rows, status: response.status };
  } catch {
    return { state: "error", data: null, status: 0, message: "host-unreachable" };
  }
}

export async function getSellerStory(
  storyId: string,
  sellerPartyId?: string | null,
): Promise<AdminResult<AdminStorySnapshot>> {
  const partyId = resolveSellerPartyId(sellerPartyId);
  if (!partyId) {
    return { state: "error", data: null, status: 0, message: "seller.identity.missing" };
  }
  try {
    const response = await fetch(`/v1/seller/stories/${encodeURIComponent(storyId)}`, {
      headers: sellerStoryHeaders(partyId),
    });
    return sellerJsonResult(response, mapAdminStory);
  } catch {
    return { state: "error", data: null, status: 0, message: "host-unreachable" };
  }
}

/** Upload a seller Story media file; returns Ready asset id. */
export async function uploadSellerStoryMedia(
  file: File,
  occurrenceKey: string,
  sellerPartyId?: string | null,
): Promise<AdminResult<{ mediaAssetId: string; contentType: string; displayUrl: string | null }>> {
  const partyId = resolveSellerPartyId(sellerPartyId);
  if (!partyId) {
    return { state: "error", data: null, status: 0, message: "seller.identity.missing" };
  }
  try {
    const body = new FormData();
    body.append("file", file);
    body.append("occurrenceKey", storyOccurrenceKey(occurrenceKey));
    const headers = sellerStoryHeaders(partyId, false);
    delete headers["Content-Type"];
    const response = await fetch("/v1/seller/media", {
      method: "POST",
      headers,
      body,
    });
    if (response.status === 401 || response.status === 403) {
      return { state: "denied", data: null, status: response.status, message: "seller.authorization.denied" };
    }
    if (!response.ok) {
      return { state: "error", data: null, status: response.status, message: `seller.http.${response.status}` };
    }
    const payload = await response.json().catch(() => null);
    const row = recordOf(payload);
    const mediaAssetId = text(prop(row ?? {}, "mediaAssetId", "MediaAssetId"));
    if (!mediaAssetId) {
      return { state: "error", data: null, status: response.status, message: "invalid-response" };
    }
    return {
      state: "ok",
      data: {
        mediaAssetId,
        contentType: text(prop(row ?? {}, "contentType", "ContentType")),
        displayUrl: nullableText(prop(row ?? {}, "displayUrl", "DisplayUrl")),
      },
      status: response.status,
    };
  } catch {
    return { state: "error", data: null, status: 0, message: "host-unreachable" };
  }
}

export async function createSellerStory(
  input: StoryMutationInput,
  sellerPartyId?: string | null,
): Promise<{ ok: boolean; story?: AdminStorySnapshot; message?: string }> {
  const partyId = resolveSellerPartyId(sellerPartyId);
  if (!partyId) return { ok: false, message: "seller.identity.missing" };
  try {
    const response = await fetch("/v1/seller/stories", {
      method: "POST",
      headers: sellerStoryHeaders(partyId, true),
      body: JSON.stringify({
        title: input.title,
        locale: input.locale ?? null,
        market: input.market ?? null,
        coverMediaAssetId: input.coverMediaAssetId ?? null,
        coverMediaUrl: input.coverMediaUrl ?? null,
        displayOrder: input.displayOrder ?? null,
        ctaType: input.ctaType ?? "none",
        ctaTarget: input.ctaTarget ?? null,
        startAt: input.startAt ?? null,
        endAt: input.endAt ?? null,
        occurrenceKey: storyOccurrenceKey(input.occurrenceKey ?? newStoryOccurrenceKey()),
      }),
    });
    const payload = await response.json().catch(() => null);
    if (!response.ok) {
      return { ok: false, message: (recordOf(payload)?.title as string) ?? `create-http-${response.status}` };
    }
    const story = mapAdminStory(payload);
    return story ? { ok: true, story } : { ok: false, message: "invalid-response" };
  } catch {
    return { ok: false, message: "host-unreachable" };
  }
}

export async function updateSellerStory(
  storyId: string,
  input: StoryMutationInput,
  sellerPartyId?: string | null,
): Promise<AdminResult<AdminStorySnapshot>> {
  const partyId = resolveSellerPartyId(sellerPartyId);
  if (!partyId) {
    return { state: "error", data: null, status: 0, message: "seller.identity.missing" };
  }
  try {
    const response = await fetch(`/v1/seller/stories/${encodeURIComponent(storyId)}`, {
      method: "PUT",
      headers: sellerStoryHeaders(partyId, true),
      body: JSON.stringify({
        title: input.title,
        locale: input.locale ?? null,
        market: input.market ?? null,
        coverMediaAssetId: input.coverMediaAssetId ?? null,
        coverMediaUrl: input.coverMediaUrl ?? null,
        ctaType: input.ctaType ?? "none",
        ctaTarget: input.ctaTarget ?? null,
        startAt: input.startAt ?? null,
        endAt: input.endAt ?? null,
        expectedVersion: input.expectedVersion ?? null,
        occurrenceKey: storyOccurrenceKey(input.occurrenceKey ?? newStoryOccurrenceKey()),
      }),
    });
    return sellerJsonResult(response, mapAdminStory);
  } catch {
    return { state: "error", data: null, status: 0, message: "host-unreachable" };
  }
}

export async function submitSellerStory(
  storyId: string,
  sellerPartyId?: string | null,
  expectedVersion?: number | null,
  occurrenceKey?: string | null,
): Promise<AdminResult<AdminStorySnapshot>> {
  const partyId = resolveSellerPartyId(sellerPartyId);
  if (!partyId) {
    return { state: "error", data: null, status: 0, message: "seller.identity.missing" };
  }
  try {
    const response = await fetch(`/v1/seller/stories/${encodeURIComponent(storyId)}/submit`, {
      method: "POST",
      headers: sellerStoryHeaders(partyId, true),
      body: JSON.stringify({
        expectedVersion: expectedVersion ?? null,
        occurrenceKey: storyOccurrenceKey(occurrenceKey ?? newStoryOccurrenceKey()),
      }),
    });
    return sellerJsonResult(response, mapAdminStory);
  } catch {
    return { state: "error", data: null, status: 0, message: "host-unreachable" };
  }
}

export async function returnSellerStoryToDraft(
  storyId: string,
  expectedVersion: number,
  sellerPartyId?: string | null,
  occurrenceKey?: string | null,
): Promise<AdminResult<AdminStorySnapshot>> {
  const partyId = resolveSellerPartyId(sellerPartyId);
  if (!partyId) {
    return { state: "error", data: null, status: 0, message: "seller.identity.missing" };
  }
  try {
    const response = await fetch(`/v1/seller/stories/${encodeURIComponent(storyId)}/return-to-draft`, {
      method: "POST",
      headers: sellerStoryHeaders(partyId, true),
      body: JSON.stringify({ expectedVersion, occurrenceKey: storyOccurrenceKey(occurrenceKey ?? newStoryOccurrenceKey()) }),
    });
    return sellerJsonResult(response, mapAdminStory);
  } catch {
    return { state: "error", data: null, status: 0, message: "host-unreachable" };
  }
}

export async function stopSellerStory(
  storyId: string,
  expectedVersion: number,
  sellerPartyId?: string | null,
  occurrenceKey?: string | null,
): Promise<AdminResult<AdminStorySnapshot>> {
  const partyId = resolveSellerPartyId(sellerPartyId);
  if (!partyId) {
    return { state: "error", data: null, status: 0, message: "seller.identity.missing" };
  }
  try {
    const response = await fetch(`/v1/seller/stories/${encodeURIComponent(storyId)}/stop`, {
      method: "POST",
      headers: sellerStoryHeaders(partyId, true),
      body: JSON.stringify({ expectedVersion, occurrenceKey: storyOccurrenceKey(occurrenceKey ?? newStoryOccurrenceKey()) }),
    });
    return sellerJsonResult(response, mapAdminStory);
  } catch {
    return { state: "error", data: null, status: 0, message: "host-unreachable" };
  }
}

export async function querySellerStories(
  query: GridServerQuery,
  sellerPartyId?: string | null,
): Promise<AdminResult<{ items: AdminStorySnapshot[]; page: number; pageSize: number; totalCount: number }>> {
  const partyId = resolveSellerPartyId(sellerPartyId);
  if (!partyId) {
    return { state: "error", data: null, status: 0, message: "seller.identity.missing" };
  }
  try {
    const response = await fetch("/v1/seller/stories/query", {
      method: "POST",
      headers: sellerStoryHeaders(partyId, true),
      body: JSON.stringify(toHostGridQuery(query)),
    });
    if (response.status === 401 || response.status === 403) {
      return { state: "denied", data: null, status: response.status, message: "seller.authorization.denied" };
    }
    if (!response.ok) {
      return { state: "error", data: null, status: response.status, message: `seller.http.${response.status}` };
    }
    const payload = await response.json().catch(() => null);
    const page = payload as {
      items?: unknown[];
      page?: number;
      pageSize?: number;
      totalCount?: number;
    } | null;
    return {
      state: "ok",
      data: {
        items: Array.isArray(page?.items)
          ? page!.items!.map((row) => mapAdminStory(row)).filter((row): row is AdminStorySnapshot => row !== null)
          : [],
        page: typeof page?.page === "number" ? page.page : 1,
        pageSize: typeof page?.pageSize === "number" ? page.pageSize : 50,
        totalCount: typeof page?.totalCount === "number" ? page.totalCount : 0,
      },
      status: response.status,
    };
  } catch {
    return { state: "error", data: null, status: 0, message: "host-unreachable" };
  }
}

export async function addSellerStoryItem(
  storyId: string,
  input: StoryItemMutationInput,
  sellerPartyId?: string | null,
): Promise<AdminResult<AdminStorySnapshot>> {
  const partyId = resolveSellerPartyId(sellerPartyId);
  if (!partyId) {
    return { state: "error", data: null, status: 0, message: "seller.identity.missing" };
  }
  try {
    const response = await fetch(`/v1/seller/stories/${encodeURIComponent(storyId)}/items`, {
      method: "POST",
      headers: sellerStoryHeaders(partyId, true),
      body: JSON.stringify({
        mediaType: input.mediaType,
        mediaAssetId: input.mediaAssetId ?? null,
        mediaUrl: input.mediaUrl ?? null,
        caption: input.caption ?? null,
        durationMs: input.durationMs ?? null,
        ctaType: input.ctaType ?? "none",
        ctaTarget: input.ctaTarget ?? null,
        displayOrder: null,
        expectedVersion: input.expectedVersion ?? null,
        occurrenceKey: storyOccurrenceKey(input.occurrenceKey ?? newStoryOccurrenceKey()),
      }),
    });
    return sellerJsonResult(response, mapAdminStory);
  } catch {
    return { state: "error", data: null, status: 0, message: "host-unreachable" };
  }
}

export async function updateSellerStoryItem(
  storyId: string,
  itemId: string,
  input: {
    caption?: string | null;
    durationMs?: number | null;
    ctaType?: string | null;
    ctaTarget?: string | null;
    mediaType?: string | null;
    mediaAssetId?: string | null;
    mediaUrl?: string | null;
    expectedVersion: number;
    occurrenceKey?: string | null;
  },
  sellerPartyId?: string | null,
): Promise<AdminResult<AdminStorySnapshot>> {
  const partyId = resolveSellerPartyId(sellerPartyId);
  if (!partyId) {
    return { state: "error", data: null, status: 0, message: "seller.identity.missing" };
  }
  try {
    const response = await fetch(
      `/v1/seller/stories/${encodeURIComponent(storyId)}/items/${encodeURIComponent(itemId)}`,
      {
        method: "PUT",
        headers: sellerStoryHeaders(partyId, true),
        body: JSON.stringify({
          mediaType: input.mediaType ?? null,
          mediaAssetId: input.mediaAssetId ?? null,
          mediaUrl: input.mediaUrl ?? null,
          caption: input.caption ?? null,
          durationMs: input.durationMs ?? null,
          ctaType: input.ctaType ?? "none",
          ctaTarget: input.ctaTarget ?? null,
          expectedVersion: input.expectedVersion,
          occurrenceKey: storyOccurrenceKey(input.occurrenceKey ?? newStoryOccurrenceKey()),
        }),
      },
    );
    return sellerJsonResult(response, mapAdminStory);
  } catch {
    return { state: "error", data: null, status: 0, message: "host-unreachable" };
  }
}

export async function removeSellerStoryItem(
  storyId: string,
  itemId: string,
  expectedVersion: number,
  sellerPartyId?: string | null,
  occurrenceKey?: string | null,
): Promise<AdminResult<AdminStorySnapshot>> {
  const partyId = resolveSellerPartyId(sellerPartyId);
  if (!partyId) {
    return { state: "error", data: null, status: 0, message: "seller.identity.missing" };
  }
  try {
    const response = await fetch(
      `/v1/seller/stories/${encodeURIComponent(storyId)}/items/${encodeURIComponent(itemId)}`,
      {
        method: "DELETE",
        headers: sellerStoryHeaders(partyId, true),
        body: JSON.stringify({
          expectedVersion,
          occurrenceKey: storyOccurrenceKey(occurrenceKey ?? newStoryOccurrenceKey()),
        }),
      },
    );
    return sellerJsonResult(response, mapAdminStory);
  } catch {
    return { state: "error", data: null, status: 0, message: "host-unreachable" };
  }
}

export async function reorderSellerStoryItems(
  storyId: string,
  itemIdsInOrder: string[],
  expectedVersion: number,
  sellerPartyId?: string | null,
  occurrenceKey?: string | null,
): Promise<AdminResult<AdminStorySnapshot>> {
  const partyId = resolveSellerPartyId(sellerPartyId);
  if (!partyId) {
    return { state: "error", data: null, status: 0, message: "seller.identity.missing" };
  }
  try {
    const response = await fetch(`/v1/seller/stories/${encodeURIComponent(storyId)}/items/reorder`, {
      method: "PUT",
      headers: sellerStoryHeaders(partyId, true),
      body: JSON.stringify({
        itemIds: itemIdsInOrder,
        expectedVersion,
        occurrenceKey: storyOccurrenceKey(occurrenceKey ?? newStoryOccurrenceKey()),
      }),
    });
    return sellerJsonResult(response, mapAdminStory);
  } catch {
    return { state: "error", data: null, status: 0, message: "host-unreachable" };
  }
}
