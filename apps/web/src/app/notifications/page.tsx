import type { Metadata } from "next";
import { getTranslations } from "next-intl/server";
import { PageHeader } from "@shipforme/ui";
import { NotificationList } from "@/components/notification-list";

export async function generateMetadata(): Promise<Metadata> {
  return { title: (await getTranslations("notifications"))("title"), robots: { index: false } };
}

export default async function NotificationsPage() {
  const t = await getTranslations("notifications");
  return (
    <div className="container-page max-w-3xl py-8">
      <PageHeader title={t("title")} />
      <NotificationList />
    </div>
  );
}
