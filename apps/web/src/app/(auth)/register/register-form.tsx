"use client";

import Link from "next/link";
import { useRouter } from "next/navigation";
import { useState } from "react";
import { useForm } from "react-hook-form";
import { zodResolver } from "@hookform/resolvers/zod";
import { z } from "zod";
import { useLocale, useTranslations } from "next-intl";
import { Alert, Button, Card, CardBody, Field, Input } from "@shipforme/ui";
import { ApiError, apiPost } from "@shipforme/api-client";
import { GoogleButton } from "@/components/google-button";
import { useApiError } from "@/lib/forms";
import { isPhone, normalizePhone } from "@/lib/phone";

const schema = z.object({
  fullName: z.string().trim().min(2).max(100),
  email: z.string().trim().email(),
  phone: z.string().trim().refine(isPhone).optional().or(z.literal("")),
  password: z.string().min(10).regex(/[a-z]/).regex(/[A-Z]/).regex(/[0-9]/),
  terms: z.literal(true),
});
type Values = z.infer<typeof schema>;

export function RegisterForm({ next, google }: { next: string; google: boolean }) {
  const t = useTranslations("auth");
  const apiError = useApiError();
  const locale = useLocale();
  const router = useRouter();
  const [formError, setFormError] = useState<string | null>(null);
  const { register, handleSubmit, setError, formState } = useForm<Values>({
    resolver: zodResolver(schema),
    defaultValues: { fullName: "", email: "", phone: "", password: "" },
  });
  const { errors } = formState;

  async function onSubmit(v: Values) {
    setFormError(null);
    try {
      await apiPost("auth/register", { email: v.email, password: v.password, fullName: v.fullName, phone: v.phone ? normalizePhone(v.phone) : null, locale });
    } catch (e) {
      const message = apiError(e, setError, { toast: false });
      if (!(e instanceof ApiError && e.errors)) setFormError(message);
      return;
    }
    // Registration returns tokens, but sessions live in httpOnly cookies set by the BFF, so sign in through it.
    const res = await fetch("/api/auth/login", {
      method: "POST",
      headers: { "content-type": "application/json" },
      body: JSON.stringify({ email: v.email, password: v.password }),
    });
    if (res.ok) {
      router.replace(next);
      router.refresh();
    } else {
      router.replace("/login");
    }
  }

  return (
    <Card>
      <CardBody className="space-y-6 p-7">
        <div>
          <h1 className="font-display text-2xl font-extrabold">{t("registerTitle")}</h1>
          <p className="mt-1 text-sm text-muted">{t("registerSubtitle")}</p>
        </div>
        {formError && <Alert tone="danger">{formError}</Alert>}
        {google && <GoogleButton next={next} />}
        <form onSubmit={handleSubmit(onSubmit)} className="space-y-4" noValidate>
          <Field label={t("fullName")} error={errors.fullName && t("fullNameInvalid")} required>
            {(p) => <Input autoComplete="name" {...p} {...register("fullName")} />}
          </Field>
          <Field label={t("email")} error={errors.email?.message && (errors.email.type === "server" ? errors.email.message : t("emailInvalid"))} required>
            {(p) => <Input type="email" autoComplete="email" inputMode="email" {...p} {...register("email")} />}
          </Field>
          <Field label={t("phone")} hint={t("phoneHint")} error={errors.phone && t("phoneInvalid")}>
            {(p) => <Input type="tel" autoComplete="tel" inputMode="tel" dir="ltr" placeholder="+20 100 000 0000" {...p} {...register("phone")} />}
          </Field>
          <Field label={t("password")} hint={t("passwordRules")} error={errors.password && t("passwordWeak")} required>
            {(p) => <Input type="password" autoComplete="new-password" {...p} {...register("password")} />}
          </Field>
          <div>
            <label className="flex items-start gap-2.5 text-sm">
              <input type="checkbox" className="mt-0.5 size-4 rounded border-line accent-brand-600" aria-invalid={!!errors.terms} {...register("terms")} />
              <span>
                {t.rich("acceptTerms", {
                  terms: (c) => <Link href="/terms" className="text-brand-600 hover:underline">{c}</Link>,
                  privacy: (c) => <Link href="/privacy" className="text-brand-600 hover:underline">{c}</Link>,
                })}
              </span>
            </label>
            {errors.terms && <p role="alert" className="mt-1.5 text-sm text-danger-600">{t("termsRequired")}</p>}
          </div>
          <Button type="submit" size="lg" className="w-full" loading={formState.isSubmitting}>{t("createAccount")}</Button>
        </form>
        <p className="text-center text-sm text-muted">
          {t("haveAccount")}{" "}
          <Link href="/login" className="font-semibold text-brand-600 hover:underline">{t("login")}</Link>
        </p>
      </CardBody>
    </Card>
  );
}
