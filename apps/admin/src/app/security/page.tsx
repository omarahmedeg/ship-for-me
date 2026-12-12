import type { Metadata } from "next";
import { redirect } from "next/navigation";
import { getStaff } from "@/lib/session-server";
import { TwoFactorSetup } from "@/components/two-factor-setup";

export const metadata: Metadata = { title: "Secure your account" };

export default async function SecurityPage() {
  const user = await getStaff();
  if (!user) redirect("/login");
  return (
    <main className="mx-auto grid min-h-dvh max-w-xl content-center gap-4 p-4">
      <div>
        <h1 className="text-2xl font-semibold">Secure your account</h1>
        <p className="mt-1 text-sm text-muted">
          Staff accounts can move money and see identity documents, so two-factor authentication is required before you can use the console.
        </p>
      </div>
      <TwoFactorSetup enabled={user.twoFactorEnabled} />
    </main>
  );
}
