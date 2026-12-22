import assert from "node:assert/strict";
import test from "node:test";
import { readFileSync } from "node:fs";
import { parseRegistryLanguages, resolveRegistryLanguage, renderingFallback, resolveRegistryFixtureLabel } from "./registry-locale-model.ts";
import { registryPanelSwitchPath } from "./routing.ts";

const rows = [
  { code: "fa-IR", urlPrefix: "persian", culture: "fa-IR", direction: "RTL", calendarDisplay: "Jalali", isActive: true, isDefault: true, nativeName: "فارسی" },
  { code: "tr-TR", urlPrefix: "turkish", culture: "tr-TR", direction: "LTR", calendarDisplay: "Gregorian", isActive: true, isDefault: false, nativeName: "Türkçe" },
  { code: "en-US", urlPrefix: "english", culture: "en-US", direction: "LTR", calendarDisplay: "Gregorian", isActive: false, isDefault: false },
];
test("registry—not two-letter guesses—owns enabled locale, prefix, direction and calendar", () => {
  const active = parseRegistryLanguages(rows);
  assert.equal(active.length, 2);
  assert.equal(resolveRegistryLanguage(active, "turkish")?.culture, "tr-TR");
  assert.equal(resolveRegistryLanguage(active, "turkish")?.direction, "ltr");
  assert.equal(resolveRegistryLanguage(active, "english")?.urlPrefix, "persian");
  assert.equal(resolveRegistryLanguage(active, "tr")?.calendar, "jalali");
  assert.equal(resolveRegistryLanguage([], "persian"), null);
  assert.equal(renderingFallback("fa").active, false);
});
test("malformed active registry rows do not become enabled fake languages", () => {
  assert.throws(() => parseRegistryLanguages([{ ...rows[0], culture: "" }]));
  assert.throws(() => parseRegistryLanguages([rows[0], { ...rows[1], urlPrefix: "persian" }]));
});

test("panel language switching preserves offer identity, seller context and tab", () => {
  assert.equal(registryPanelSwitchPath("turkish", "/persian/vendor-panel/products/abc", "?sellerPartyId=seller-a&tab=pricing", "#price"),
    "/turkish/vendor-panel/products/abc?sellerPartyId=seller-a&tab=pricing#price");
  assert.equal(registryPanelSwitchPath("english", "/admin/offers/new", "?tab=inventory"),
    "/english/admin/offers/new?tab=inventory");
  assert.equal(registryPanelSwitchPath("english", "/products/abc"), null);
  assert.equal(registryPanelSwitchPath("../bad", "/admin/offers"), null);
});

test("active registry exposes owner language identity without inventing one for fallback", () => {
  const active = parseRegistryLanguages([{ ...rows[0], languageId: "lang-fa" }, { ...rows[1], languageId: "lang-tr" }]);
  assert.equal(resolveRegistryLanguage(active, "turkish")?.languageId, "lang-tr");
  assert.equal(renderingFallback("fa").languageId, undefined);
});


test("promotion sample labels use arbitrary registry identities for ten languages without a two-language branch", () => {
  const cultures = ["fa-IR","en-US","ru-RU","tr-TR","de-DE","ar-SA","fr-FR","es-ES","ja-JP","hi-IN"];
  const languages = parseRegistryLanguages(cultures.map((culture,index)=>({
    code:culture,culture,urlPrefix:"locale-"+index,languageId:"owner-id-"+index,
    direction:index===0||index===5?"RTL":"LTR",calendarDisplay:index===0?"Jalali":"Gregorian",
    isActive:true,isDefault:index===1,
  })));
  const labels=Object.fromEntries(languages.map((row,index)=>[row.languageId!, "translated-"+index]));
  for (let index=0;index<languages.length;index++) {
    const locale=languages[index]!;
    assert.equal(resolveRegistryFixtureLabel(labels,{locale,languages},"missing"),"translated-"+index);
  }
  // Missing identity is valid during rendering; sample aliases do not create a registry ID.
  const fallback=renderingFallback("fa");
  assert.equal(resolveRegistryFixtureLabel({"lang-fa":"sample-fa","lang-en":"sample-en"},{locale:fallback,languages},"missing"),"sample-fa");
  assert.equal(fallback.languageId,undefined);
  const nonTranslated=languages[5]!;
  assert.equal(resolveRegistryFixtureLabel({"owner-id-1":"default"},{locale:nonTranslated,languages},"missing"),"default");
  assert.equal(resolveRegistryFixtureLabel({"lang-en":"sample-en"},{locale:nonTranslated,languages},"missing"),"sample-en");
  assert.equal(resolveRegistryFixtureLabel({}, {locale:nonTranslated,languages},"missing"),"missing");
  assert.equal(nonTranslated.direction,"rtl");
});

test("promotion benefit source guard: sample label resolution stays in the central registry helper", () => {
  const files = [
    "preview-set-price-fields.tsx", "preview-benefit-targets.tsx", "preview-benefit-type-editor.tsx",
    "preview-benefits-workspace.tsx", "preview-tier-benefit-editor.tsx", "preview-benefit-fields.tsx",
  ];
  for (const file of files) {
    const source=readFileSync(new URL("../../app/admin/promotions/design-preview/"+file,import.meta.url),"utf8");
    assert.match(source,/resolveRegistryFixtureLabel\(/,file+" must use the shared label resolver");
    assert.doesNotMatch(source,/\blabels\s*(?:\?\.)?\s*\[/,file+" must not index translated labels directly");
    assert.doesNotMatch(source,/\.startsWith\(\s*["'](?:fa|en)["']\s*\)|\b(?:locale|culture|language)\s*===?\s*["'](?:fa|en)["']/,file+" must not infer language from a binary branch");
    assert.doesNotMatch(source,/\blanguageId\s*\?\?\s*\(/,file+" must not invent language identities");
  }
});

test("SetPrice authoring keeps rejection copy central and language-neutral", () => {
  const dir = "../../app/admin/promotions/design-preview/";
  const fields = readFileSync(new URL(dir + "preview-set-price-fields.tsx", import.meta.url), "utf8");
  const model = readFileSync(new URL(dir + "preview-model-set-price.ts", import.meta.url), "utf8");
  for (const key of ["spOfferIdentityInvalid", "spCampaignCurrencyMissing", "spBundleUnsupported", "spBundleSellerScope", "spBundleCurrencyMismatch", "spOfferIneligible", "spMatchingChanged", "spSelectionStale", "spSelectionRequired", "spSelectionSessionLost", "spRevisionConflict", "spSelectionError"]) {
    assert.match(fields, new RegExp(key), "rejection copy must come from the central dictionary: " + key);
  }
  // Persian/Arabic digit literals used for numeric normalization are not copy.
  assert.doesNotMatch(fields, /["'](?![۰-۹٠-٩])[آ-یءأؤإئ]{4,}/, "no hardcoded Persian copy in SetPrice fields");
  assert.doesNotMatch(fields, /\b(?:locale|culture)\s*===?\s*["'](?:fa|en|ru)["']/, "no binary language branches in SetPrice fields");
  assert.doesNotMatch(model, /\blanguageId\b|\.culture\b|\.direction\b/, "SetPrice math stays language-neutral");
  const featureFiles = ["benefit-offer-selection-api.ts", "benefit-offer-selection-adapter.ts", "benefit-offer-selection-scope.ts"];
  for (const name of featureFiles) {
    const source = readFileSync(new URL("../../features/admin-promotions/api/" + name, import.meta.url), "utf8");
    assert.doesNotMatch(source, /\b(?:locale|culture|language)\s*===?\s*["'](?:fa|en|ru)["']/, name + " must not infer language from a binary branch");
    assert.doesNotMatch(source, /\blanguageId\s*(?:\]|\?\?)/, name + " must not index or invent language identities");
    assert.doesNotMatch(source, /["'](?![۰-۹٠-٩])[آ-یءأؤإئ]{4,}/, name + " must not hardcode Persian copy");
  }
});

test("one additional translation pack is used by every promotion catalog, without changing the registry or components", async () => {
  const { promotionLanguagePacks } = await import("./promotion-language-packs.ts");
  const { promotionCustomerMessagesFor } = await import("./promotion-customer-messages.ts");
  const { promotionEconomicMessagesFor } = await import("./promotion-economic-messages.ts");
  const { promotionLimitsFormMessagesFor } = await import("./promotion-limits-form-messages.ts");
  const { promotionPreviewMessagesFor } = await import("./promotion-preview-messages.ts");
  const { promotionPreviewLegacyMessagesFor } = await import("./promotion-preview-legacy-messages.ts");
  const { promotionSimulatorMessagesFor } = await import("./promotion-simulator-messages.ts");
  const { promotionReferenceMessagesFor } = await import("./messages.ts");
  const { partnerReferenceMessagesFor, contractOptionLabel, contractBlockerLabel } = await import("./partner-reference-messages.ts");
  const { sellerParticipationMessagesFor } = await import("./seller-participation-messages.ts");
  const { promotionPreviewOwnerText } = await import("./promotion-preview-owner-messages.ts");
  const catalogs = {
    customer: promotionCustomerMessagesFor, economic: promotionEconomicMessagesFor,
    limits: promotionLimitsFormMessagesFor, preview: promotionPreviewMessagesFor,
    legacy: promotionPreviewLegacyMessagesFor, simulator: promotionSimulatorMessagesFor,
    reference: promotionReferenceMessagesFor, partner: partnerReferenceMessagesFor,
    participation: sellerParticipationMessagesFor,
  };
  const pack: Record<string, Record<string, string>> = {};
  for (const [namespace, get] of Object.entries(catalogs)) {
    const [key, text] = Object.entries(get("en-US"))[0]!;
    pack[namespace] = { [key]: "Test: " + text };
  }
  pack.owner = { conditionType: "Testbedingung" };
  pack.options = { gift_product: "Testgeschenk" };
  pack.blockers = { "GATE-CHOOSE-N": "Testblockade" };
  // In-memory test data only; neither the language registry nor a production translation is changed.
  assert.equal(Reflect.set(promotionLanguagePacks, "de", pack), true);
  try {
    const [locale] = parseRegistryLanguages([{ code: "de-DE", culture: "de-DE", urlPrefix: "german",
      direction: "ltr", calendarDisplay: "gregorian", isActive: true, isDefault: true }]);
    for (const [namespace, get] of Object.entries(catalogs)) {
      const [key, value] = Object.entries(pack[namespace]!)[0]!;
      assert.equal((get(locale!.culture) as Record<string, string>)[key], value, namespace);
      assert.equal(Object.keys(get(locale!.culture)).length, Object.keys(get("en-US")).length);
      assert.equal(get(locale!.culture), get(locale!.culture), namespace + ": stable object identity");
    }
    assert.equal(promotionPreviewOwnerText(locale!.culture, "conditionType"), "Testbedingung");
    assert.equal(contractOptionLabel(locale!.culture, "gift_product"), "Testgeschenk");
    assert.equal(contractBlockerLabel(locale!.culture, "GATE-CHOOSE-N"), "Testblockade");
    assert.equal(locale!.urlPrefix, "german");
    assert.equal(locale!.direction, "ltr");
    assert.equal(locale!.culture, "de-DE");
    assert.equal(promotionCustomerMessagesFor("ru-RU").selectionCount, "Выбрано клиентов: {value}");
    assert.equal(promotionReferenceMessagesFor("ru-RU").refColumn, "Название / код");
    assert.equal(promotionCustomerMessagesFor("de-DE").selectionCount, promotionCustomerMessagesFor("en-US").selectionCount);
    pack.customer!.selectionCount = "No placeholder";
    assert.equal(promotionCustomerMessagesFor("de-DE").selectionCount, promotionCustomerMessagesFor("en-US").selectionCount);
  } finally {
    Reflect.deleteProperty(promotionLanguagePacks, "de");
  }
});

test("currency and weekday labels follow the selected culture without changing wire identities", async () => {
  const { promotionCurrencyReferenceLabel, promotionWeekdayReferences } = await import("./promotion-resource-resolver.ts");
  const row = { code: "USD", englishName: "US dollar", nativeName: "دلار آمریکا" };
  assert.equal(promotionCurrencyReferenceLabel("fa-IR", row), row.nativeName);
  assert.equal(promotionCurrencyReferenceLabel("en-US", row), row.englishName);
  assert.equal(promotionCurrencyReferenceLabel("de-DE", row), new Intl.DisplayNames("de-DE", { type: "currency" }).of("USD"));
  assert.equal(promotionWeekdayReferences("fa-IR")[0]?.id, "sat");
  assert.equal(promotionWeekdayReferences("en-US")[0]?.id, "mon");
  const arabic = promotionWeekdayReferences("ar-SA");
  assert.equal(new Set(arabic.map(item => item.id)).size, 7);
  assert.equal(arabic.find(item => item.id === "mon")?.label, new Intl.DateTimeFormat("ar-SA", { weekday: "long", timeZone: "UTC" }).format(Date.UTC(2024,0,1)));
});
