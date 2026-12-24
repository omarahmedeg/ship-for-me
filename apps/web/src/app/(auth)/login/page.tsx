import type { Metadata } from "next";
import { getTranslations } from "next-intl/server";
import { LoginForm } from "./login-form";
import { googleClientId } from "@/lib/google-auth";
import { safeNext } from "@/lib/safe-redirect";

export async function generateMetadata(): Promise<Metadata> {
  return { title: (await getTranslations("auth"))("loginTitle") };
}

export default async function LoginPage({ searchParams }: { searchParams: Promise<{ next?: string; error?: string; twoFactor?: string }> }) {
  const { next, error, twoFactor } = await searchParams;
  return <LoginForm next={safeNext(next)} google={!!googleClientId()} initialError={error} googleTwoFactor={twoFactor === "google"} />;
}
