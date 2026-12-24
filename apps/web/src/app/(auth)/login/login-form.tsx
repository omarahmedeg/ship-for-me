"use client";

import Link from "next/link";
import { useRouter } from "next/navigation";
import { useState } from "react";
import { useForm } from "react-hook-form";
import { zodResolver } from "@hookform/resolvers/zod";
import { z } from "zod";
import { useTranslations } from "next-intl";
import { ShieldCheck } from "lucide-react";
import { Alert, Button, Card, CardBody, Field, Input } from "@shipforme/ui";
import { ApiError } from "@shipforme/api-client";
import { GoogleButton } from "@/components/google-button";

const schema = z.object({
  email: z.string().trim().email(),
  password: z.string().min(1),
  code: z.string().trim().optional(),
});
type Values = z.infer<typeof schema>;
// Google already identified the user, so the hidden email and password fields stay empty.
const codeOnly = schema.extend({ email: z.string(), password: z.string() });

interface Props {
  next: string;
  google: boolean;
  /** Error code from a Google sign-in that ended on this page. */
  initialError?: string;
  /** Google accepted the user and only the second factor is missing. */
  googleTwoFactor: boolean;
}

export function LoginForm({ next, google, initialError, googleTwoFactor }: Props) {
  const t = useTranslations("auth");
  const te = useTranslations("errors");
  const router = useRouter();
  const [needsCode, setNeedsCode] = useState(googleTwoFactor);
  const [useRecovery, setUseRecovery] = useState(false);
  const [error, setError] = useState<string | null>(initialError ? te(te.has(initialError) ? initialError : "google_failed") : null);
  const [errorCode, setErrorCode] = useState<string | null>(null);
  const form = useForm<Values>({ resolver: zodResolver(googleTwoFactor && needsCode ? codeOnly : schema), defaultValues: { email: "", password: "", code: "" } });
  const viaGoogle = googleTwoFactor && needsCode;
  const { register, handleSubmit, formState } = form;
  const signUpHref = `/register${next !== "/dashboard" ? `?next=${encodeURIComponent(next)}` : ""}`;

  async function onSubmit(values: Values) {
    setError(null);
    setErrorCode(null);
    const res = await fetch(viaGoogle ? "/api/auth/google/two-factor" : "/api/auth/login", {
      method: "POST",
      headers: { "content-type": "application/json" },
      body: JSON.stringify({
        email: values.email,
        password: values.password,
        twoFactorCode: needsCode && !useRecovery ? values.code : undefined,
        recoveryCode: needsCode && useRecovery ? values.code : undefined,
      }),
    });
    const data = await res.json().catch(() => ({}));
    if (!res.ok) {
      const err = new ApiError(res.status, data.code ?? "error", data.detail ?? data.title ?? "");
      setError(te.has(err.code) ? te(err.code) : err.message || te("generic"));
      setErrorCode(err.code);
      if (viaGoogle && err.code === "google_expired") setNeedsCode(false);
      return;
    }
    if (data.requiresTwoFactor) {
      setNeedsCode(true);
      return;
    }
    router.replace(next);
    router.refresh();
  }

  return (
    <Card>
      <CardBody className="space-y-6 p-7">
        <div>
          <h1 className="font-display text-2xl font-extrabold">{needsCode ? t("twoFactorTitle") : t("loginTitle")}</h1>
          <p className="mt-1 text-sm text-muted">{needsCode ? (useRecovery ? t("recoveryHint") : t("twoFactorHint")) : t("loginSubtitle")}</p>
        </div>

        {error && (
          <Alert tone="danger">
            {error}
            {errorCode === "invalid_credentials" && (
              <>
                {" "}
                {t("invalidCredentialsHint")}{" "}
                <Link href={signUpHref} className="font-semibold underline">{t("register")}</Link>
              </>
            )}
          </Alert>
        )}

        {google && !needsCode && <GoogleButton next={next} />}

        <form onSubmit={handleSubmit(onSubmit)} className="space-y-4" noValidate>
          {!needsCode ? (
            <>
              <Field label={t("email")} error={formState.errors.email && t("emailInvalid")} required>
                {(p) => <Input type="email" autoComplete="email" inputMode="email" {...p} {...register("email")} />}
              </Field>
              <Field label={t("password")} error={formState.errors.password && t("passwordRequired")} required>
                {(p) => <Input type="password" autoComplete="current-password" {...p} {...register("password")} />}
              </Field>
              <div className="text-end text-sm">
                <Link href="/forgot-password" className="text-brand-600 hover:underline">{t("forgotPassword")}</Link>
              </div>
            </>
          ) : (
            <>
              <Field label={useRecovery ? t("recoveryCode") : t("authCode")} required>
                {(p) => (
                  <Input
                    autoFocus
                    autoComplete="one-time-code"
                    inputMode={useRecovery ? "text" : "numeric"}
                    maxLength={useRecovery ? 20 : 6}
                    className="tabular text-center text-lg tracking-widest"
                    {...p}
                    {...register("code")}
                  />
                )}
              </Field>
              <Button variant="link" onClick={() => setUseRecovery((v) => !v)}>
                {useRecovery ? t("useAuthenticator") : t("useRecovery")}
              </Button>
            </>
          )}
          <Button type="submit" size="lg" className="w-full" loading={formState.isSubmitting}>
            {needsCode && <ShieldCheck className="size-4" aria-hidden />}
            {needsCode ? t("verify") : t("login")}
          </Button>
        </form>

        <p className="text-center text-sm text-muted">
          {t("noAccount")}{" "}
          <Link href={signUpHref} className="font-semibold text-brand-600 hover:underline">
            {t("register")}
          </Link>
        </p>
      </CardBody>
    </Card>
  );
}
