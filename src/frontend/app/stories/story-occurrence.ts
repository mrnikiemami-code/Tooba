/**
 * Reuse the frozen occurrence for the same reviewed act.
 * Never mint a new key here — callers use newStoryOccurrenceKey() only for a deliberately NEW act.
 */
export function storyOccurrenceKey(existing?: string | null): string {
  const trimmed = existing?.trim();
  if (!trimmed) {
    throw new Error("story.occurrence.required");
  }
  return trimmed;
}

export function newStoryOccurrenceKey(): string {
  return crypto.randomUUID();
}
