import { redirect } from "next/navigation";
import { Shell } from "@/components/shell";
import { currentRoles, getStaff } from "@/lib/session-server";

export default async function ConsoleLayout({ children }: { children: React.ReactNode }) {
  const [user, roles] = await Promise.all([getStaff(), currentRoles()]);
  if (!user) redirect("/login");
  return <Shell name={user.fullName} email={user.email} roles={roles} children={children} />;
}
