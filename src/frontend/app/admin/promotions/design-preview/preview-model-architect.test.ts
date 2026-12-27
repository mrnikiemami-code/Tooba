import assert from "node:assert/strict";
import test from "node:test";
import { previewHasRuleWithoutBenefits } from "../../../../features/admin-promotions/approved/preview-model-rules.ts";
import { previewCart, previewTemplateSeed } from "./preview-fixtures.ts";
import { previewCartFacts, previewCloneCampaign, previewEvaluateTree, previewNewGroup, previewNewPredicate, previewScopeFromSelector, previewSimulate, previewSimulationIsConsistent, PREVIEW_FULL_PLATFORM_FUNDING, PREVIEW_FULL_SELLER_FUNDING, type PreviewCampaign, type PreviewReward } from "./preview-model.ts";
const cart = () => previewCart("cart-single");
function active(): PreviewCampaign { return {...previewTemplateSeed("P01","architect-fixture")!, status:"active", stacking:"stackable"}; }
test("architect: Unknown reaches the actual payable calculation, not just badge",()=>{
 const c=active(); const known=previewSimulate({campaigns:[c],cart:cart(),couponCode:null});
 assert.equal(known.order.lineDiscountMinor,490000);
 const unknown=previewSimulate({campaigns:[c],cart:cart(),couponCode:null,unknownFields:["offerId"]});
 assert.equal(unknown.order.lineDiscountMinor,0);assert.equal(unknown.fired.length,0);
});
test("architect: invalid child inside NOT cannot grant",()=>{
 const invalid=previewNewGroup("empty");
 const tree=previewNewGroup("neg","not",[invalid]);
 assert.equal(previewEvaluateTree(tree,previewCartFacts(cart(),null)).matched,false);
});
test("architect: explicit exclusions are enforced in simulation",()=>{
 const c=active();c.benefitScope=previewScopeFromSelector({kind:"all"},["offer-1"]);
 assert.equal(previewSimulate({campaigns:[c],cart:cart(),couponCode:null}).order.lineDiscountMinor,0);
});
test("architect: separate per-tier funding is used for monetary benefits",()=>{
 const c=active(); const input=cart(); input.lines=[{...input.lines[0]!,unitPriceMinor:100000,quantity:35}];
 c.rewards=[{id:"tier",kind:"quantity-tier",target:{kind:"all"},funding:PREVIEW_FULL_PLATFORM_FUNDING,tiers:[{id:"30-40",minQuantity:30,maxQuantity:40,minSubtotalMinor:null,maxSubtotalMinor:null,includeMax:true,percentageBps:null,fixedAmountMinor:null,benefits:[{kind:"percentage",percentageBps:1000,amountMinor:null,giftOfferId:null,giftQty:null,funding:PREVIEW_FULL_SELLER_FUNDING},{kind:"percentage",percentageBps:1000,amountMinor:null,giftOfferId:null,giftQty:null,funding:PREVIEW_FULL_PLATFORM_FUNDING}]}]} as PreviewReward];
 const r=previewSimulate({campaigns:[c],cart:input,couponCode:null});
 assert.equal(r.order.lineDiscountMinor,700000);assert.equal(r.funding.sellerMinor,350000);assert.equal(r.funding.platformMinor,350000);assert.ok(previewSimulationIsConsistent(r));
});
test("architect: clone scope selector does not alias original",()=>{
 const c=active(); c.benefitScope=previewScopeFromSelector({kind:"offer",ids:["offer-1"]});const copy=previewCloneCampaign(c);
 if(copy.benefitScope?.selector.kind!=="offer"||c.benefitScope.selector.kind!=="offer")throw Error("fixture");
 copy.benefitScope.selector.ids.push("offer-2");assert.deepEqual(c.benefitScope.selector.ids,["offer-1"]);
});
test("architect: stacked line benefits cannot exceed paid base",()=>{
 const c=active();c.rewards=[1,2].map(i=>({id:"r"+i,kind:"line-percentage",percentageBps:10000,capMinor:null,target:{kind:"all"},funding:PREVIEW_FULL_PLATFORM_FUNDING}));
 const r=previewSimulate({campaigns:[c],cart:cart(),couponCode:null});
 assert.equal(r.order.lineDiscountMinor,r.order.subtotalMinor);assert.equal(r.funding.benefitMinor,r.order.subtotalMinor);assert.ok(previewSimulationIsConsistent(r));
});

test("architect: overlapping tiers fail closed",()=>{
 const c=active();const input=cart();input.lines=[{...input.lines[0]!,quantity:35,unitPriceMinor:100000}];
 const row={minQuantity:10,maxQuantity:40,minSubtotalMinor:null,maxSubtotalMinor:null,includeMax:true,percentageBps:1000,fixedAmountMinor:null};
 c.rewards=[{id:"tier",kind:"quantity-tier",target:{kind:"all"},funding:PREVIEW_FULL_PLATFORM_FUNDING,tiers:[{...row,id:"a"},{...row,id:"b",minQuantity:30}]}];
 assert.equal(previewSimulate({campaigns:[c],cart:input,couponCode:null}).order.lineDiscountMinor,0);
});

test("basic: non-matching campaign currency cannot grant a discount on IRR fixtures",()=>{
 const c=active();c.currencyCode="USD";const r=previewSimulate({campaigns:[c],cart:cart(),couponCode:null});assert.equal(r.order.lineDiscountMinor,0);assert.equal(r.fired.length,0);
});
test("basic: owner authority intersects scope without rewriting it",()=>{
 const c=active();c.ownerSellerId="seller-2";const before=JSON.stringify(c.scope);const r=previewSimulate({campaigns:[c],cart:cart(),couponCode:null});assert.equal(r.order.lineDiscountMinor,0);assert.equal(JSON.stringify(c.scope),before);
});

test("save/review gate detects absent benefits in legacy and every explicit rule", () => {
 const c = active();
 const legacy = {...c, rules: undefined};
 assert.equal(previewHasRuleWithoutBenefits({...legacy, rewards: []}), true);
 assert.equal(previewHasRuleWithoutBenefits(legacy), false);
 const rule = {id: "rule-1", condition: c.condition, rewards: c.rewards};
 assert.equal(previewHasRuleWithoutBenefits({...c, rules: []}), true);
 assert.equal(previewHasRuleWithoutBenefits({...c, rules: [rule]}), false);
 assert.equal(previewHasRuleWithoutBenefits({...c, rules: [rule, {...rule, id: "rule-2", rewards: []}]}), true);
});
