"use client";

import Link from "next/link";
import {
  CreditCard,
  Eye,
  Heart,
  MapPin,
  Package,
  Settings,
  Sparkles,
  Star,
  Ticket,
  UserRound,
  WalletCards,
} from "lucide-react";
import { useEffect, useState } from "react";
import {
  type CustomerDashboardPage,
  formatCustomerMoney,
  formatCustomerOrderStatus,
  loadCustomerDashboard,
} from "./customer-api";
import { useRegistryLocale } from "../../lib/i18n/locale-context.tsx";

/**
 * پیشخوان Shopeiva با دادهٔ زنده؛ نمودار بازدید/فروش و امتیاز جعلی حذف شده است.
 */
export default function CustomerDashboard() {
  const culture = useRegistryLocale().locale.culture;
  const [page, setPage] = useState<CustomerDashboardPage | null | undefined>(undefined);

  useEffect(() => {
    void loadCustomerDashboard(culture).then(setPage);
  }, [culture]);

  if (page === undefined) {
    return <CustomerPanelLoading />;
  }
  if (!page) {
    return <CustomerPanelError />;
  }

  const quickActions = [
    { href: "/customer-panel/orders", label: "سفارش‌ها", icon: Package, live: true },
    { href: "/customer-panel/wallet", label: "کیف پول", icon: WalletCards, live: true },
    { href: "/customer-panel/tickets", label: "تیکت‌ها", icon: Ticket, live: true },
    { href: "/customer-panel/gift-cards", label: "کارت هدیه", icon: CreditCard, live: true },
    { href: "/customer-panel/wishlist", label: "علاقه‌مندی", icon: Heart, live: page.wishlistAvailable },
    { href: "/customer-panel/addresses", label: "آدرس‌ها", icon: MapPin, live: page.addressBookAvailable },
    { href: "/customer-panel/profile", label: "پروفایل", icon: UserRound, live: true },
    { href: "/customer-panel/settings", label: "تنظیمات", icon: Settings, live: true },
  ].filter((action) => action.live);

  return (
    <div className="space-y-6" data-testid="customer-dashboard">
      <section className="rounded-2xl border border-primary/20 bg-gradient-to-l from-primary/10 to-transparent p-5 md:p-7" data-storefront-surface-role="inherit">
        <div className="flex items-start gap-3">
          <Sparkles className="w-6 h-6 text-amber-500 shrink-0 mt-1" />
          <div>
            <h1 className="text-xl md:text-2xl font-black">
              خوش آمدید، <span className="text-primary">{page.displayName}</span>
            </h1>
            <p className="text-sm text-gray-600 mt-2 leading-7">
              سفارش‌ها، علاقه‌مندی‌ها و آدرس‌های خود را از پیشخوان مشتری مدیریت کنید.
            </p>
          </div>
        </div>
        <span className="inline-flex mt-4 items-center gap-2 bg-surface border border-gray-200 rounded-xl px-4 py-2 text-xs font-bold shadow-sm">
          <Star className="w-4 h-4 text-amber-500" />
          مشتری Tooba
        </span>
      </section>

      <section className="grid grid-cols-2 xl:grid-cols-4 gap-3" data-testid="customer-dashboard-stats">
        <Metric icon={Package} value={page.totalOrders} label="کل سفارشات" tone="blue" />
        <Metric icon={WalletCards} value={page.paidOrders} label="پرداخت‌شده" tone="green" />
        <Metric icon={Eye} value={page.pendingOrders} label="در انتظار پرداخت" tone="amber" />
        <Metric
          icon={Heart}
          value={page.wishlistCount}
          label="علاقه‌مندی‌ها"
          tone="pink"
          suffix={page.wishlistAvailable ? undefined : "غیرفعال"}
        />
      </section>

      <section className="grid grid-cols-2 md:grid-cols-3 xl:grid-cols-5 gap-3" data-testid="customer-dashboard-actions">
        {quickActions.map((action) => (
          <Link
            key={action.href}
            href={action.href}
            className="bg-surface rounded-2xl border border-gray-200 p-4 text-center shadow-sm hover:border-primary/40 hover:shadow-md transition-all"
            data-storefront-surface-role="card"
          >
            <span className="mx-auto mb-2 flex h-10 w-10 items-center justify-center rounded-xl bg-primary/10 text-primary">
              <action.icon className="w-5 h-5" />
            </span>
            <p className="text-xs font-bold text-gray-800">{action.label}</p>
          </Link>
        ))}
      </section>

      <div className="grid grid-cols-1 lg:grid-cols-3 gap-4 md:gap-6">
        <section className="lg:col-span-2 space-y-3" data-storefront-surface-role="inherit">
          <div className="flex items-center justify-between mb-5">
            <h2 className="font-black text-lg">آخرین سفارش‌ها</h2>
            <Link href="/customer-panel/orders" className="text-xs font-bold text-primary">
              مشاهده همه
            </Link>
          </div>
          {page.recentOrders.length === 0 ? (
            <div className="py-12 text-center text-gray-500">
              <Package className="w-10 h-10 mx-auto mb-3 text-gray-300" />
              <p className="font-bold">هنوز سفارشی ثبت نشده است.</p>
              <Link href="/products" className="inline-flex mt-4 bg-primary text-white rounded-xl px-4 py-2 text-sm font-bold">
                شروع خرید
              </Link>
            </div>
          ) : (
            <div className="space-y-3">
              {page.recentOrders.map((order) => (
                <Link
                  key={order.checkoutId}
                  href={`/customer-panel/orders/${order.checkoutId}`}
                  className="flex flex-wrap items-center gap-3 border border-gray-200 bg-surface rounded-xl px-4 py-3 hover:border-blue-200"
                  data-storefront-surface-role="card"
                >
                  <div className="min-w-0 flex-1">
                    <p className="text-sm font-bold truncate">سفارش {order.reference}</p>
                    <p className="text-xs text-gray-400 mt-1">
                      {order.itemCount.toLocaleString("fa-IR")} کالا ·{" "}
                      {new Date(order.submittedAt).toLocaleDateString("fa-IR")}
                    </p>
                  </div>
                  <span className="text-xs rounded-lg bg-blue-50 text-primary px-2.5 py-1 font-bold">
                    {formatCustomerOrderStatus(order.paymentState)}
                  </span>
                  <strong className="text-sm">{formatCustomerMoney(order.payableAmount, order.currency)}</strong>
                </Link>
              ))}
            </div>
          )}
        </section>

        <section className="bg-surface-elevated rounded-2xl border border-gray-200 p-4 md:p-6 shadow-sm space-y-4" data-storefront-surface-role="elevated">
          <h2 className="font-black text-lg">خلاصه حساب</h2>
          <SummaryRow
            label="آدرس‌ها"
            value={
              page.addressBookAvailable
                ? `${page.addressBookCount.toLocaleString("fa-IR")} مورد`
                : "غیرفعال"
            }
            href="/customer-panel/addresses"
          />
          <SummaryRow
            label="علاقه‌مندی"
            value={
              page.wishlistAvailable ? `${page.wishlistCount.toLocaleString("fa-IR")} کالا` : "غیرفعال"
            }
            href="/customer-panel/wishlist"
          />
          <SummaryRow
            label="کیف پول"
            value="فعال"
            href="/customer-panel/wallet"
          />
          <SummaryRow
            label="تیکت پشتیبانی"
            value="فعال"
            href="/customer-panel/tickets"
          />
          <SummaryRow
            label="کارت هدیه"
            value="فعال"
            href="/customer-panel/gift-cards"
          />
          <SummaryRow
            label="اطلاعیه‌ها"
            value="فعال"
            href="/customer-panel/notifications"
          />
          <Link
            href="/customer-panel/settings"
            className="block text-center text-xs font-bold text-primary pt-2 border-t border-gray-100"
          >
            تنظیمات پنل
          </Link>
        </section>
      </div>
    </div>
  );
}

function SummaryRow({ label, value, href }: { label: string; value: string; href: string }) {
  return (
    <Link href={href} className="flex items-center justify-between gap-2 rounded-xl border border-gray-100 px-3 py-3 hover:border-blue-200">
      <span className="text-xs text-gray-500">{label}</span>
      <span className="text-xs font-bold text-gray-800">{value}</span>
    </Link>
  );
}

function Metric({
  icon: Icon,
  value,
  label,
  tone,
  suffix,
}: {
  icon: typeof Package;
  value: number;
  label: string;
  tone: "blue" | "green" | "amber" | "pink";
  suffix?: string;
}) {
  const tones = {
    blue: "bg-primary",
    green: "bg-emerald-500",
    amber: "bg-amber-500",
    pink: "bg-pink-500",
  };
  return (
    <article className="bg-surface rounded-2xl border border-gray-200 p-4 md:p-5 shadow-sm min-h-28" data-storefront-surface-role="card">
      <div className={`w-10 h-10 ${tones[tone]} text-white rounded-xl flex items-center justify-center mb-3`}>
        <Icon className="w-5 h-5" />
      </div>
      <strong className="text-xl md:text-2xl">{value.toLocaleString("fa-IR")}</strong>
      <p className="text-xs text-gray-500 mt-1">{label}</p>
      {suffix ? <p className="text-[10px] text-gray-400 mt-1">{suffix}</p> : null}
    </article>
  );
}

function CustomerPanelLoading() {
  return <div className="bg-surface rounded-2xl border p-8 text-center text-gray-500">در حال دریافت اطلاعات مشتری...</div>;
}

function CustomerPanelError() {
  return (
    <div className="bg-surface rounded-2xl border border-red-100 p-8 text-center">
      <h1 className="font-black text-lg">پنل مشتری در دسترس نیست</h1>
      <p className="text-sm text-gray-500 mt-2">نشست معتبر نیست یا Host پاسخ نمی‌دهد.</p>
      <Link href="/" className="inline-flex mt-4 px-4 py-2 rounded-xl bg-primary text-white text-sm font-bold">
        بازگشت به فروشگاه
      </Link>
    </div>
  );
}
