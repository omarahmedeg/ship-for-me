import Link from "next/link";
import { getTranslations } from "next-intl/server";
import { buttonClass } from "@shipforme/ui";

export default async function NotFound() {
  const t = await getTranslations("common");
  return (
    <div className="container-page grid min-h-[60vh] place-items-center py-16 text-center">
      <div>
        <p className="font-display text-7xl font-extrabold text-brand-600">404</p>
        <h1 className="mt-4 text-2xl font-bold">{t("notFoundTitle")}</h1>
        <p className="mx-auto mt-2 max-w-md text-muted">{t("notFoundBody")}</p>
        <Link href="/" className={buttonClass({ className: "mt-6" })}>{t("goHome")}</Link>
      </div>
    </div>
  );
}
