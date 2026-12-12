import type { Metadata } from "next";
import { getTranslations } from "next-intl/server";
import { Alert } from "@shipforme/ui";
import { ResetForm } from "./reset-form";

export async function generateMetadata(): Promise<Metadata> {
  return { title: (await getTranslations("auth"))("resetTitle"), robots: { index: false } };
}

export default async function ResetPasswordPage({ searchParams }: { searchParams: Promise<{ userId?: string; token?: string }> }) {
  const { userId, token } = await searchParams;
  const t = await getTranslations("auth");
  if (!userId || !token) return <Alert tone="danger">{t("linkInvalid")}</Alert>;
  return <ResetForm userId={userId} token={token} />;
}
