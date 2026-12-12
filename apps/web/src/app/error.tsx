"use client";

import Link from "next/link";
import { useEffect } from "react";
import { useTranslations } from "next-intl";
import { Button, buttonClass } from "@shipforme/ui";

export default function ErrorPage({ error, reset }: { error: Error & { digest?: string }; reset: () => void }) {
  const t = useTranslations("common");
  useEffect(() => {
    // The digest ties this to the server log line; never show the message itself (it can leak internals).
    console.error("page error", error.digest);
  }, [error]);

  return (
    <div className="container-page grid min-h-[60vh] place-items-center py-16 text-center">
      <div>
        <h1 className="text-2xl font-bold">{t("errorTitle")}</h1>
        <p className="mx-auto mt-2 max-w-md text-muted">{t("errorBody")}</p>
        {error.digest && <p className="mt-3 text-xs text-muted">{t("reference")}: <code className="rounded bg-canvas px-1.5 py-0.5">{error.digest}</code></p>}
        <div className="mt-6 flex justify-center gap-3">
          <Button onClick={reset}>{t("retry")}</Button>
          <Link href="/" className={buttonClass({ variant: "secondary" })}>{t("goHome")}</Link>
        </div>
      </div>
    </div>
  );
}
