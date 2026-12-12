import type { Metadata } from "next";
import Link from "next/link";
import { getTranslations } from "next-intl/server";
import { CheckCircle2, XCircle } from "lucide-react";
import { Card, CardBody, buttonClass } from "@shipforme/ui";
import { serverApiConfig } from "@/lib/bff";

export const metadata: Metadata = { robots: { index: false } };

export default async function VerifyEmailPage({ searchParams }: { searchParams: Promise<{ userId?: string; token?: string }> }) {
  const { userId, token } = await searchParams;
  const t = await getTranslations("auth");

  let ok = false;
  if (userId && token) {
    const res = await fetch(`${serverApiConfig.gatewayUrl}/api/v1/auth/verify-email`, {
      method: "POST",
      headers: { "content-type": "application/json" },
      body: JSON.stringify({ userId, token }),
      cache: "no-store",
    }).catch(() => null);
    ok = !!res?.ok;
  }

  const Icon = ok ? CheckCircle2 : XCircle;
  return (
    <Card>
      <CardBody className="space-y-4 p-8 text-center">
        <Icon className={`mx-auto size-12 ${ok ? "text-success-600" : "text-danger-600"}`} aria-hidden />
        <h1 className="font-display text-2xl font-extrabold">{ok ? t("emailVerified") : t("verifyFailed")}</h1>
        <p className="text-sm text-muted">{ok ? t("emailVerifiedHint") : t("linkInvalid")}</p>
        <Link href={ok ? "/dashboard" : "/login"} className={buttonClass({ size: "lg" })}>{ok ? t("continue") : t("login")}</Link>
      </CardBody>
    </Card>
  );
}
