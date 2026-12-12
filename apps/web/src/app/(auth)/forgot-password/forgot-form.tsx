"use client";

import Link from "next/link";
import { useState } from "react";
import { useForm } from "react-hook-form";
import { zodResolver } from "@hookform/resolvers/zod";
import { z } from "zod";
import { useTranslations } from "next-intl";
import { MailCheck } from "lucide-react";
import { Button, Card, CardBody, Field, Input } from "@shipforme/ui";
import { apiPost } from "@shipforme/api-client";
import { useApiError } from "@/lib/forms";

const schema = z.object({ email: z.string().trim().email() });

export function ForgotForm() {
  const t = useTranslations("auth");
  const apiError = useApiError();
  const [sent, setSent] = useState(false);
  const { register, handleSubmit, formState } = useForm<z.infer<typeof schema>>({ resolver: zodResolver(schema) });

  async function onSubmit(v: z.infer<typeof schema>) {
    try {
      await apiPost("auth/forgot-password", { email: v.email });
      setSent(true); // Same message whether or not the account exists, so this cannot be used to probe for emails.
    } catch (e) {
      apiError(e);
    }
  }

  return (
    <Card>
      <CardBody className="space-y-6 p-7">
        {sent ? (
          <div className="space-y-3 text-center">
            <div className="mx-auto flex size-12 items-center justify-center rounded-full bg-success-50 text-success-600"><MailCheck className="size-6" aria-hidden /></div>
            <h1 className="font-display text-2xl font-extrabold">{t("checkEmail")}</h1>
            <p className="text-sm text-muted">{t("resetSent")}</p>
            <Link href="/login" className="text-sm font-semibold text-brand-600 hover:underline">{t("backToLogin")}</Link>
          </div>
        ) : (
          <>
            <div>
              <h1 className="font-display text-2xl font-extrabold">{t("forgotTitle")}</h1>
              <p className="mt-1 text-sm text-muted">{t("forgotSubtitle")}</p>
            </div>
            <form onSubmit={handleSubmit(onSubmit)} className="space-y-4" noValidate>
              <Field label={t("email")} error={formState.errors.email && t("emailInvalid")} required>
                {(p) => <Input type="email" autoComplete="email" inputMode="email" {...p} {...register("email")} />}
              </Field>
              <Button type="submit" size="lg" className="w-full" loading={formState.isSubmitting}>{t("sendReset")}</Button>
            </form>
            <p className="text-center text-sm"><Link href="/login" className="text-brand-600 hover:underline">{t("backToLogin")}</Link></p>
          </>
        )}
      </CardBody>
    </Card>
  );
}
