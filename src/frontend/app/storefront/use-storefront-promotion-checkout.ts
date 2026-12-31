"use client";

import { useCallback, useEffect, useRef, useState } from "react";
import { CART_CHANGED_EVENT } from "./storefront-cart-api.ts";
import { AUTH_CHANGED_EVENT } from "./storefront-identity-api.ts";
import {
  clearPromotionDraftSession, getPromotionDraftSession, loadStorefrontPromotionCheckoutContext,
  type StorefrontPromotionCheckoutContext,
} from "./storefront-promotion-checkout-context.ts";
import type { StorefrontGiftSelection, StorefrontPromotionQuoteSnapshot } from "./storefront-promotion-quote-api.ts";

export function useStorefrontPromotionContext(cartId: string | null, version?: number) {
  const [context, setContext] = useState<StorefrontPromotionCheckoutContext | null>(null);
  const [failed, setFailed] = useState(false);
  const [revision, setRevision] = useState(0);
  const retry = useCallback(() => { setContext(null); setFailed(false); setRevision(v => v + 1); }, []);
  useEffect(() => {
    const changed = () => { clearPromotionDraftSession(); retry(); };
    window.addEventListener(CART_CHANGED_EVENT, changed);
    window.addEventListener(AUTH_CHANGED_EVENT, changed);
    return () => {
      window.removeEventListener(CART_CHANGED_EVENT, changed);
      window.removeEventListener(AUTH_CHANGED_EVENT, changed);
    };
  }, [retry]);
  useEffect(() => {
    setContext(null);
    setFailed(false);
    if (!cartId) return;
    const controller = new AbortController();
    void loadStorefrontPromotionCheckoutContext(cartId, version, controller.signal)
      .then(value => { if (!controller.signal.aborted) setContext(value); })
      .catch(() => { if (!controller.signal.aborted) setFailed(true); });
    return () => controller.abort();
  }, [cartId, version, revision]);
  let current = context?.cartId === cartId?.toLowerCase()
    && (version === undefined || context?.cartVersion === version) ? context : null;
  try { current?.assertCurrent(); } catch { current = null; }
  return { context: current, failed, retry };
}

export function useStorefrontPromotionQuote(context: StorefrontPromotionCheckoutContext, paymentMethodId: string | null) {
  const [published, setPublished] = useState<{ context: StorefrontPromotionCheckoutContext; snapshot: StorefrontPromotionQuoteSnapshot } | null>(null);
  const snapshot = published?.context === context ? published.snapshot : null;
  const [failed, setFailed] = useState(false);
  const [pending, setPending] = useState(true);
  const [couponApplied, setCouponApplied] = useState(false);
  const [gifts, setGifts] = useState<readonly StorefrontGiftSelection[]>([]);
  const [revision, setRevision] = useState(0);
  const action = useRef(0);
  const couponActionInFlight = useRef(false);
  const refresh = useCallback(() => { setPublished(null); setPending(true); setRevision(v => v + 1); }, []);
  useEffect(() => {
    let disposed = false;
    setPublished(null); setFailed(false); setPending(true);
    const mine = ++action.current;
    let session: ReturnType<typeof getPromotionDraftSession>;
    try { session = getPromotionDraftSession(context); }
    catch { setPending(false); setFailed(true); return; }
    if (paymentMethodId) session.paymentMethodId = paymentMethodId;
    setCouponApplied(Boolean(session.coupon)); setGifts(session.gifts);
    void session.controller.refresh({ cartId: context.cartId, expectedCartVersion: context.cartVersion,
      paymentMethodId, shippingSelectionRevision: context.shippingSelectionRevision,
      protectedCouponReference: session.coupon?.reference ?? null, giftSelections: session.gifts,
    }).then(value => {
      if (!disposed && action.current === mine) setPublished({ context, snapshot: value });
    }).catch(() => {
      if (!disposed && action.current === mine) setFailed(true);
    }).finally(() => {
      if (!disposed && action.current === mine) setPending(false);
    });
    return () => { disposed = true; action.current++; session.controller.invalidate(); };
  }, [context, paymentMethodId, revision]);

  async function applyCoupon(code: string) {
    if (!code.trim() || couponActionInFlight.current) return;
    couponActionInFlight.current = true;
    const mine = ++action.current;
    setPending(true); setPublished(null); setFailed(false); setCouponApplied(false);
    try {
      const session = getPromotionDraftSession(context);
      session.coupon = null;
      const receipt = await session.controller.applyCoupon(context.cartId, context.cartVersion, code.trim());
      if (mine !== action.current) return;
      context.assertCurrent();
      session.coupon = receipt;
      setCouponApplied(true);
      refresh();
    } catch {
      if (mine === action.current) { setFailed(true); setPending(false); refresh(); throw new Error("coupon"); }
    } finally { couponActionInFlight.current = false; }
  }
  function removeCoupon() {
    action.current++;
    const session = getPromotionDraftSession(context);
    session.controller.removeCoupon();
    session.coupon = null; setCouponApplied(false); refresh();
  }
  function selectGift(selection: StorefrontGiftSelection) {
    action.current++;
    const session = getPromotionDraftSession(context);
    session.controller.invalidate();
    session.gifts = [...session.gifts.filter(g =>
      g.campaignId !== selection.campaignId || g.benefitId !== selection.benefitId), selection];
    setGifts(session.gifts); refresh();
  }
  function clearGifts() {
    action.current++;
    const session = getPromotionDraftSession(context);
    session.controller.invalidate(); session.gifts = []; setGifts([]); refresh();
  }
  // A stale displayed amount expires even when the customer leaves the page idle.
  // Invalidation also revokes the customer's checkbox bound to the previous snapshot.
  useEffect(() => {
    if (!snapshot?.quote.validUntil) return;
    let couponExpiry = Number.POSITIVE_INFINITY;
    if (snapshot.input.protectedCouponReference) {
      try {
        const coupon = getPromotionDraftSession(context).coupon;
        couponExpiry = coupon && coupon.reference === snapshot.input.protectedCouponReference
          ? Date.parse(coupon.validUntil) : Date.now();
      } catch { couponExpiry = Date.now(); }
    }
    const expiry = Math.min(Date.parse(snapshot.quote.validUntil),
      snapshot.quote.payable ? Date.parse(snapshot.quote.payable.validUntil) : Number.POSITIVE_INFINITY,
      couponExpiry);
    let disposed = false;
    let timer: number | undefined;
    function expire() {
      if (disposed) return;
      if (Date.now() < expiry) {
        timer = window.setTimeout(expire, Math.min(expiry - Date.now(), 2147483647));
        return;
      }
      setPublished(value => value?.snapshot === snapshot ? null : value);
      setFailed(true);
      if (Date.now() >= couponExpiry) setCouponApplied(false);
    }
    expire();
    return () => { disposed = true; if (timer !== undefined) window.clearTimeout(timer); };
  }, [context, snapshot]);
  let current = snapshot?.input.paymentMethodId === paymentMethodId
    && snapshot?.input.expectedCartVersion === context.cartVersion
    && snapshot?.input.shippingSelectionRevision === context.shippingSelectionRevision ? snapshot : null;
  try { current?.assertCurrent(); context.assertCurrent(); } catch { current = null; }
  return { snapshot: current, pending, failed, couponApplied, gifts, applyCoupon, removeCoupon, selectGift, clearGifts, refresh };
}
