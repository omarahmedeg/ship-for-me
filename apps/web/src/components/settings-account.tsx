"use client";

import { useRouter } from "next/navigation";
import { useState } from "react";
import { useForm } from "react-hook-form";
import { zodResolver } from "@hookform/resolvers/zod";
import { z } from "zod";
import { useLocale, useTranslations } from "next-intl";
import { QRCodeSVG } from "qrcode.react";
import { Copy, ShieldCheck } from "lucide-react";
import { Alert, Avatar, Badge, Button, Card, CardBody, CardHeader, CardTitle, Field, Input, Textarea, toast } from "@shipforme/ui";
import { apiDelete, apiPost, apiPut, type MyProfile, type RecoveryCodes, type Session, type TwoFactorSetup, type User } from "@shipforme/api-client";
import { CountrySelect } from "./country-select";
import { FileUploader, type UploadedFile } from "./file-uploader";
import { UserAvatar } from "./user-avatar";
import { setLocale } from "@/app/actions";
import { useApiError } from "@/lib/forms";
import { normalizePhone } from "@/lib/phone";
import { formatDateTime } from "@/lib/format";

// ------------------------------------------------------------------------------------------ profile

const profileSchema = z.object({
  fullName: z.string().trim().min(2).max(100),
  bio: z.string().max(500).optional(),
  country: z.string().optional(),
  city: z.string().max(100).optional(),
  languages: z.string().max(100).optional(),
  locale: z.enum(["en", "ar"]),
});
type ProfileValues = z.infer<typeof profileSchema>;

export function ProfileForm({ user, profile }: { user: User; profile: MyProfile["profile"] | null }) {
  const t = useTranslations("settings");
  const router = useRouter();
  const apiError = useApiError();
  const currentLocale = useLocale();
  const [avatarId, setAvatarId] = useState<string | null>(profile?.avatarFileId ?? null);
  const [avatarPreview, setAvatarPreview] = useState<string | null>(null);
  const { register, handleSubmit, formState } = useForm<ProfileValues>({
    resolver: zodResolver(profileSchema),
    defaultValues: {
      fullName: user.fullName,
      bio: profile?.bio ?? "",
      country: profile?.country ?? "",
      city: profile?.city ?? "",
      languages: (profile?.languages ?? []).join(", "),
      locale: (user.locale === "ar" ? "ar" : "en"),
    },
  });

  async function onSubmit(v: ProfileValues) {
    try {
      await apiPut("account/me", { fullName: v.fullName, locale: v.locale });
      await apiPut("profiles/me", {
        bio: v.bio?.trim() || null,
        country: v.country || null,
        city: v.city?.trim() || null,
        languages: (v.languages ?? "").split(",").map((x) => x.trim()).filter(Boolean).slice(0, 8),
        avatarFileId: avatarId,
      });
      if (v.locale !== currentLocale) await setLocale(v.locale);
      toast.success(t("saved"));
      router.refresh();
    } catch (e) {
      apiError(e);
    }
  }

  return (
    <Card>
      <CardHeader><CardTitle>{t("profile")}</CardTitle></CardHeader>
      <CardBody>
        <form onSubmit={handleSubmit(onSubmit)} className="grid gap-4 sm:grid-cols-2" noValidate>
          <div className="flex items-center gap-4 sm:col-span-2">
            {avatarPreview ? <Avatar name={user.fullName} size={72} src={avatarPreview} /> : <UserAvatar name={user.fullName} fileId={avatarId} size={72} />}
            <FileUploader purpose="avatar" value={[]} label={t("profilePhoto")} onChange={(files: UploadedFile[]) => { const f = files[0]; if (f) { setAvatarId(f.id); setAvatarPreview(f.previewUrl ?? null); } }} />
          </div>
          <Field label={t("fullName")} error={formState.errors.fullName && t("invalid")} required>{(p) => <Input {...p} autoComplete="name" {...register("fullName")} />}</Field>
          <Field label={t("language")}>{(p) => (
            <select {...p} className="h-10 w-full rounded-xl border border-line bg-surface px-3 text-sm" {...register("locale")}>
              <option value="en">English</option>
              <option value="ar">العربية</option>
            </select>
          )}</Field>
          <Field label={t("country")}>{(p) => <CountrySelect {...p} {...register("country")} />}</Field>
          <Field label={t("city")}>{(p) => <Input {...p} {...register("city")} />}</Field>
          <Field className="sm:col-span-2" label={t("spokenLanguages")} hint={t("spokenLanguagesHint")}>{(p) => <Input {...p} {...register("languages")} />}</Field>
          <Field className="sm:col-span-2" label={t("bio")} hint={t("bioHint")} error={formState.errors.bio && t("invalid")}>{(p) => <Textarea {...p} maxLength={500} {...register("bio")} />}</Field>
          <div className="sm:col-span-2"><Button type="submit" loading={formState.isSubmitting}>{t("save")}</Button></div>
        </form>
      </CardBody>
    </Card>
  );
}

// ------------------------------------------------------------------------------------------ password

const passwordSchema = z
  .object({ currentPassword: z.string().min(1), newPassword: z.string().min(10).regex(/[a-z]/).regex(/[A-Z]/).regex(/[0-9]/), confirm: z.string() })
  .refine((v) => v.newPassword === v.confirm, { path: ["confirm"] });
type PasswordValues = z.infer<typeof passwordSchema>;

export function PasswordForm() {
  const t = useTranslations("settings");
  const ta = useTranslations("auth");
  const apiError = useApiError();
  const router = useRouter();
  const { register, handleSubmit, reset, formState } = useForm<PasswordValues>({ resolver: zodResolver(passwordSchema) });

  async function onSubmit(v: PasswordValues) {
    try {
      await apiPost("account/change-password", { currentPassword: v.currentPassword, newPassword: v.newPassword });
      toast.success(t("passwordChanged"));
      reset();
      // Changing the password revokes every session, including this one, so sign in again.
      await fetch("/api/auth/logout", { method: "POST" });
      router.replace("/login");
      router.refresh();
    } catch (e) {
      apiError(e);
    }
  }

  return (
    <Card>
      <CardHeader><CardTitle>{t("changePassword")}</CardTitle></CardHeader>
      <CardBody>
        <form onSubmit={handleSubmit(onSubmit)} className="grid max-w-md gap-4" noValidate>
          <Field label={t("currentPassword")} error={formState.errors.currentPassword && ta("passwordRequired")} required>{(p) => <Input {...p} type="password" autoComplete="current-password" {...register("currentPassword")} />}</Field>
          <Field label={ta("newPassword")} hint={ta("passwordRules")} error={formState.errors.newPassword && ta("passwordWeak")} required>{(p) => <Input {...p} type="password" autoComplete="new-password" {...register("newPassword")} />}</Field>
          <Field label={ta("confirmPassword")} error={formState.errors.confirm && ta("passwordMismatch")} required>{(p) => <Input {...p} type="password" autoComplete="new-password" {...register("confirm")} />}</Field>
          <p className="text-xs text-muted">{t("passwordLogoutNote")}</p>
          <div><Button type="submit" loading={formState.isSubmitting}>{t("changePassword")}</Button></div>
        </form>
      </CardBody>
    </Card>
  );
}

// ------------------------------------------------------------------------------------------ two-factor

export function TwoFactorPanel({ enabled }: { enabled: boolean }) {
  const t = useTranslations("settings");
  const router = useRouter();
  const apiError = useApiError();
  const [setup, setSetup] = useState<TwoFactorSetup | null>(null);
  const [code, setCode] = useState("");
  const [password, setPassword] = useState("");
  const [recovery, setRecovery] = useState<string[] | null>(null);
  const [busy, setBusy] = useState(false);
  const [disabling, setDisabling] = useState(false);

  async function begin() {
    setBusy(true);
    try {
      setSetup(await apiPost<TwoFactorSetup>("account/2fa/setup"));
    } catch (e) {
      apiError(e);
    } finally {
      setBusy(false);
    }
  }

  async function enable() {
    setBusy(true);
    try {
      const res = await apiPost<RecoveryCodes>("account/2fa/enable", { code: code.trim() });
      setRecovery(res.recoveryCodes);
      setSetup(null);
      setCode("");
      toast.success(t("twoFactorOn"));
      router.refresh();
    } catch (e) {
      apiError(e);
    } finally {
      setBusy(false);
    }
  }

  async function disable() {
    setBusy(true);
    try {
      await apiPost("account/2fa/disable", { password, code: code.trim() });
      toast.success(t("twoFactorOff"));
      setDisabling(false);
      setPassword("");
      setCode("");
      router.refresh();
    } catch (e) {
      apiError(e);
    } finally {
      setBusy(false);
    }
  }

  return (
    <Card>
      <CardHeader>
        <CardTitle className="flex items-center gap-2"><ShieldCheck className="size-4" aria-hidden />{t("twoFactor")}{enabled && <Badge tone="success">{t("enabled")}</Badge>}</CardTitle>
      </CardHeader>
      <CardBody className="space-y-4">
        <p className="text-sm text-muted">{t("twoFactorHint")}</p>

        {recovery && (
          <Alert tone="warning" title={t("recoveryTitle")}>
            <p>{t("recoveryBody")}</p>
            <ul className="tabular mt-3 grid grid-cols-2 gap-2 font-mono text-sm" dir="ltr">{recovery.map((c) => <li key={c} className="rounded bg-surface px-2 py-1">{c}</li>)}</ul>
            <Button variant="secondary" size="sm" className="mt-3" onClick={() => { navigator.clipboard.writeText(recovery.join("\n")); toast.success(t("copied")); }}><Copy className="size-4" aria-hidden />{t("copy")}</Button>
          </Alert>
        )}

        {!enabled && !setup && <Button loading={busy} onClick={begin}>{t("enableTwoFactor")}</Button>}

        {setup && (
          <div className="space-y-4">
            <ol className="list-decimal space-y-1 ps-5 text-sm text-ink-soft"><li>{t("twoFactorStep1")}</li><li>{t("twoFactorStep2")}</li></ol>
            <div className="flex flex-wrap items-center gap-5">
              <div className="rounded-xl bg-white p-3"><QRCodeSVG value={setup.otpAuthUri} size={148} /></div>
              <div className="text-sm"><p className="text-muted">{t("orEnterKey")}</p><p className="mt-1 break-all font-mono font-semibold" dir="ltr">{setup.sharedKey}</p></div>
            </div>
            <Field label={t("sixDigitCode")} required>{(p) => <Input {...p} dir="ltr" inputMode="numeric" maxLength={6} className="max-w-48 text-center tracking-widest" value={code} onChange={(e) => setCode(e.target.value.replace(/\D/g, ""))} />}</Field>
            <div className="flex gap-2"><Button loading={busy} disabled={code.length !== 6} onClick={enable}>{t("verifyAndEnable")}</Button><Button variant="secondary" onClick={() => setSetup(null)}>{t("cancel")}</Button></div>
          </div>
        )}

        {enabled && !disabling && <Button variant="secondary" onClick={() => setDisabling(true)}>{t("disableTwoFactor")}</Button>}
        {enabled && disabling && (
          <div className="max-w-sm space-y-3">
            <Field label={t("currentPassword")} required>{(p) => <Input {...p} type="password" autoComplete="current-password" value={password} onChange={(e) => setPassword(e.target.value)} />}</Field>
            <Field label={t("sixDigitCode")} required>{(p) => <Input {...p} dir="ltr" inputMode="numeric" maxLength={6} value={code} onChange={(e) => setCode(e.target.value.replace(/\D/g, ""))} />}</Field>
            <div className="flex gap-2"><Button variant="danger" loading={busy} disabled={!password || code.length !== 6} onClick={disable}>{t("disableTwoFactor")}</Button><Button variant="secondary" onClick={() => setDisabling(false)}>{t("cancel")}</Button></div>
          </div>
        )}
      </CardBody>
    </Card>
  );
}

// ------------------------------------------------------------------------------------------ phone

export function PhonePanel({ phone, confirmed }: { phone?: string | null; confirmed: boolean }) {
  const t = useTranslations("settings");
  const router = useRouter();
  const apiError = useApiError();
  const [number, setNumber] = useState(phone ?? "");
  const [code, setCode] = useState("");
  const [sent, setSent] = useState(false);
  const [busy, setBusy] = useState(false);

  async function send() {
    setBusy(true);
    try {
      await apiPost("account/phone/otp", { phone: normalizePhone(number) });
      setSent(true);
      toast.success(t("codeSent"));
    } catch (e) {
      apiError(e);
    } finally {
      setBusy(false);
    }
  }

  async function verify() {
    setBusy(true);
    try {
      await apiPost("account/phone/verify", { phone: normalizePhone(number), code: code.trim() });
      toast.success(t("phoneVerified"));
      setSent(false);
      router.refresh();
    } catch (e) {
      apiError(e);
    } finally {
      setBusy(false);
    }
  }

  return (
    <Card>
      <CardHeader><CardTitle className="flex items-center gap-2">{t("phone")}{confirmed && <Badge tone="success">{t("verified")}</Badge>}</CardTitle></CardHeader>
      <CardBody className="max-w-md space-y-3">
        <Field label={t("phoneNumber")} hint={t("phoneHint")}>{(p) => <Input {...p} type="tel" dir="ltr" placeholder="+20 100 000 0000" value={number} onChange={(e) => setNumber(e.target.value)} />}</Field>
        {!sent ? (
          <Button variant="secondary" loading={busy} disabled={number.trim().length < 7} onClick={send}>{confirmed && number === phone ? t("verifyAgain") : t("sendCode")}</Button>
        ) : (
          <>
            <Field label={t("sixDigitCode")}>{(p) => <Input {...p} dir="ltr" inputMode="numeric" maxLength={6} value={code} onChange={(e) => setCode(e.target.value.replace(/\D/g, ""))} />}</Field>
            <Button loading={busy} disabled={code.length < 4} onClick={verify}>{t("verify")}</Button>
          </>
        )}
      </CardBody>
    </Card>
  );
}

// ------------------------------------------------------------------------------------------ sessions

export function SessionsPanel({ sessions }: { sessions: Session[] }) {
  const t = useTranslations("settings");
  const locale = useLocale();
  const router = useRouter();
  const apiError = useApiError();
  const [busyId, setBusyId] = useState<string | null>(null);

  async function revoke(id: string) {
    setBusyId(id);
    try {
      await apiDelete(`account/sessions/${id}`);
      toast.success(t("sessionRevoked"));
      router.refresh();
    } catch (e) {
      apiError(e);
    } finally {
      setBusyId(null);
    }
  }

  return (
    <Card>
      <CardHeader><CardTitle>{t("sessions")}</CardTitle></CardHeader>
      <CardBody className="p-0">
        <ul className="divide-y divide-line">
          {sessions.map((s) => (
            <li key={s.id} className="flex flex-wrap items-center justify-between gap-3 px-5 py-4">
              <div className="min-w-0">
                <p className="truncate text-sm font-semibold">{summarizeAgent(s.userAgent)} {s.current && <Badge tone="brand" className="ms-1">{t("thisDevice")}</Badge>}</p>
                <p className="text-xs text-muted">{s.ipAddress ?? "—"} · {formatDateTime(s.createdAt, locale)}</p>
              </div>
              {!s.current && <Button variant="ghost" size="sm" loading={busyId === s.id} onClick={() => revoke(s.id)}>{t("signOut")}</Button>}
            </li>
          ))}
        </ul>
      </CardBody>
    </Card>
  );
}

function summarizeAgent(ua?: string | null) {
  if (!ua) return "Unknown device";
  const browser = /Edg\//.test(ua) ? "Edge" : /Chrome\//.test(ua) ? "Chrome" : /Firefox\//.test(ua) ? "Firefox" : /Safari\//.test(ua) ? "Safari" : "Browser";
  const os = /Windows/.test(ua) ? "Windows" : /Android/.test(ua) ? "Android" : /iPhone|iPad/.test(ua) ? "iOS" : /Mac OS/.test(ua) ? "macOS" : /Linux/.test(ua) ? "Linux" : "";
  return os ? `${browser} · ${os}` : browser;
}
