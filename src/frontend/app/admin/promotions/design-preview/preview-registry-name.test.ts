import assert from "node:assert/strict";
import test from "node:test";
import { parseRegistryLanguages } from "../../../../lib/i18n/registry-locale-model.ts";
import { previewRegistryCampaignName, previewRegistryNamePatch, previewRegistryNameValue } from "./preview-model-language.ts";

const languages=parseRegistryLanguages(["fa-IR","en-US","ru-RU","de-DE","ar-SA","tr-TR","fr-FR","it-IT","es-ES","ja-JP"].map((culture,index)=>({
  languageId:"language-"+index,code:culture,urlPrefix:culture.slice(0,2),culture,direction:index===0||index===4?"rtl":"ltr",calendarDisplay:index===0?"jalali":"gregorian",isActive:true,isDefault:index===0,nativeName:culture,
})));
test("ten registered languages keep independent values, no cross-language fixture fallback",()=>{
  let names:Readonly<Record<string,string>>={"lang-fa":"فارسی","lang-en":"English"};
  assert.equal(previewRegistryNameValue(names,languages[2]!),"");
  assert.equal(previewRegistryNameValue(names,languages[3]!),"");
  for(const [index,row] of languages.entries()) names=previewRegistryNamePatch(names,row,"name-"+index);
  for(const [index,row] of languages.entries()) assert.equal(previewRegistryNameValue(names,row),"name-"+index);
  assert.equal(previewRegistryCampaignName(names,languages[4]!,languages),"name-4");
  names=previewRegistryNamePatch(names,languages[4]!,"");
  assert.equal(previewRegistryNameValue(names,languages[4]!),"");
  assert.equal(previewRegistryCampaignName(names,languages[4]!,languages),"name-0");
});
test("a name only in a newly registered language is still visible",()=>{
  const names=previewRegistryNamePatch({},languages[8]!,"Español");
  assert.equal(previewRegistryCampaignName(names,languages[0]!,languages),"Español");
  assert.equal(previewRegistryNameValue(names,languages[0]!),"");
});
