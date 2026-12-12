import Link from "next/link";
import { getTranslations } from "next-intl/server";
import { Alert } from "@shipforme/ui";
import type { MyProfile } from "@shipforme/api-client";
import { sGetOrNull } from "@/lib/server-api";

/** Reminds unverified users that identity verification builds trust and unlocks payouts. Never blocks the page. */
export async function KycNudge() {
  const [me, t] = await Promise.all([sGetOrNull<MyProfile>("profiles/me"), getTranslations("kyc")]);
  const status = me?.profile.kycStatus;
  if (!me || status === "Approved") return null;
  return (
    <Alert tone={status === "Pending" ? "info" : "warning"} className="mb-6" title={status === "Pending" ? t("nudgePendingTitle") : t("nudgeTitle")}>
      {status === "Pending" ? t("nudgePendingBody") : (
        <>
          {t("nudgeBody")} <Link href="/kyc" className="font-semibold underline">{t("nudgeAction")}</Link>
        </>
      )}
    </Alert>
  );
}
