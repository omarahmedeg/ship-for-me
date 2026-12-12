"use client";

import { useRouter } from "next/navigation";
import { useState } from "react";
import { Button, Input, toast } from "@shipforme/ui";
import { apiPut, type FeatureFlag } from "@shipforme/api-client";
import { useApiError } from "@/lib/use-api-error";

export function FlagRow({ flag, canEdit }: { flag: FeatureFlag; canEdit: boolean }) {
  const router = useRouter();
  const apiError = useApiError();
  const [enabled, setEnabled] = useState(flag.enabled);
  const [rollout, setRollout] = useState(String(flag.rolloutPercent));
  const [busy, setBusy] = useState(false);
  const dirty = enabled !== flag.enabled || Number(rollout) !== flag.rolloutPercent;

  async function save() {
    const pct = Math.round(Number(rollout));
    if (!(pct >= 0 && pct <= 100)) return toast.error("Rollout must be between 0 and 100.");
    if (flag.key === "maintenance" && enabled && !window.confirm("Turn on maintenance mode? Members will see a banner and writes are blocked.")) return;
    setBusy(true);
    try {
      await apiPut(`admin/flags/${flag.key}`, { description: flag.description, enabled, rolloutPercent: pct });
      toast.success(`${flag.key} saved`);
      router.refresh();
    } catch (e) {
      apiError(e);
    } finally {
      setBusy(false);
    }
  }

  return (
    <li className="flex flex-wrap items-center gap-4 py-3">
      <div className="min-w-0 flex-1">
        <p className="font-mono text-sm font-semibold">{flag.key}</p>
        <p className="text-sm text-muted">{flag.description}</p>
      </div>
      <label className="flex items-center gap-2 text-sm">
        <input type="checkbox" role="switch" className="size-5 accent-brand-600" checked={enabled} disabled={!canEdit} onChange={(e) => setEnabled(e.target.checked)} />
        {enabled ? "On" : "Off"}
      </label>
      <label className="flex items-center gap-2 text-sm text-muted">
        Rollout
        <Input type="number" min={0} max={100} className="w-20" value={rollout} disabled={!canEdit} onChange={(e) => setRollout(e.target.value)} aria-label={`${flag.key} rollout percent`} />%
      </label>
      {canEdit && <Button size="sm" onClick={save} loading={busy} disabled={!dirty}>Save</Button>}
    </li>
  );
}
