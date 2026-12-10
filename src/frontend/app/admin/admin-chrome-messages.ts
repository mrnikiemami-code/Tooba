/**
 * برچسب‌های ناوبری و عملگرهای Admin — بدون انگلیسی خام در UI فارسی.
 */

export type AdminChromeLocale = "fa" | "en";

export type AdminNavLabels = {
  groupOps: string;
  groupContent: string;
  groupFinance: string;
  groupCatalogCategories: string;
  groupProducts: string;
  groupMarket: string;
  groupModeration: string;
  groupSystem: string;
  dashboard: string;
  productList: string;
  productCreate: string;
  offers: string;
  catalogCategories: string;
  catalogAttributes: string;
  catalogUnits: string;
  categorySchema: string;
  orders: string;
  fulfillments: string;
  shippingServices: string;
  returns: string;
  receipts: string;
  settlement: string;
  payouts: string;
  content: string;
  contentCategories: string;
  contentAuthors: string;
  contentHelp: string;
  stories: string;
  pageComposition: string;
  landingPages: string;
  menus: string;
  sellers: string;
  customers: string;
  customerAudience: string;
  reviews: string;
  tickets: string;
  giftCards: string;
  wallets: string;
  promotions: string;
  campaigns: string;
  settings: string;
  languages: string;
  accessControl: string;
  operations: string;
  signOut: string;
  openMenu: string;
  closeMenu: string;
};

const faNav: AdminNavLabels = {
  groupOps: "عملیات",
  groupContent: "محتوا",
  groupFinance: "مالی",
  groupCatalogCategories: "کاتالوگ / دسته‌بندی‌ها",
  groupProducts: "محصولات",
  groupMarket: "بازار",
  groupModeration: "نظارت",
  groupSystem: "سامانه",
  dashboard: "داشبورد",
  productList: "فهرست محصولات",
  productCreate: "افزودن محصول",
  offers: "پیشنهادهای فروشندگان",
  catalogCategories: "مدیریت دسته‌بندی‌ها",
  catalogAttributes: "ویژگی‌ها و فیلترها",
  catalogUnits: "واحدهای اندازه‌گیری",
  categorySchema: "طرح ویژگی رده",
  orders: "سفارش‌ها و پرداخت",
  fulfillments: "ارسال و تحویل",
  shippingServices: "سرویس ارسال",
  returns: "مرجوعی‌ها و بازگشت وجه",
  receipts: "دریافت‌ها",
  settlement: "تسویه فروشندگان",
  payouts: "پرداخت به فروشندگان",
  content: "مقالات",
  contentCategories: "دسته‌بندی مقالات",
  contentAuthors: "نویسندگان",
  contentHelp: "راهنمای محتوا",
  stories: "استوری‌ها",
  pageComposition: "ترکیب صفحهٔ خانه",
  landingPages: "صفحات فروشگاه",
  menus: "منوها",
  sellers: "فروشندگان",
  customers: "مشتریان",
  customerAudience: "گروه‌ها و سطوح عضویت",
  reviews: "نظرات",
  tickets: "تیکت پشتیبانی",
  giftCards: "کارت هدیه",
  wallets: "کیف پول مشتریان",
  promotions: "پروموشن‌ها",
  campaigns: "کمپین‌های فروش",
  settings: "تنظیمات",
  languages: "زبان‌ها",
  accessControl: "کنترل دسترسی",
  operations: "عملیات",
  signOut: "خروج",
  openMenu: "باز کردن منو",
  closeMenu: "بستن منو",
};

const enNav: AdminNavLabels = {
  groupOps: "Operations",
  groupContent: "Content",
  groupFinance: "Finance",
  groupCatalogCategories: "Catalog / Categories",
  groupProducts: "Products",
  groupMarket: "Marketplace",
  groupModeration: "Moderation",
  groupSystem: "System",
  dashboard: "Dashboard",
  productList: "Product list",
  productCreate: "Add product",
  offers: "Seller offers",
  catalogCategories: "Manage categories",
  catalogAttributes: "Attributes & filters",
  catalogUnits: "Units of measure",
  categorySchema: "Category attribute schema",
  orders: "Orders & payments",
  fulfillments: "Shipping & fulfillment",
  shippingServices: "Shipping services",
  returns: "Returns & refunds",
  receipts: "Receipts",
  settlement: "Seller settlement",
  payouts: "Seller payouts",
  content: "Articles",
  contentCategories: "Article categories",
  contentAuthors: "Authors",
  contentHelp: "Content help",
  stories: "Stories",
  pageComposition: "Home page composition",
  landingPages: "Store pages",
  menus: "Menus",
  sellers: "Sellers",
  customers: "Customers",
  customerAudience: "Customer audience",
  reviews: "Reviews",
  tickets: "Support tickets",
  giftCards: "Gift cards",
  wallets: "Customer wallets",
  promotions: "Promotions",
  campaigns: "Sales campaigns",
  settings: "Settings",
  languages: "Languages",
  accessControl: "Access control",
  operations: "Operations",
  signOut: "Sign out",
  openMenu: "Open menu",
  closeMenu: "Close menu",
};

/** locale Admin از lang سند یا پیش‌فرض فارسی. */
export function resolveAdminChromeLocale(): AdminChromeLocale {
  if (typeof document === "undefined") return "fa";
  const lang = (document.documentElement.lang || "").toLowerCase();
  return lang.startsWith("en") ? "en" : "fa";
}

export function adminNavLabels(locale: AdminChromeLocale = "fa"): AdminNavLabels {
  return locale === "en" ? enNav : faNav;
}

