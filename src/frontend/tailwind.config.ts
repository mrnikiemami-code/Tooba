import type { Config } from "tailwindcss";

/**
 * پیکربندی Tailwind نسخهٔ فعلی Tooba. ارتقا به Tailwind 4 قالب مرجع ممنوع است.
 * رنگ‌ها از توکن معنایی CSS خوانده می‌شوند نه از قرمز خام قالب.
 */
const config: Config = {
  darkMode: "class",
  content: {
    relative: true,
    files: [
      "./app/**/*.{ts,tsx}",
      "./design-system/**/*.{ts,tsx}",
      "./lib/**/*.{ts,tsx}",
      "./features/**/*.{ts,tsx}",
    ],
  },
  safelist: ["aspect-[4/5]"],
  theme: {
    extend: {
      colors: {
        background: "rgb(var(--color-background) / <alpha-value>)",
        page: "rgb(var(--color-page-background) / <alpha-value>)",
        section: "rgb(var(--color-section-background) / <alpha-value>)",
        "section-surface": "rgb(var(--color-section-surface) / <alpha-value>)",
        "section-alternate": "rgb(var(--color-section-alternate) / <alpha-value>)",
        "section-accent": "rgb(var(--color-section-accent) / <alpha-value>)",
        surface: "rgb(var(--color-surface) / <alpha-value>)",
        "surface-elevated": "rgb(var(--color-surface-elevated) / <alpha-value>)",
        foreground: "rgb(var(--color-foreground) / <alpha-value>)",
        muted: "rgb(var(--color-muted) / <alpha-value>)",
        border: "rgb(var(--color-border) / <alpha-value>)",
        primary: "rgb(var(--color-primary) / <alpha-value>)",
        "primary-strong": "rgb(var(--color-primary-strong) / <alpha-value>)",
        "primary-foreground": "rgb(var(--color-primary-foreground) / <alpha-value>)",
        "brand-emphasis": "rgb(var(--color-brand-emphasis) / <alpha-value>)",
        secondary: "rgb(var(--color-secondary) / <alpha-value>)",
        "secondary-foreground": "rgb(var(--color-secondary-foreground) / <alpha-value>)",
        success: "rgb(var(--color-success) / <alpha-value>)",
        warning: "rgb(var(--color-warning) / <alpha-value>)",
        danger: "rgb(var(--color-danger) / <alpha-value>)",
        info: "rgb(var(--color-info) / <alpha-value>)",
      },
      borderRadius: {
        ds: "var(--radius-md)",
      },
      boxShadow: {
        ds: "var(--shadow-md)",
      },
    },
  },
  plugins: [],
};

export default config;
