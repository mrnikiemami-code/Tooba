import { resolveHeroSlideHref, type HeroSlideConfig, type HeroSliderVariantId } from "../../lib/storefront-composition/hero-slider-config.ts";
import { storefrontMediaUrl } from "./storefront-api.ts";

export function slideImageSrc(slide: HeroSlideConfig): string {
  if (slide.mediaAssetId.trim()) return storefrontMediaUrl(slide.mediaAssetId.trim());
  if (slide.imageUrl.trim()) return slide.imageUrl.trim();
  return "";
}

export function slideHref(slide: HeroSlideConfig): string {
  return resolveHeroSlideHref(slide) || slide.href.trim();
}

export function hasConfiguredSlides(config: Record<string, unknown>): boolean {
  return Array.isArray(config.slides) && config.slides.length > 0;
}

export function shellForVariant(variant: HeroSliderVariantId): { shellClass: string; rounded: string } {
  switch (variant) {
    case "shapes":
      return { shellClass: "px-2 sm:px-4 max-w-6xl mx-auto", rounded: "rounded-3xl" };
    case "split":
    case "diagonal":
      return { shellClass: "px-2 sm:px-4", rounded: "rounded-3xl" };
    case "editorial":
    case "cinematic":
    case "fullscreen":
    default:
      return { shellClass: "px-2 sm:px-4", rounded: "rounded-none md:rounded-3xl" };
  }
}

