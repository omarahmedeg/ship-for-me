import type { Metadata } from "next";
import { Suspense } from "react";
import { getTranslations } from "next-intl/server";
import { ChatApp } from "@/components/chat-app";

export async function generateMetadata(): Promise<Metadata> {
  return { title: (await getTranslations("chat"))("title"), robots: { index: false } };
}

export default function MessagesPage() {
  return (
    <Suspense>
      <ChatApp />
    </Suspense>
  );
}
