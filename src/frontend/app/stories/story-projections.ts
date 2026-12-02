export interface PublicStoryItem {
  storyItemId: string;
  mediaType: string;
  mediaUrl: string | null;
  caption: string | null;
  durationMs: number | null;
  ctaType: string;
  ctaTarget: string | null;
  /** Catalog-resolved public path for product CTA (never a bare Guid). */
  ctaHref?: string | null;
}

export interface PublicStoryCard {
  storyId: string;
  title: string;
  coverMediaUrl: string | null;
  isVideo: boolean;
  displayOrder: number;
  ctaType: string;
  ctaTarget: string | null;
  items: PublicStoryItem[];
  sellerPartyId?: string | null;
  shopDisplayName?: string | null;
  shopPublicId?: string | null;
  ctaHref?: string | null;
  /** Publication window end from the owning Story; null when the window has no end. */
  endAt?: string | null;
  /** Explicit cover kind from the owning Media asset; null when the owner did not answer. */
  coverIsVideo?: boolean | null;
  /** Store-preview fill only — never persisted / never published. */
  previewFake?: boolean;
  /** In-memory PreviewFake source marker — never persisted / never shown as jargon in UI. */
  previewSource?: "PreviewFake";
}

export interface AdminStoryItem {
  storyItemId: string;
  displayOrder: number;
  mediaType: string;
  mediaAssetId: string | null;
  mediaUrl: string | null;
  caption: string | null;
  durationMs: number | null;
  ctaType: string;
  ctaTarget: string | null;
  /** Owning product title for product CTA when Catalog resolved it; null = unavailable. */
  ctaProductTitle?: string | null;
  ctaHref?: string | null;
  createdAt: string;
  updatedAt: string;
}

export interface AdminStorySnapshot {
  storyId: string;
  tenantId: string;
  origin: string;
  reviewStatus: string;
  sellerPartyId: string | null;
  rejectionReason: string | null;
  submittedAt: string | null;
  reviewedAt: string | null;
  submittedByActorUserId: string | null;
  reviewedByActorUserId: string | null;
  locale: string | null;
  market: string | null;
  title: string;
  coverMediaAssetId: string | null;
  coverMediaUrl: string | null;
  displayOrder: number;
  startAt: string | null;
  endAt: string | null;
  status: string;
  ctaType: string;
  ctaTarget: string | null;
  versionToken: number;
  createdAt: string;
  updatedAt: string;
  items: AdminStoryItem[];
  /** False when the server response omitted `items`; an empty array alone does not prove deletion. */
  itemsPresent?: boolean;
  id: string;
  createdByActorUserId: string | null;
  shopDisplayName: string | null;
  contentReady: boolean;
  effectivelyPublic: boolean;
  actionCodes: string[];
}

const STORY_STATUS_NAMES: Record<number, string> = {
  0: "Draft",
  1: "Scheduled",
  2: "Active",
  3: "Expired",
  4: "Disabled",
};

const STORY_ORIGIN_NAMES: Record<number, string> = {
  0: "Admin",
  1: "Seller",
};

const STORY_REVIEW_STATUS_NAMES: Record<number, string> = {
  0: "None",
  1: "Submitted",
  2: "Approved",
  3: "Rejected",
};

export function recordOf(value: unknown): Record<string, unknown> | null {
  return value && typeof value === "object" ? (value as Record<string, unknown>) : null;
}

export function prop(item: Record<string, unknown>, camel: string, pascal: string): unknown {
  return item[camel] ?? item[pascal];
}

export function text(value: unknown, fallback = ""): string {
  return value == null ? fallback : String(value);
}

export function nullableText(value: unknown): string | null {
  if (value == null || value === "") return null;
  return String(value);
}

function numberOrNull(value: unknown): number | null {
  if (value == null || value === "") return null;
  const n = Number(value);
  return Number.isFinite(n) ? n : null;
}

function enumNameOf(value: unknown, names: Record<number, string>, fallback: string): string {
  if (typeof value === "number" && names[value]) return names[value]!;
  if (typeof value === "string" && value.trim()) {
    const asNum = Number(value);
    if (Number.isInteger(asNum) && names[asNum]) return names[asNum]!;
    return value;
  }
  return fallback;
}

function statusOf(value: unknown): string {
  return enumNameOf(value, STORY_STATUS_NAMES, "Draft");
}

function originOf(value: unknown): string {
  return enumNameOf(value, STORY_ORIGIN_NAMES, "Admin");
}

function reviewStatusOf(value: unknown): string {
  return enumNameOf(value, STORY_REVIEW_STATUS_NAMES, "None");
}

export function mapPublicStoryItem(value: unknown): PublicStoryItem | null {
  const item = recordOf(value);
  if (!item) return null;
  const storyItemId = text(prop(item, "storyItemId", "StoryItemId"));
  if (!storyItemId) return null;
  return {
    storyItemId,
    mediaType: text(prop(item, "mediaType", "MediaType"), "image"),
    mediaUrl: nullableText(prop(item, "mediaUrl", "MediaUrl")),
    caption: nullableText(prop(item, "caption", "Caption")),
    durationMs: numberOrNull(prop(item, "durationMs", "DurationMs")),
    ctaType: text(prop(item, "ctaType", "CtaType"), "none"),
    ctaTarget: nullableText(prop(item, "ctaTarget", "CtaTarget")),
    ctaHref: nullableText(prop(item, "ctaHref", "CtaHref")),
  };
}

export function mapPublicStory(value: unknown): PublicStoryCard | null {
  const item = recordOf(value);
  if (!item) return null;
  const storyId = text(prop(item, "storyId", "StoryId"));
  if (!storyId) return null;
  const itemsRaw = prop(item, "items", "Items");
  const items = Array.isArray(itemsRaw)
    ? itemsRaw.map(mapPublicStoryItem).filter((row): row is PublicStoryItem => row !== null)
    : [];
  const coverIsVideo = prop(item, "coverIsVideo", "CoverIsVideo");
  return {
    storyId,
    title: text(prop(item, "title", "Title")),
    coverMediaUrl: nullableText(prop(item, "coverMediaUrl", "CoverMediaUrl")),
    isVideo: Boolean(prop(item, "isVideo", "IsVideo")),
    displayOrder: Number(prop(item, "displayOrder", "DisplayOrder") ?? 0) || 0,
    ctaType: text(prop(item, "ctaType", "CtaType"), "none"),
    ctaTarget: nullableText(prop(item, "ctaTarget", "CtaTarget")),
    items,
    sellerPartyId: nullableText(prop(item, "sellerPartyId", "SellerPartyId")),
    shopDisplayName: nullableText(prop(item, "shopDisplayName", "ShopDisplayName")),
    shopPublicId: nullableText(prop(item, "shopPublicId", "ShopPublicId")),
    ctaHref: nullableText(prop(item, "ctaHref", "CtaHref")),
    endAt: nullableText(prop(item, "endAt", "EndAt")),
    coverIsVideo: typeof coverIsVideo === "boolean" ? coverIsVideo : null,
  };
}

export function mapAdminStoryItem(value: unknown): AdminStoryItem | null {
  const item = recordOf(value);
  if (!item) return null;
  const storyItemId = text(prop(item, "storyItemId", "StoryItemId"));
  if (!storyItemId) return null;
  return {
    storyItemId,
    displayOrder: Number(prop(item, "displayOrder", "DisplayOrder") ?? 0) || 0,
    mediaType: text(prop(item, "mediaType", "MediaType"), "image"),
    mediaAssetId: nullableText(prop(item, "mediaAssetId", "MediaAssetId")),
    mediaUrl: nullableText(prop(item, "mediaUrl", "MediaUrl")),
    caption: nullableText(prop(item, "caption", "Caption")),
    durationMs: numberOrNull(prop(item, "durationMs", "DurationMs")),
    ctaType: text(prop(item, "ctaType", "CtaType"), "none"),
    ctaTarget: nullableText(prop(item, "ctaTarget", "CtaTarget")),
    ctaProductTitle: nullableText(prop(item, "ctaProductTitle", "CtaProductTitle")),
    ctaHref: nullableText(prop(item, "ctaHref", "CtaHref")),
    createdAt: text(prop(item, "createdAt", "CreatedAt")),
    updatedAt: text(prop(item, "updatedAt", "UpdatedAt")),
  };
}

export function mapAdminStory(value: unknown): AdminStorySnapshot | null {
  const item = recordOf(value);
  if (!item) return null;
  const storyId = text(prop(item, "storyId", "StoryId"));
  if (!storyId) return null;
  const itemsRaw = prop(item, "items", "Items");
  const items = Array.isArray(itemsRaw)
    ? itemsRaw.map(mapAdminStoryItem).filter((row): row is AdminStoryItem => row !== null)
    : [];
  return {
    storyId,
    tenantId: text(prop(item, "tenantId", "TenantId")),
    origin: originOf(prop(item, "origin", "Origin")),
    reviewStatus: reviewStatusOf(prop(item, "reviewStatus", "ReviewStatus")),
    sellerPartyId: nullableText(prop(item, "sellerPartyId", "SellerPartyId")),
    rejectionReason: nullableText(prop(item, "rejectionReason", "RejectionReason")),
    submittedAt: nullableText(prop(item, "submittedAt", "SubmittedAt")),
    reviewedAt: nullableText(prop(item, "reviewedAt", "ReviewedAt")),
    submittedByActorUserId: nullableText(prop(item, "submittedByActorUserId", "SubmittedByActorUserId")),
    reviewedByActorUserId: nullableText(prop(item, "reviewedByActorUserId", "ReviewedByActorUserId")),
    locale: nullableText(prop(item, "locale", "Locale")),
    market: nullableText(prop(item, "market", "Market")),
    title: text(prop(item, "title", "Title")),
    coverMediaAssetId: nullableText(prop(item, "coverMediaAssetId", "CoverMediaAssetId")),
    coverMediaUrl: nullableText(prop(item, "coverMediaUrl", "CoverMediaUrl")),
    displayOrder: Number(prop(item, "displayOrder", "DisplayOrder") ?? 0) || 0,
    startAt: nullableText(prop(item, "startAt", "StartAt")),
    endAt: nullableText(prop(item, "endAt", "EndAt")),
    status: statusOf(prop(item, "status", "Status")),
    ctaType: text(prop(item, "ctaType", "CtaType"), "none"),
    ctaTarget: nullableText(prop(item, "ctaTarget", "CtaTarget")),
    versionToken: Number(prop(item, "versionToken", "VersionToken") ?? 0) || 0,
    createdAt: text(prop(item, "createdAt", "CreatedAt")),
    updatedAt: text(prop(item, "updatedAt", "UpdatedAt")),
    items,
    itemsPresent: Array.isArray(itemsRaw),
    id: storyId,
    createdByActorUserId: nullableText(prop(item, "createdByActorUserId", "CreatedByActorUserId")),
    shopDisplayName: nullableText(prop(item, "shopDisplayName", "ShopDisplayName")),
    contentReady: Boolean(prop(item, "contentReady", "ContentReady")),
    effectivelyPublic: Boolean(prop(item, "effectivelyPublic", "EffectivelyPublic")),
    actionCodes: (() => {
      const raw = prop(item, "actionCodes", "ActionCodes");
      return Array.isArray(raw) ? raw.map((code) => String(code)) : [];
    })(),
  };
}
