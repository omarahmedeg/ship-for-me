"use client";

import { useRouter } from "next/navigation";
import { useState } from "react";
import { Button, Field, Input, Select, toast } from "@shipforme/ui";
import { apiPost } from "@shipforme/api-client";
import { useApiError } from "@/lib/use-api-error";

export function BlocklistForm() {
  const router = useRouter();
  const apiError = useApiError();
  const [kind, setKind] = useState("ip");
  const [value, setValue] = useState("");
  const [reason, setReason] = useState("");
  const [days, setDays] = useState("");
  const [busy, setBusy] = useState(false);

  async function add(e: React.FormEvent) {
    e.preventDefault();
    setBusy(true);
    try {
      await apiPost("admin/fraud/blocklist", {
        kind,
        value: value.trim(),
        reason: reason.trim(),
        expiresAt: days ? new Date(Date.now() + Number(days) * 86400e3).toISOString() : null,
      });
      toast.success("Added to the blocklist");
      setValue("");
      setReason("");
      setDays("");
      router.refresh();
    } catch (err) {
      apiError(err);
    } finally {
      setBusy(false);
    }
  }

  return (
    <form onSubmit={add} className="grid items-end gap-3 sm:grid-cols-[9rem_1fr_1fr_8rem_auto]">
      <Field label="Type">{(p) => <Select {...p} value={kind} onChange={(e) => setKind(e.target.value)}><option value="ip">IP address</option><option value="device">Device ID</option></Select>}</Field>
      <Field label="Value" required>{(p) => <Input {...p} value={value} onChange={(e) => setValue(e.target.value)} maxLength={200} />}</Field>
      <Field label="Reason" required>{(p) => <Input {...p} value={reason} onChange={(e) => setReason(e.target.value)} maxLength={300} />}</Field>
      <Field label="Expires (days)" hint="Blank = never">{(p) => <Input {...p} type="number" min={1} value={days} onChange={(e) => setDays(e.target.value)} />}</Field>
      <Button type="submit" loading={busy} disabled={!value.trim() || reason.trim().length < 3}>Add</Button>
    </form>
  );
}
