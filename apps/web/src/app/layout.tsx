import type { Metadata, Viewport } from "next";
import { NextIntlClientProvider } from "next-intl";
import { getLocale, getMessages, getTranslations } from "next-intl/server";
import { Providers } from "@/components/providers";
import { SiteHeader } from "@/components/site-header";
import { SiteFooter } from "@/components/site-footer";
import { MobileNav } from "@/components/mobile-nav";
import { getCurrentUser } from "@/lib/session-server";
import { RTL, type Locale } from "@/i18n/request";
import { Inter, Noto_Sans_Arabic, Plus_Jakarta_Sans } from "next/font/google";
import "./globals.css";

const inter = Inter({ subsets: ["latin"], variable: "--font-inter", display: "swap" });
const jakarta = Plus_Jakarta_Sans({ subsets: ["latin"], variable: "--font-jakarta", display: "swap" });
const arabic = Noto_Sans_Arabic({ subsets: ["arabic"], variable: "--font-arabic", display: "swap" });

export async function generateMetadata(): Promise<Metadata> {
  const tm = await getTranslations("meta");
  return {
    metadataBase: new URL(process.env.NEXT_PUBLIC_SITE_URL || "http://localhost:3000"),
    title: { default: tm("title"), template: `%s · Ship For Me` },
    description: tm("description"),
    openGraph: { title: tm("title"), description: tm("description"), siteName: "Ship For Me", type: "website" },
  };
}

export const viewport: Viewport = { themeColor: "#1f55e0", width: "device-width", initialScale: 1 };

export default async function RootLayout({ children }: { children: React.ReactNode }) {
  const [locale, messages, user] = await Promise.all([getLocale(), getMessages(), getCurrentUser()]);
  const t = await getTranslations("common");

  return (
    <html lang={locale} dir={RTL.includes(locale as Locale) ? "rtl" : "ltr"} className={`${inter.variable} ${jakarta.variable} ${arabic.variable}`}>
      <body className="flex min-h-dvh flex-col">
        <a href="#main" className="sr-only focus:not-sr-only focus:absolute focus:start-2 focus:top-2 focus:z-50 focus:rounded-lg focus:bg-surface focus:px-3 focus:py-2">
          {t("skipToContent")}
        </a>
        <NextIntlClientProvider messages={messages} locale={locale}>
          <Providers user={user}>
            <SiteHeader />
            <main id="main" className="flex-1 pb-20 md:pb-0">{children}</main>
            <SiteFooter />
            <MobileNav />
          </Providers>
        </NextIntlClientProvider>
      </body>
    </html>
  );
}
