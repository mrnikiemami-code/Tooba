/** Route composition only; API responses, not client roles, determine which settings surface may render. */
export async function resolveSettingsVisibility(
  operatorProfileAvailable: boolean,
  readPaymentMethods: () => Promise<{ ok: boolean }>,
): Promise<"all" | "paymentOnly" | "none"> {
  if (operatorProfileAvailable) return "all";
  try {
    return (await readPaymentMethods()).ok === true ? "paymentOnly" : "none";
  } catch {
    return "none";
  }
}
