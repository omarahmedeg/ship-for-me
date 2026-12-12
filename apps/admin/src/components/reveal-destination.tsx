"use client";

import { useState } from "react";
import { Eye } from "lucide-react";
import { Button } from "@shipforme/ui";
import { apiGet } from "@shipforme/api-client";
import { useApiError } from "@/lib/use-api-error";

/** Payout destinations are encrypted at rest. Revealing one is an explicit, audited action, never loaded with the list. */
export function RevealDestination({ payoutId, hint }: { payoutId: string; hint: string }) {
  const apiError = useApiError();
  const [value, setValue] = useState<{ method: string; destination: string } | null>(null);
  const [busy, setBusy] = useState(false);

  if (value) return <span className="font-mono text-xs"><span className="text-muted">{value.method}: </span>{value.destination}</span>;
  return (
    <span className="inline-flex items-center gap-2">
      <span className="font-mono text-xs text-muted">{hint}</span>
      <Button
        size="sm"
        variant="ghost"
        loading={busy}
        aria-label="Reveal full destination (audited)"
        onClick={async () => {
          setBusy(true);
          try {
            const r = await apiGet<{ method: string; destination: string }>(`admin/payouts/${payoutId}/destination`);
            setValue(r);
          } catch (e) {
            apiError(e);
          } finally {
            setBusy(false);
          }
        }}
      >
        <Eye className="size-4" aria-hidden />
      </Button>
    </span>
  );
}
