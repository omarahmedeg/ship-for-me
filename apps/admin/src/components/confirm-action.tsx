"use client";

import { useRouter } from "next/navigation";
import { useState, type ReactNode } from "react";
import { Button, Dialog, DialogClose, DialogContent, DialogTrigger, Field, Input, Textarea, toast, type ButtonProps } from "@shipforme/ui";
import { api } from "@shipforme/api-client";
import { useApiError } from "@/lib/use-api-error";

/**
 * A button that asks for confirmation before calling the API, then refreshes the page. Every state-changing action in the
 * console uses it so staff always see what is about to happen and, where it matters, must write down why (it lands in the audit log).
 */
export function ConfirmAction({
  label, title, description, method = "POST", path, body, reasonField, reasonRequired = true, extraField, successMessage, redirectTo, variant = "danger", size = "sm", className, icon,
}: {
  label: string;
  title: string;
  description?: string;
  method?: string;
  path: string;
  body?: Record<string, unknown>;
  reasonField?: string;
  reasonRequired?: boolean;
  /** A second single-line input, e.g. a payout reference. */
  extraField?: { name: string; label: string; required?: boolean };
  successMessage?: string;
  redirectTo?: string;
  variant?: ButtonProps["variant"];
  size?: ButtonProps["size"];
  className?: string;
  icon?: ReactNode;
}) {
  const router = useRouter();
  const apiError = useApiError();
  const [open, setOpen] = useState(false);
  const [busy, setBusy] = useState(false);
  const [reason, setReason] = useState("");
  const [extra, setExtra] = useState("");

  const valid = (!reasonField || !reasonRequired || reason.trim().length >= 3) && (!extraField || !extraField.required || extra.trim().length > 0);

  async function run() {
    setBusy(true);
    try {
      const payload = { ...body, ...(reasonField ? { [reasonField]: reason.trim() || null } : {}), ...(extraField ? { [extraField.name]: extra.trim() } : {}) };
      await api(method, path, { body: Object.keys(payload).length ? payload : undefined });
      if (successMessage) toast.success(successMessage);
      setOpen(false);
      setReason("");
      setExtra("");
      if (redirectTo) router.push(redirectTo);
      router.refresh();
    } catch (e) {
      apiError(e);
    } finally {
      setBusy(false);
    }
  }

  return (
    <Dialog open={open} onOpenChange={setOpen}>
      <DialogTrigger asChild><Button variant={variant} size={size} className={className}>{icon}{label}</Button></DialogTrigger>
      <DialogContent title={title} description={description}>
        <div className="space-y-4">
          {extraField && <Field label={extraField.label} required={extraField.required}>{(p) => <Input {...p} value={extra} maxLength={120} onChange={(e) => setExtra(e.target.value)} />}</Field>}
          {reasonField && <Field label={reasonRequired ? "Reason (recorded in the audit log)" : "Note (optional)"} required={reasonRequired}>{(p) => <Textarea {...p} value={reason} maxLength={500} onChange={(e) => setReason(e.target.value)} />}</Field>}
          <div className="flex justify-end gap-2">
            <DialogClose asChild><Button variant="secondary">Cancel</Button></DialogClose>
            <Button variant={variant === "ghost" ? "primary" : variant} loading={busy} disabled={!valid} onClick={run}>Confirm</Button>
          </div>
        </div>
      </DialogContent>
    </Dialog>
  );
}
