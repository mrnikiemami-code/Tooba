import assert from "node:assert/strict";
import test from "node:test";
import {
  mapStorefrontPayment,
  mapStorefrontPaymentInitiation,
  mapStorefrontPaymentMethods,
  mapStorefrontWalletQuote,
  requiresProviderRedirect,
  toCustomerPaymentMessage,
  WALLET_PROVIDER_CODE,
} from "./storefront-payment-api.ts";
import { StorefrontCartApiError } from "./storefront-cart-api.ts";

test("payment method mapper retains exact owner method ids, including wallet separately", () => {
  const gatewayId = "01900000-0000-7000-8000-000000000101";
  const manualId = "01900000-0000-7000-8000-000000000102";
  const walletId = "01900000-0000-7000-8000-000000000103";
  const page = mapStorefrontPaymentMethods({
    Methods: [
      { Code: "gateway", PaymentMethodId: gatewayId, LabelFa: "Gateway" },
      { code: "manual", paymentMethodId: manualId, labelFa: "Manual" },
    ],
    WalletMethodId: walletId,
    ManualCardToCardEnabled: true,
  });
  assert.deepEqual(page.methods.map(row => [row.code, row.paymentMethodId]), [["gateway", gatewayId], ["manual", manualId]]);
  assert.equal(page.walletMethodId, walletId);
});

test("legacy, malformed or empty method references do not become V2 method identities", () => {
  const page = mapStorefrontPaymentMethods({
    methods: [
      { code: "gateway", paymentMethodId: "gateway" },
      { code: "manual" },
    ],
    walletMethodId: "00000000-0000-0000-0000-000000000000",
  });
  assert.deepEqual(page.methods.map(row => row.paymentMethodId), [undefined, undefined]);
  assert.equal(page.walletMethodId, undefined);
  assert.deepEqual(page.methods.map(row => row.code), ["gateway", "manual"]);
});

test("payment initiation mapper keeps host redirect and amount", () => {
  const page = mapStorefrontPaymentInitiation({
    paymentId: "pay-1",
    attemptId: "att-1",
    checkoutId: "chk-1",
    status: "Pending",
    providerCode: "fake",
    providerRequestReference: "fake-abc",
    redirectUrl: "/payment/sandbox?paymentId=pay-1",
    amount: 1951100,
    currency: "IRR",
  });
  assert.equal(page?.paymentId, "pay-1");
  assert.equal(page?.amount, 1951100);
  assert.match(page?.redirectUrl ?? "", /sandbox/);
  assert.equal(page?.status, "Pending");
  assert.equal(requiresProviderRedirect(page!), true);
});

test("wallet initiation allows empty redirect and skips provider redirect", () => {
  const page = mapStorefrontPaymentInitiation({
    PaymentId: "pay-wallet",
    AttemptId: "att-w",
    CheckoutId: "chk-w",
    Status: "Succeeded",
    ProviderCode: WALLET_PROVIDER_CODE,
    ProviderRequestReference: "wallet-ref",
    RedirectUrl: "",
    Amount: 500000,
    Currency: "IRR",
  });
  assert.ok(page);
  assert.equal(page?.providerCode, "wallet");
  assert.equal(page?.redirectUrl, "");
  assert.equal(requiresProviderRedirect(page!), false);
});

test("non-wallet initiation without redirect is rejected by mapper", () => {
  const page = mapStorefrontPaymentInitiation({
    paymentId: "pay-2",
    providerCode: "fake",
    redirectUrl: "",
    status: "Pending",
  });
  assert.equal(page, null);
});

test("wallet quote mapper keeps host-calculated balances and deferred mixed flag", () => {
  const quote = mapStorefrontWalletQuote({
    CheckoutId: "chk-1",
    CartId: "cart-1",
    Currency: "IRR",
    Balance: 2_000_000,
    MaxUsableAmount: 1_500_000,
    SelectedWalletAmount: 1_500_000,
    RemainingPayable: 0,
    PayableAmount: 1_500_000,
    CanPayFullyWithWallet: true,
    MixedTenderAvailable: false,
  });
  assert.ok(quote);
  assert.equal(quote?.canPayFullyWithWallet, true);
  assert.equal(quote?.remainingPayable, 0);
  assert.equal(quote?.mixedTenderAvailable, false);
  assert.equal(quote?.balance, 2_000_000);
});

test("wallet quote mapper accepts Host wallet-quote field names without cartId", () => {
  const quote = mapStorefrontWalletQuote({
    checkoutId: "chk-2",
    walletBalance: 724000,
    maxUsable: 381500,
    remainingPayable: 0,
    canPayFullyWithWallet: true,
    currency: "IRR",
    mixedTenderDeferred: true,
  });
  assert.ok(quote);
  assert.equal(quote?.balance, 724000);
  assert.equal(quote?.maxUsableAmount, 381500);
  assert.equal(quote?.canPayFullyWithWallet, true);
  assert.equal(quote?.mixedTenderAvailable, false);
});

test("payment mapper does not invent succeeded", () => {
  const page = mapStorefrontPayment({
    paymentId: "pay-1",
    checkoutId: "chk-1",
    amount: 100,
    currency: "IRR",
    status: "Pending",
    providerCode: "fake",
  });
  assert.equal(page?.status, "Pending");
});

test("already succeeded payment message is customer-safe", () => {
  const msg = toCustomerPaymentMessage(
    new StorefrontCartApiError(409, "payment.already_succeeded", "پرداخت این سفارش قبلاً با موفقیت انجام شده است."),
  );
  assert.match(msg, /با موفقیت انجام شده/);
  assert.equal(msg.includes("already_succeeded"), false);
});

test("post-commit payment ownership is not order-registration-failed", () => {
  const msg = toCustomerPaymentMessage(
    new StorefrontCartApiError(
      403,
      "payment.access.denied",
      "دسترسی به اطلاعات پرداخت این سفارش تأیید نشد. لطفاً از بخش سفارش‌ها دوباره وارد پرداخت شوید.",
    ),
  );
  assert.match(msg, /دسترسی به اطلاعات پرداخت/);
  assert.equal(msg.includes("ثبت سفارش انجام نشد"), false);
});

test("customer payment message hides gateway codes", () => {
  const hidden = toCustomerPaymentMessage(
    new StorefrontCartApiError(400, "payment.rejected", "GATEWAY_REJECTED"),
  );
  assert.equal(hidden.includes("GATEWAY_"), false);
});

test("customer payment message maps wallet insufficient", () => {
  const msg = toCustomerPaymentMessage(
    new StorefrontCartApiError(400, "payment.wallet.insufficient", "INSUFFICIENT"),
  );
  assert.match(msg, /موجودی/);
});

test("customer payment message maps unavailable method", () => {
  const msg = toCustomerPaymentMessage(
    new StorefrontCartApiError(400, "payment.method.unavailable", "gateway"),
  );
  assert.match(msg, /روش پرداخت/);
  assert.equal(msg.includes("gateway"), false);
});

test("shouldPoll stops for Succeeded Failed Cancelled", async () => {
  const { shouldPollStorefrontPayment } = await import("./storefront-payment-api.ts");
  assert.equal(shouldPollStorefrontPayment({ status: "Succeeded", providerCode: "fake" } as never), false);
  assert.equal(shouldPollStorefrontPayment({ status: "Failed", providerCode: "fake" } as never), false);
  assert.equal(shouldPollStorefrontPayment({ status: "Cancelled", providerCode: "fake" } as never), false);
  assert.equal(shouldPollStorefrontPayment({ status: "Expired", providerCode: "fake" } as never), false);
});

test("shouldPoll stops for manual AwaitingAdmin and awaiting customer form", async () => {
  const { shouldPollStorefrontPayment } = await import("./storefront-payment-api.ts");
  assert.equal(
    shouldPollStorefrontPayment({
      status: "Pending",
      providerCode: "manual",
      evidenceSubmittedAt: "2026-09-11T00:00:00Z",
      canSubmitManualEvidence: false,
    } as never),
    false,
  );
  assert.equal(
    shouldPollStorefrontPayment({
      status: "Pending",
      providerCode: "manual",
      canSubmitManualEvidence: true,
    } as never),
    false,
  );
});

test("shouldPoll continues for transient online Pending/Processing/Verifying", async () => {
  const { shouldPollStorefrontPayment } = await import("./storefront-payment-api.ts");
  assert.equal(shouldPollStorefrontPayment({ status: "Pending", providerCode: "fake" } as never), true);
  assert.equal(shouldPollStorefrontPayment({ status: "Processing", providerCode: "fake" } as never), true);
  assert.equal(shouldPollStorefrontPayment({ status: "Verifying", providerCode: "fake" } as never), true);
});
