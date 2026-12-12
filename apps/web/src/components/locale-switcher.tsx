"use client";

import { useLocale } from "next-intl";
import { useTransition } from "react";
import { Languages } from "lucide-react";
import { setLocale } from "@/app/actions";
import { Button } from "@shipforme/ui";

export function LocaleSwitcher() {
  const locale = useLocale();
  const [pending, start] = useTransition();
  const next = locale === "ar" ? "en" : "ar";
  return (
    <Button
      variant="ghost"
      size="sm"
      loading={pending}
      onClick={() => start(() => setLocale(next))}
      aria-label={next === "ar" ? "التبديل إلى العربية" : "Switch to English"}
      lang={next}
    >
      <Languages className="size-4" aria-hidden />
      {next === "ar" ? "العربية" : "English"}
    </Button>
  );
}
