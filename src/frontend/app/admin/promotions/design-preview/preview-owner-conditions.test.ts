import assert from "node:assert/strict";
import test from "node:test";
import { OWNER_CONDITIONS, ownerNewCondition, ownerConditionValid, ownerNewPredicate, ownerNumericValid, ownerNewSelectorLeaf, ownerConditionClone } from "./preview-owner-conditions.ts";
import { previewNewGroup, previewTreeIssues, previewTreeStats } from "./preview-model-conditions.ts";
import { previewEvaluateTree } from "./preview-model-eval.ts";
import { previewNeutralFacts } from "./preview-model-cart.ts";

const ref = { id: "internal-id", label: "Readable name", source: "reference" as const };
test("owner registry is exactly 19 unique families", () => {
  assert.equal(OWNER_CONDITIONS.length, 19);
  assert.equal(new Set(OWNER_CONDITIONS.map(row => row[0])).size, 19);
});
test("exact decimal comparison, range and integer checks", () => {
  assert.equal(ownerNumericValid("between", "9007199254740993.01", "9007199254740993.00"), false);
  assert.equal(ownerNumericValid("between", "01.20", "1.2"), true);
  assert.equal(ownerNumericValid("gte", "1.2", "", true), false);
  assert.equal(ownerNumericValid("between", "30", ""), false);
});
test("selection, seller scope, history and clock validation", () => {
  const variant = ownerNewCondition("variant");
  assert.equal(ownerConditionValid(variant), false);
  variant.refs = [ref]; assert.equal(ownerConditionValid(variant), true);
  variant.refs.push({...ref,id:"two"}); assert.equal(ownerConditionValid(variant), false);
  variant.operator = "any"; assert.equal(ownerConditionValid(variant), true);
  const first = ownerNewCondition("firstPurchase");
  first.scope = "seller"; assert.equal(ownerConditionValid(first), false);
  first.seller = ref; assert.equal(ownerConditionValid(first), true);
  const history = ownerNewCondition("historyAmount");
  history.currency = ref; history.from = "20.15"; history.history = "dates";
  history.dateFrom = "2026-02-30"; history.dateTo = "2026-03-10";
  assert.equal(ownerConditionValid(history), false);
  history.dateFrom = "2026-02-28"; assert.equal(ownerConditionValid(history), true);
  const clock = ownerNewCondition("clock"); clock.startTime = "22:00"; clock.endTime = "02:00";
  assert.equal(ownerConditionValid(clock), true);
});
test("dynamic selection is typed, unary NOT, bounded and independently cloned", () => {
  const predicate = ownerNewPredicate("offer", "p");
  const value = predicate.ownerCondition!;
  value.mode = "dynamic";
  const product = ownerNewSelectorLeaf("product"); product.refs = [ref];
  value.selector.children = [product];
  assert.equal(ownerConditionValid(value), true);
  assert.equal(previewTreeStats(previewNewGroup("g", "all", [predicate])).nodeCount, 4);
  const clone = ownerConditionClone(value); clone.selector.children = [];
  assert.equal(value.selector.children.length, 1);
  value.selector.operator = "not"; value.selector.children.push(product);
  assert.equal(ownerConditionValid(value), false);
});
test("new authoring cannot accidentally grant a legacy simulated discount through NOT", () => {
  const predicate = ownerNewPredicate("firstPurchase", "p");
  const tree = previewNewGroup("g", "not", [predicate]);
  assert.equal(previewTreeIssues(tree).length, 0);
  assert.equal(previewEvaluateTree(tree, previewNeutralFacts()).truth, "unknown");
  assert.equal(previewEvaluateTree(tree, previewNeutralFacts()).matched, false);
});

test("all owner condition types enforce their required authoring fields",()=>{
  for(const [type] of OWNER_CONDITIONS){
    const v=ownerNewCondition(type);
    assert.equal(ownerConditionValid(v),type==="firstPurchase",type);
    if(type==="clock"){v.startTime="08:00";v.endTime="12:00";}
    else if(type!=="firstPurchase"){v.refs=[ref];v.from="30";v.currency=ref;}
    assert.equal(ownerConditionValid(v),true,type);
  }
});
test("dynamic attribute requires canonical definition, reference product and value",()=>{
  const v=ownerNewCondition("variant");v.mode="dynamic";
  const leaf=ownerNewSelectorLeaf("attribute");leaf.refs=[ref];v.selector.children=[leaf];
  assert.equal(ownerConditionValid(v),false);
  leaf.attributeSourceProduct=ref;leaf.attributeDefinition={...ref,id:"definition"};
  assert.equal(ownerConditionValid(v),true);
});

test("sample references are limited to the local Offer design preview; unavailable references remain invalid",()=>{
  const sample={...ref,source:"sample" as const};
  const unavailable={...ref,source:"unavailable" as const};
  const brand=ownerNewCondition("brand");brand.refs=[sample];
  assert.equal(ownerConditionValid(brand),false);
  const market=ownerNewCondition("market");market.refs=[unavailable];
  assert.equal(ownerConditionValid(market),false);
  market.refs=[{id:"IR",label:"IR",source:"reference"}];
  assert.equal(ownerConditionValid(market),true);

  const offerDirect=ownerNewCondition("offer");offerDirect.refs=[sample];
  assert.equal(ownerConditionValid(offerDirect),true);
  offerDirect.refs=[unavailable];
  assert.equal(ownerConditionValid(offerDirect),false);

  const offerDynamic=ownerNewCondition("offer");offerDynamic.mode="dynamic";
  const marketLeaf=ownerNewSelectorLeaf("market");marketLeaf.refs=[sample];
  offerDynamic.selector.children=[marketLeaf];
  assert.equal(ownerConditionValid(offerDynamic),true);
  marketLeaf.refs=[unavailable];
  assert.equal(ownerConditionValid(offerDynamic),false);

  const variantDynamic=ownerNewCondition("variant");variantDynamic.mode="dynamic";
  const productLeaf=ownerNewSelectorLeaf("product");productLeaf.refs=[sample];
  variantDynamic.selector.children=[productLeaf];
  assert.equal(ownerConditionValid(variantDynamic),false);
});

test("SingleStore context rejects authored seller scope without silently rewriting the rule",()=>{
  const predicate=ownerNewPredicate("firstPurchase","p");predicate.ownerCondition!.scope="seller";predicate.ownerCondition!.seller=ref;
  const tree=previewNewGroup("g","all",[predicate]);
  assert.equal(previewTreeIssues(tree,false).length,0);
  assert.equal(previewTreeIssues(tree,true).length,1);
  assert.equal(predicate.ownerCondition!.scope,"seller");
});
