"use client";

import { useRouter } from "next/navigation";
import { useState } from "react";
import { useTranslations } from "next-intl";
import { Avatar, Button, Card, CardBody, CardHeader, CardTitle, toast } from "@shipforme/ui";
import { apiDelete, apiPut, type NotificationPreferences, type ProfileSummary } from "@shipforme/api-client";
import { useApiError } from "@/lib/forms";
import { disablePush, enablePush } from "@/lib/push";

export function PreferencesPanel({ initial }: { initial: NotificationPreferences }) {
  const t = useTranslations("settings");
  const apiError = useApiError();
  const [prefs, setPrefs] = useState(initial);
  const [busy, setBusy] = useState(false);

  async function toggle(key: keyof NotificationPreferences) {
    const next = { ...prefs, [key]: !prefs[key] };
    setPrefs(next);
    setBusy(true);
    try {
      if (key === "push") {
        if (next.push) {
          const result = await enablePush();
          if (result !== "enabled") {
            setPrefs(prefs);
            toast.error(t(`pushErrors.${result}`));
            return;
          }
        } else {
          await disablePush();
        }
      }
      await apiPut("notifications/preferences", next);
      toast.success(t("saved"));
    } catch (e) {
      setPrefs(prefs);
      apiError(e);
    } finally {
      setBusy(false);
    }
  }

  return (
    <Card>
      <CardHeader><CardTitle>{t("notifications")}</CardTitle></CardHeader>
      <CardBody className="space-y-3">
        <p className="text-sm text-muted">{t("notificationsHint")}</p>
        {(["email", "sms", "push"] as const).map((k) => (
          <label key={k} className="flex cursor-pointer items-center justify-between gap-4 rounded-xl border border-line px-4 py-3">
            <span><span className="block text-sm font-semibold">{t(`channels.${k}`)}</span><span className="block text-xs text-muted">{t(`channelHints.${k}`)}</span></span>
            <input type="checkbox" role="switch" className="size-5 accent-brand-600" checked={prefs[k]} disabled={busy} onChange={() => toggle(k)} />
          </label>
        ))}
        <p className="text-xs text-muted">{t("criticalAlways")}</p>
      </CardBody>
    </Card>
  );
}

export function BlocksPanel({ blocked }: { blocked: ProfileSummary[] }) {
  const t = useTranslations("settings");
  const router = useRouter();
  const apiError = useApiError();
  const [busyId, setBusyId] = useState<string | null>(null);

  async function unblock(id: string) {
    setBusyId(id);
    try {
      await apiDelete(`profiles/me/blocks/${id}`);
      router.refresh();
    } catch (e) {
      apiError(e);
    } finally {
      setBusyId(null);
    }
  }

  return (
    <Card>
      <CardHeader><CardTitle>{t("blockedUsers")}</CardTitle></CardHeader>
      <CardBody className="p-0">
        {blocked.length === 0 ? (
          <p className="p-6 text-sm text-muted">{t("noBlocked")}</p>
        ) : (
          <ul className="divide-y divide-line">
            {blocked.map((b) => (
              <li key={b.userId} className="flex items-center justify-between gap-3 px-5 py-3">
                <span className="flex items-center gap-3"><Avatar name={b.fullName} size={32} /><span className="text-sm font-semibold">{b.fullName}</span></span>
                <Button variant="secondary" size="sm" loading={busyId === b.userId} onClick={() => unblock(b.userId)}>{t("unblock")}</Button>
              </li>
            ))}
          </ul>
        )}
      </CardBody>
    </Card>
  );
}
