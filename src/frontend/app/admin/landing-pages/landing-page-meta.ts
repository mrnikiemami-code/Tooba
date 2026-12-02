import type { AdminLandingPage, StorePageType } from "./admin-landing-pages-api.ts";

export type Meta = {
  title: string;
  slug: string;
  locale: string;
  pageType: StorePageType;
  seoTitle: string;
  seoDescription: string;
  robotsIndex: boolean;
  robotsFollow: boolean;
  canonicalUrl: string;
  ogTitle: string;
  ogDescription: string;
  ogImageUrl: string;
  primaryH1: string;
};

export function toMeta(page?: AdminLandingPage | null): Meta {
  return {
    title: page?.title ?? "",
    slug: page?.slug ?? "",
    locale: page?.locale ?? "fa",
    pageType: page?.pageType ?? "Landing",
    seoTitle: page?.seoTitle ?? "",
    seoDescription: page?.seoDescription ?? "",
    robotsIndex: page?.robotsIndex ?? true,
    robotsFollow: page?.robotsFollow ?? true,
    canonicalUrl: page?.canonicalUrl ?? "",
    ogTitle: page?.ogTitle ?? "",
    ogDescription: page?.ogDescription ?? "",
    ogImageUrl: page?.ogImageUrl ?? "",
    primaryH1: page?.primaryH1 ?? "",
  };
}

