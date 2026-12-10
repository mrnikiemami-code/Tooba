import assert from "node:assert/strict";
import test from "node:test";
import { ownerNewCondition, ownerNewPredicate, ownerNewSelectorLeaf } from "./preview-owner-conditions.ts";
import { previewAlignConditionCurrency, previewAlignSelectorCurrency, previewConditionCurrencyMismatch, previewConditionUsesCurrency, previewNewConditionInCurrency, previewOwnerCurrencyMismatch, previewSelectorCurrencyMismatch } from "./preview-currency-model.ts";

test("currency condition inherits one exact campaign currency",()=>{
  const value=previewNewConditionInCurrency("currency","IRR");
  assert.equal(value.operator,"eq");
  assert.deepEqual(value.refs.map(row=>row.id),["IRR"]);
  assert.equal(previewOwnerCurrencyMismatch(value,"USD"),true);
  assert.equal(previewOwnerCurrencyMismatch(value,"IRR"),false);
});
test("currency alignment clears incompatible monetary thresholds but preserves same-currency values",()=>{
  const value={...previewNewConditionInCurrency("cartAmount","USD"),from:"100",to:"200"};
  assert.equal(previewAlignConditionCurrency(value,"USD").from,"100");
  assert.equal(previewAlignConditionCurrency(value,"IRR").from,"");
  assert.equal(previewAlignConditionCurrency(value,"IRR").currency?.id,"IRR");
});
test("nested sale price and currency filters inherit currency",()=>{
  const price={...previewAlignSelectorCurrency(ownerNewSelectorLeaf("salePrice"),"USD"),from:"100"};
  assert.equal(previewSelectorCurrencyMismatch(price,"IRR"),true);
  assert.equal(previewAlignSelectorCurrency(price,"IRR").from,"");
  const filter=previewAlignSelectorCurrency(ownerNewSelectorLeaf("currency"),"IRR");
  assert.equal(previewSelectorCurrencyMismatch(filter,"IRR"),false);
});
test("legacy conflicts are detected; unrelated conditions do not lock currency",()=>{
  const predicate={...ownerNewPredicate("currency","p"),ownerCondition:previewNewConditionInCurrency("currency","USD")};
  assert.equal(previewConditionCurrencyMismatch(predicate,"IRR"),true);
  assert.equal(previewConditionUsesCurrency(predicate),true);
  assert.equal(previewConditionUsesCurrency({...ownerNewPredicate("brand","b"),ownerCondition:ownerNewCondition("brand")}),false);
});
