"use client";

import Link from "next/link";
import { useRouter } from "next/navigation";
import { useState } from "react";
import { useForm } from "react-hook-form";
import { zodResolver } from "@hookform/resolvers/zod";
import { z } from "zod";
import { useTranslations } from "next-intl";
import { Alert, Button, Card, CardBody, Field, Input, toast } from "@shipforme/ui";
import { ApiError, apiPost } from "@shipforme/api-client";

const schema = z
  .object({ password: z.string().min(10).regex(/[a-z]/).regex(/[A-Z]/).regex(/[0-9]/), confirm: z.string() })
  .refine((v) => v.password === v.confirm, { path: ["confirm"] });
type Values = z.infer<typeof schema>;

export function ResetForm({ userId, token }: { userId: string; token: string }) {
  const t = useTranslations("auth");
  const router = useRouter();
  const [error, setError] = useState<string | null>(null);
  const { register, handleSubmit, formState } = useForm<Values>({ resolver: zodResolver(schema) });

  async function onSubmit(v: Values) {
    setError(null);
    try {
      await apiPost("auth/reset-password", { userId, token, newPassword: v.password });
      toast.success(t("resetDone"));
      router.replace("/login");
    } catch (e) {
      setError(e instanceof ApiError ? e.message : t("linkInvalid"));
    }
  }

  return (
    <Card>
      <CardBody className="space-y-6 p-7">
        <div>
          <h1 className="font-display text-2xl font-extrabold">{t("resetTitle")}</h1>
          <p className="mt-1 text-sm text-muted">{t("passwordRules")}</p>
        </div>
        {error && <Alert tone="danger">{error}</Alert>}
        <form onSubmit={handleSubmit(onSubmit)} className="space-y-4" noValidate>
          <Field label={t("newPassword")} error={formState.errors.password && t("passwordWeak")} required>
            {(p) => <Input type="password" autoComplete="new-password" {...p} {...register("password")} />}
          </Field>
          <Field label={t("confirmPassword")} error={formState.errors.confirm && t("passwordMismatch")} required>
            {(p) => <Input type="password" autoComplete="new-password" {...p} {...register("confirm")} />}
          </Field>
          <Button type="submit" size="lg" className="w-full" loading={formState.isSubmitting}>{t("resetPassword")}</Button>
        </form>
        <p className="text-center text-sm"><Link href="/login" className="text-brand-600 hover:underline">{t("backToLogin")}</Link></p>
      </CardBody>
    </Card>
  );
}
