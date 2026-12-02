/**
 * کلاینت عمومی/ادمین Story — فقط دادهٔ زندهٔ Host.
 */

import { ADMIN_DEV_ACTOR_HEADER, type AdminResult } from "../admin/admin-api.ts";
import type { GridServerQuery } from "../../design-system/data-grid/types.ts";
import { postAdminGridQuery, type AdminGridQueryResult } from "../../design-system/app-data-grid/admin-grid-query-client.ts";
import { toHostGridQuery } from "../../design-system/app-data-grid/grid-query-mapper.ts";
import { type PublicStoryCard, type AdminStorySnapshot, recordOf, prop, text, nullableText, mapPublicStory, mapAdminStory } from "./story-projections.ts";
import { storyOccurrenceKey, newStoryOccurrenceKey } from "./story-occurrence.ts";
export { type PublicStoryItem, type PublicStoryCard, type AdminStoryItem, type AdminStorySnapshot, mapPublicStoryItem, mapPublicStory, mapAdminStoryItem, mapAdminStory } from "./story-projections.ts";
export { storyOccurrenceKey, newStoryOccurrenceKey } from "./story-occurrence.ts";
export { listSellerStories, getSellerStory, uploadSellerStoryMedia, createSellerStory, updateSellerStory, submitSellerStory, returnSellerStoryToDraft, stopSellerStory, querySellerStories, addSellerStoryItem, updateSellerStoryItem, removeSellerStoryItem, reorderSellerStoryItems } from "./story-seller-api.ts";

function storyBase(): string {
  if (typeof window === "undefined") {
    return process.env.TOOBA_HOST_ORIGIN ?? "http://127.0.0.1:5088";
  }
  return "";
}

function adminHeaders(json = false): Record<string, string> {
  const headers: Record<string, string> = { Accept: "application/json" };
  if (json) headers["Content-Type"] = "application/json";
  const actor = typeof window !== "undefined" ? localStorage.getItem("tooba.adminActorUserId") : null;
  if (actor) headers[ADMIN_DEV_ACTOR_HEADER] = actor;
  return headers;
}

async function adminJsonResult<T>(
  response: Response,
  map: (value: unknown) => T | null,
): Promise<AdminResult<T>> {
  if (response.status === 401 || response.status === 403) {
    return { state: "denied", data: null, status: response.status, message: "admin.authorization.denied" };
  }
  if (!response.ok) {
    return { state: "error", data: null, status: response.status, message: `admin.http.${response.status}` };
  }
  const payload = await response.json();
  const mapped = map(payload);
  if (!mapped) return { state: "error", data: null, status: response.status, message: "invalid-response" };
  return { state: "ok", data: mapped, status: response.status };
}

export type PublicStoriesResult =
  | { state: "ok"; stories: PublicStoryCard[] }
  | { state: "error"; message: string };

export async function fetchPublicStories(locale?: string): Promise<PublicStoriesResult> {
  const params = new URLSearchParams();
  if (locale) params.set("locale", locale);
  const query = params.toString();
  try {
    const response = await fetch(`${storyBase()}/v1/storefront/stories${query ? `?${query}` : ""}`, {
      headers: { Accept: "application/json" },
      cache: "no-store",
    });
    if (!response.ok) return { state: "error", message: `story.http.${response.status}` };
    const payload = await response.json();
    if (!Array.isArray(payload)) return { state: "error", message: "story.invalid_response" };
    const stories = payload
      .map(mapPublicStory)
      .filter((row): row is PublicStoryCard => row !== null)
      .sort((a, b) => a.displayOrder - b.displayOrder);
    return { state: "ok", stories };
  } catch {
    return { state: "error", message: "story.unreachable" };
  }
}

export async function listAdminStories(options?: {
  reviewStatus?: string | null;
}): Promise<AdminResult<AdminStorySnapshot[]>> {
  try {
    const params = new URLSearchParams();
    if (options?.reviewStatus) params.set("reviewStatus", options.reviewStatus);
    const query = params.toString();
    const response = await fetch(`/v1/admin/stories${query ? `?${query}` : ""}`, { headers: adminHeaders() });
    if (response.status === 401 || response.status === 403) {
      return { state: "denied", data: null, status: response.status, message: "admin.authorization.denied" };
    }
    if (!response.ok) return { state: "error", data: null, status: response.status, message: `admin.http.${response.status}` };
    const payload = await response.json();
    const rows = Array.isArray(payload)
      ? payload.map(mapAdminStory).filter((row): row is AdminStorySnapshot => row !== null)
      : [];
    return { state: "ok", data: rows, status: response.status };
  } catch {
    return { state: "error", data: null, status: 0, message: "host-unreachable" };
  }
}

/** Server GridQuery — استوری Admin. */
export function queryAdminStoriesGrid(
  query: GridServerQuery,
  options?: { reviewStatus?: string | null },
): Promise<AdminGridQueryResult<AdminStorySnapshot>> {
  const params = new URLSearchParams();
  if (options?.reviewStatus) params.set("reviewStatus", options.reviewStatus);
  const suffix = params.toString();
  const path = `/v1/admin/stories/query${suffix ? `?${suffix}` : ""}`;
  return postAdminGridQuery(path, query, adminHeaders(), (item) => mapAdminStory(item));
}

export async function createAdminStory(input: {
  title: string;
  locale?: string | null;
  market?: string | null;
  coverMediaUrl?: string | null;
  coverMediaAssetId?: string | null;
  displayOrder?: number | null;
  ctaType?: string | null;
  ctaTarget?: string | null;
  sellerPartyId?: string | null;
  occurrenceKey?: string | null;
  startAt?: string | null;
  endAt?: string | null;
}): Promise<{ ok: boolean; story?: AdminStorySnapshot; message?: string }> {
  try {
    const response = await fetch("/v1/admin/stories", {
      method: "POST",
      headers: adminHeaders(true),
      body: JSON.stringify({
        title: input.title,
        locale: input.locale ?? null,
        market: input.market ?? null,
        coverMediaAssetId: input.coverMediaAssetId ?? null,
        coverMediaUrl: input.coverMediaUrl ?? null,
        displayOrder: input.displayOrder ?? null,
        ctaType: input.ctaType ?? "none",
        ctaTarget: input.ctaTarget ?? null,
        sellerPartyId: input.sellerPartyId ?? null,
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

export async function updateAdminStory(
  storyId: string,
  input: {
    title: string;
    locale?: string | null;
    market?: string | null;
    coverMediaUrl?: string | null;
    ctaType?: string | null;
    ctaTarget?: string | null;
    expectedVersion: number;
    occurrenceKey?: string | null;
    startAt?: string | null;
    endAt?: string | null;
  },
): Promise<AdminResult<AdminStorySnapshot>> {
  try {
    const response = await fetch(`/v1/admin/stories/${encodeURIComponent(storyId)}`, {
      method: "PUT",
      headers: adminHeaders(true),
      body: JSON.stringify({
        title: input.title,
        locale: input.locale ?? null,
        market: input.market ?? null,
        coverMediaAssetId: null,
        coverMediaUrl: input.coverMediaUrl ?? null,
        ctaType: input.ctaType ?? "none",
        ctaTarget: input.ctaTarget ?? null,
        startAt: input.startAt ?? null,
        endAt: input.endAt ?? null,
        expectedVersion: input.expectedVersion,
        occurrenceKey: storyOccurrenceKey(input.occurrenceKey ?? newStoryOccurrenceKey()),
      }),
    });
    return adminJsonResult(response, mapAdminStory);
  } catch {
    return { state: "error", data: null, status: 0, message: "host-unreachable" };
  }
}

export async function enableAdminStory(
  storyId: string,
  expectedVersion: number,
  occurrenceKey?: string | null,
): Promise<boolean> {
  try {
    const response = await fetch(`/v1/admin/stories/${encodeURIComponent(storyId)}/enable`, {
      method: "POST",
      headers: adminHeaders(true),
      body: JSON.stringify({ expectedVersion, occurrenceKey: storyOccurrenceKey(occurrenceKey ?? newStoryOccurrenceKey()) }),
    });
    return response.ok;
  } catch {
    return false;
  }
}

export async function disableAdminStory(
  storyId: string,
  expectedVersion: number,
  occurrenceKey?: string | null,
): Promise<boolean> {
  try {
    const response = await fetch(`/v1/admin/stories/${encodeURIComponent(storyId)}/disable`, {
      method: "POST",
      headers: adminHeaders(true),
      body: JSON.stringify({ expectedVersion, occurrenceKey: storyOccurrenceKey(occurrenceKey ?? newStoryOccurrenceKey()) }),
    });
    return response.ok;
  } catch {
    return false;
  }
}

export async function scheduleAdminStory(
  storyId: string,
  input: {
    startAt?: string | null;
    endAt?: string | null;
    expectedVersion: number;
    occurrenceKey?: string | null;
  },
): Promise<AdminResult<AdminStorySnapshot>> {
  try {
    const response = await fetch(`/v1/admin/stories/${encodeURIComponent(storyId)}/schedule`, {
      method: "POST",
      headers: adminHeaders(true),
      body: JSON.stringify({
        startAt: input.startAt ?? null,
        endAt: input.endAt ?? null,
        expectedVersion: input.expectedVersion,
        occurrenceKey: storyOccurrenceKey(input.occurrenceKey ?? newStoryOccurrenceKey()),
      }),
    });
    return adminJsonResult(response, mapAdminStory);
  } catch {
    return { state: "error", data: null, status: 0, message: "host-unreachable" };
  }
}

export async function getAdminStory(storyId: string): Promise<AdminResult<AdminStorySnapshot>> {
  try {
    const response = await fetch(`/v1/admin/stories/${encodeURIComponent(storyId)}`, {
      headers: adminHeaders(),
    });
    return adminJsonResult(response, mapAdminStory);
  } catch {
    return { state: "error", data: null, status: 0, message: "host-unreachable" };
  }
}

/** Platform Story media upload with occurrence-keyed replay (Media-owned path). */
export async function uploadAdminStoryMedia(
  file: File,
  occurrenceKey: string,
): Promise<AdminResult<{ mediaAssetId: string; contentType: string; displayUrl: string | null }>> {
  try {
    const body = new FormData();
    body.append("file", file);
    body.append("occurrenceKey", storyOccurrenceKey(occurrenceKey));
    const headers = adminHeaders(false);
    delete headers["Content-Type"];
    const response = await fetch("/v1/admin/media/upload-story-platform", {
      method: "POST",
      headers,
      body,
    });
    if (response.status === 401 || response.status === 403) {
      return { state: "denied", data: null, status: response.status, message: "admin.authorization.denied" };
    }
    if (!response.ok) {
      return { state: "error", data: null, status: response.status, message: `admin.http.${response.status}` };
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
        contentType: text(prop(row ?? {}, "contentType", "ContentType")) || file.type,
        displayUrl: nullableText(prop(row ?? {}, "displayUrl", "DisplayUrl")),
      },
      status: response.status,
    };
  } catch {
    return { state: "error", data: null, status: 0, message: "host-unreachable" };
  }
}

/** Admin upload owning a shop's Story media. */
export async function uploadAdminStoryMediaForShop(
  file: File,
  sellerPartyId: string,
  occurrenceKey: string,
): Promise<AdminResult<{ mediaAssetId: string; contentType: string; displayUrl: string | null }>> {
  try {
    const body = new FormData();
    body.append("file", file);
    body.append("sellerPartyId", sellerPartyId);
    body.append("occurrenceKey", storyOccurrenceKey(occurrenceKey));
    const headers = adminHeaders(false);
    delete headers["Content-Type"];
    const response = await fetch("/v1/admin/media/upload-for-shop", {
      method: "POST",
      headers,
      body,
    });
    if (response.status === 401 || response.status === 403) {
      return { state: "denied", data: null, status: response.status, message: "admin.authorization.denied" };
    }
    if (!response.ok) {
      return { state: "error", data: null, status: response.status, message: `admin.http.${response.status}` };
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
        contentType: text(prop(row ?? {}, "contentType", "ContentType")) || file.type,
        displayUrl: nullableText(prop(row ?? {}, "displayUrl", "DisplayUrl")),
      },
      status: response.status,
    };
  } catch {
    return { state: "error", data: null, status: 0, message: "host-unreachable" };
  }
}

export async function addAdminStoryItem(
  storyId: string,
  input: {
    mediaType: string;
    mediaAssetId?: string | null;
    mediaUrl?: string | null;
    caption?: string | null;
    durationMs?: number | null;
    ctaType?: string | null;
    ctaTarget?: string | null;
    expectedVersion: number;
    occurrenceKey?: string | null;
  },
): Promise<AdminResult<AdminStorySnapshot>> {
  try {
    const response = await fetch(`/v1/admin/stories/${encodeURIComponent(storyId)}/items`, {
      method: "POST",
      headers: adminHeaders(true),
      body: JSON.stringify({
        mediaType: input.mediaType,
        mediaAssetId: input.mediaAssetId ?? null,
        mediaUrl: input.mediaUrl ?? null,
        caption: input.caption ?? null,
        durationMs: input.durationMs ?? null,
        ctaType: input.ctaType ?? "none",
        ctaTarget: input.ctaTarget ?? null,
        displayOrder: null,
        expectedVersion: input.expectedVersion,
        occurrenceKey: storyOccurrenceKey(input.occurrenceKey ?? newStoryOccurrenceKey()),
      }),
    });
    return adminJsonResult(response, mapAdminStory);
  } catch {
    return { state: "error", data: null, status: 0, message: "host-unreachable" };
  }
}

export async function removeAdminStoryItem(
  storyId: string,
  itemId: string,
  expectedVersion: number,
  occurrenceKey?: string | null,
): Promise<AdminResult<AdminStorySnapshot>> {
  try {
    const response = await fetch(
      `/v1/admin/stories/${encodeURIComponent(storyId)}/items/${encodeURIComponent(itemId)}`,
      {
        method: "DELETE",
        headers: adminHeaders(true),
        body: JSON.stringify({
          expectedVersion,
          occurrenceKey: storyOccurrenceKey(occurrenceKey ?? newStoryOccurrenceKey()),
        }),
      },
    );
    return adminJsonResult(response, mapAdminStory);
  } catch {
    return { state: "error", data: null, status: 0, message: "host-unreachable" };
  }
}

export async function reorderAdminStories(
  storyIds: string[],
  expectedVersions: number[],
  occurrenceKey?: string | null,
): Promise<AdminResult<AdminStorySnapshot[]>> {
  try {
    const response = await fetch("/v1/admin/stories/reorder", {
      method: "PUT",
      headers: adminHeaders(true),
      body: JSON.stringify({
        storyIds,
        expectedVersions,
        occurrenceKey: storyOccurrenceKey(occurrenceKey ?? newStoryOccurrenceKey()),
      }),
    });
    if (response.status === 401 || response.status === 403) {
      return { state: "denied", data: null, status: response.status, message: "admin.authorization.denied" };
    }
    if (!response.ok) return { state: "error", data: null, status: response.status, message: `admin.http.${response.status}` };
    const payload = await response.json();
    const rows = Array.isArray(payload)
      ? payload.map(mapAdminStory).filter((row): row is AdminStorySnapshot => row !== null)
      : [];
    return { state: "ok", data: rows, status: response.status };
  } catch {
    return { state: "error", data: null, status: 0, message: "host-unreachable" };
  }
}

export async function approveAdminStory(
  storyId: string,
  expectedVersion: number,
  occurrenceKey?: string | null,
): Promise<AdminResult<AdminStorySnapshot>> {
  try {
    const response = await fetch(`/v1/admin/stories/${encodeURIComponent(storyId)}/approve`, {
      method: "POST",
      headers: adminHeaders(true),
      body: JSON.stringify({ expectedVersion, occurrenceKey: storyOccurrenceKey(occurrenceKey ?? newStoryOccurrenceKey()) }),
    });
    return adminJsonResult(response, mapAdminStory);
  } catch {
    return { state: "error", data: null, status: 0, message: "host-unreachable" };
  }
}

export async function approveAndPublishAdminStory(
  storyId: string,
  expectedVersion: number,
  occurrenceKey?: string | null,
): Promise<AdminResult<AdminStorySnapshot>> {
  try {
    const response = await fetch(`/v1/admin/stories/${encodeURIComponent(storyId)}/approve-and-publish`, {
      method: "POST",
      headers: adminHeaders(true),
      body: JSON.stringify({ expectedVersion, occurrenceKey: storyOccurrenceKey(occurrenceKey ?? newStoryOccurrenceKey()) }),
    });
    return adminJsonResult(response, mapAdminStory);
  } catch {
    return { state: "error", data: null, status: 0, message: "host-unreachable" };
  }
}

export async function approveAndScheduleAdminStory(
  storyId: string,
  input: {
    expectedVersion: number;
    startAt?: string | null;
    endAt?: string | null;
    occurrenceKey?: string | null;
  },
): Promise<AdminResult<AdminStorySnapshot>> {
  try {
    const response = await fetch(`/v1/admin/stories/${encodeURIComponent(storyId)}/approve-and-schedule`, {
      method: "POST",
      headers: adminHeaders(true),
      body: JSON.stringify({
        expectedVersion: input.expectedVersion,
        startAt: input.startAt ?? null,
        endAt: input.endAt ?? null,
        occurrenceKey: storyOccurrenceKey(input.occurrenceKey ?? newStoryOccurrenceKey()),
      }),
    });
    return adminJsonResult(response, mapAdminStory);
  } catch {
    return { state: "error", data: null, status: 0, message: "host-unreachable" };
  }
}

export async function rejectAdminStory(
  storyId: string,
  reason: string,
  expectedVersion: number,
  occurrenceKey?: string | null,
): Promise<AdminResult<AdminStorySnapshot>> {
  try {
    const response = await fetch(`/v1/admin/stories/${encodeURIComponent(storyId)}/reject`, {
      method: "POST",
      headers: adminHeaders(true),
      body: JSON.stringify({
        reason,
        expectedVersion,
        occurrenceKey: storyOccurrenceKey(occurrenceKey ?? newStoryOccurrenceKey()),
      }),
    });
    return adminJsonResult(response, mapAdminStory);
  } catch {
    return { state: "error", data: null, status: 0, message: "host-unreachable" };
  }
}

export async function updateAdminStoryItem(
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
): Promise<AdminResult<AdminStorySnapshot>> {
  try {
    const response = await fetch(
      `/v1/admin/stories/${encodeURIComponent(storyId)}/items/${encodeURIComponent(itemId)}`,
      {
        method: "PUT",
        headers: adminHeaders(true),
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
    return adminJsonResult(response, mapAdminStory);
  } catch {
    return { state: "error", data: null, status: 0, message: "host-unreachable" };
  }
}

export async function reorderAdminStoryItems(
  storyId: string,
  itemIdsInOrder: string[],
  expectedVersion: number,
  occurrenceKey?: string | null,
): Promise<AdminResult<AdminStorySnapshot>> {
  try {
    const response = await fetch(`/v1/admin/stories/${encodeURIComponent(storyId)}/items/reorder`, {
      method: "PUT",
      headers: adminHeaders(true),
      body: JSON.stringify({
        itemIds: itemIdsInOrder,
        expectedVersion,
        occurrenceKey: storyOccurrenceKey(occurrenceKey ?? newStoryOccurrenceKey()),
      }),
    });
    return adminJsonResult(response, mapAdminStory);
  } catch {
    return { state: "error", data: null, status: 0, message: "host-unreachable" };
  }
}
