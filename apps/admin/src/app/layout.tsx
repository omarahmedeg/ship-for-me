import type { Metadata, Viewport } from "next";
import { Providers } from "@/components/providers";
import "./globals.css";

export const metadata: Metadata = {
  title: { default: "Ship For Me · Console", template: "%s · Console" },
  robots: { index: false, follow: false },
};
export const viewport: Viewport = { themeColor: "#0f2a6b", width: "device-width", initialScale: 1 };

export default function RootLayout({ children }: { children: React.ReactNode }) {
  return (
    <html lang="en">
      <body className="min-h-dvh bg-canvas">
        <Providers>{children}</Providers>
      </body>
    </html>
  );
}
