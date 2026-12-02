import { heroVariantIdFromKey, type HeroSliderVariantId } from "./hero-slider-config.ts";

export function heroLayoutFromVariant(variantKey: string): HeroSliderVariantId {
  return heroVariantIdFromKey(variantKey);
}

export function homeHeroLayoutFromVariant(
  variantKey: string,
): "full-width" | "contained" | "split" | "side-promos" | "editorial" {
  const id = heroVariantIdFromKey(variantKey);
  switch (id) {
    case "shapes":
      return "contained";
    case "diagonal":
      return "side-promos";
    case "split":
      return "split";
    case "editorial":
    case "cinematic":
      return "editorial";
    case "fullscreen":
    default:
      return "full-width";
  }
}

export function storyLayoutFromVariant(variantKey: string): "circle" | "image-circles" | "rounded-cards" | "icon-shortcuts" {
  if (variantKey === "story.image-circles") return "image-circles";
  if (variantKey === "story.rounded-cards") return "rounded-cards";
  if (variantKey === "story.icon-shortcuts") return "icon-shortcuts";
  return "circle";
}

