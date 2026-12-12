"use client";

import { useRouter } from "next/navigation";
import { useState } from "react";
import { Button, Select, toast } from "@shipforme/ui";
import { apiPost } from "@shipforme/api-client";
import { useApiError } from "@/lib/use-api-error";

const ROLES = ["user", "support", "moderator", "admin"];

export function RoleForm({ userId, current }: { userId: string; current: string }) {
  const router = useRouter();
  const apiError = useApiError();
  const [role, setRole] = useState(current);
  const [busy, setBusy] = useState(false);

  async function save() {
    if (role === "admin" && !window.confirm("Grant full Admin access? Admins can move money and change roles.")) return;
    setBusy(true);
    try {
      await apiPost(`admin/users/${userId}/role`, { role });
      toast.success(`Role set to ${role}. They'll be signed out of other sessions.`);
      router.refresh();
    } catch (e) {
      apiError(e);
    } finally {
      setBusy(false);
    }
  }

  return (
    <div className="flex items-center gap-2">
      <Select aria-label="Role" value={role} onChange={(e) => setRole(e.target.value)} className="w-40">{ROLES.map((r) => <option key={r}>{r}</option>)}</Select>
      <Button size="sm" onClick={save} loading={busy} disabled={role === current}>Save role</Button>
    </div>
  );
}
