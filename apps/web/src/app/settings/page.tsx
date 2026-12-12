import type { Metadata } from "next";
import { getTranslations } from "next-intl/server";
import { PageHeader } from "@shipforme/ui";
import type { MyProfile, NotificationPreferences, ProfileSummary, Session, User } from "@shipforme/api-client";
import { PasswordForm, PhonePanel, ProfileForm, SessionsPanel, TwoFactorPanel } from "@/components/settings-account";
import { BlocksPanel, PreferencesPanel } from "@/components/settings-prefs";
import { sGet, sGetOrNull } from "@/lib/server-api";

export async function generateMetadata(): Promise<Metadata> {
  return { title: (await getTranslations("settings"))("title"), robots: { index: false } };
}

export default async function SettingsPage() {
  const [user, me, sessions, prefs, blocked, t] = await Promise.all([
    sGet<User>("account/me"),
    sGetOrNull<MyProfile>("profiles/me"),
    sGet<Session[]>("account/sessions"),
    sGet<NotificationPreferences>("notifications/preferences"),
    sGet<ProfileSummary[]>("profiles/me/blocks"),
    getTranslations("settings"),
  ]);

  return (
    <div className="container-page max-w-3xl py-8">
      <PageHeader title={t("title")} description={user.email} />
      <div className="space-y-6">
        <ProfileForm user={user} profile={me?.profile ?? null} />
        <PhonePanel phone={user.phone} confirmed={user.phoneConfirmed} />
        <PreferencesPanel initial={prefs} />
        <PasswordForm />
        <TwoFactorPanel enabled={user.twoFactorEnabled} />
        <SessionsPanel sessions={sessions} />
        <BlocksPanel blocked={blocked} />
      </div>
    </div>
  );
}
