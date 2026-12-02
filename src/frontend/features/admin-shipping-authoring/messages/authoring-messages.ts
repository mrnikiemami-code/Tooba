/**
 * Local interface-locale messages of the shipping authoring general editor (fa/en).
 *
 * Only keys of this feature: no shared dictionary, no backend text and no currency policy is changed.
 * Interface locale and CONTENT language stay independent; content text is always the stored/draft text.
 */
import { fa } from "./authoring-messages.fa.ts";
import { en } from "./authoring-messages.en.ts";

export type AuthoringLocale = "fa" | "en";

export type AuthoringMessageKey = keyof typeof fa;


export type AuthoringMessages = Record<AuthoringMessageKey, string>;

/** Messages of one interface locale (default fa; the two locales are never mixed). */
export function authoringMessages(locale: AuthoringLocale): AuthoringMessages {
  return locale === "en" ? en : fa;
}

/** Safe `{name}` interpolation; an absent value never keeps the raw placeholder. */
export function authoringFormat(template: string, values: Record<string, string | number>): string {
  return template.replace(/\{(\w+)\}/g, (_match, key: string) => {
    const value = values[key];
    return value === undefined || value === null ? "" : String(value);
  });
}
