/** Keep unknown reference names explicit: identity remains in the selection, never in the display label. */
export function catalogReferenceLabel(value: string | null | undefined, identity: string | null | undefined, unavailable: string): string {
  const label = value?.trim();
  if (!label || label.toLowerCase() === identity?.trim().toLowerCase()
      || /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(label)) return unavailable;
  return label;
}

/** Display the numeric value returned by the owning API without inferring a unit conversion. */
export function catalogReferenceNumber(value: number | null | undefined, culture: string, unavailable: string): string {
  if (value == null || !Number.isFinite(value)) return unavailable;
  return new Intl.NumberFormat(culture, { maximumFractionDigits: 20 }).format(value);
}

/** Compose only valid human-readable member labels; never expose an Offer ID as a name. */
export function catalogComponentName(
  value: { productTitle: string; variantLabel?: string } | undefined, offerId: string, unavailable: string,
): string {
  const title = catalogReferenceLabel(value?.productTitle, offerId, "");
  if (!title) return unavailable;
  const variant = catalogReferenceLabel(value?.variantLabel, undefined, "");
  return variant ? title + " · " + variant : title;
}
