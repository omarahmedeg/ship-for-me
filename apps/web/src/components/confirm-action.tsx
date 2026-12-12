"use client";

import { useRouter } from "next/navigation";
import { useState, type ReactNode } from "react";
import { useTranslations } from "next-intl";
import { Button, Dialog, DialogClose, DialogContent, DialogTrigger, Field, Textarea, toast, type ButtonProps } from "@shipforme/ui";
import { api } from "@shipforme/api-client";
import { useApiError } from "@/lib/forms";

/**
 * A button that asks for confirmation (optionally a reason) before calling the API, then refreshes the page or navigates.
 * Used for every destructive or irreversible action so the behaviour is consistent.
 */
export function ConfirmAction({
  label,
  title,
  description,
  method = "POST",
  path,
  body,
  reasonField,
  successMessage,
  redirectTo,
  variant = "danger",
  size,
  className,
  icon,
  onDone,
}: {
  label: string;
  title: string;
  description?: string;
  method?: string;
  path: string;
  body?: Record<string, unknown>;
  /** When set, a required text box is shown and its value is sent as this field. */
  reasonField?: string;
  successMessage?: string;
  redirectTo?: string;
  variant?: ButtonProps["variant"];
  size?: ButtonProps["size"];
  className?: string;
  icon?: ReactNode;
  onDone?: () => void;
}) {
  const t = useTranslations("common");
  const router = useRouter();
  const apiError = useApiError();
  const [open, setOpen] = useState(false);
  const [busy, setBusy] = useState(false);
  const [reason, setReason] = useState("");

  async function run() {
    setBusy(true);
    try {
      await api(method, path, { body: reasonField ? { ...body, [reasonField]: reason.trim() } : body });
      if (successMessage) toast.success(successMessage);
      setOpen(false);
      onDone?.();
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
      <DialogTrigger asChild>
        <Button variant={variant} size={size} className={className}>{icon}{label}</Button>
      </DialogTrigger>
      <DialogContent title={title} description={description}>
        <div className="space-y-4">
          {reasonField && (
            <Field label={t("reason")} required>
              {(p) => <Textarea {...p} value={reason} maxLength={500} onChange={(e) => setReason(e.target.value)} />}
            </Field>
          )}
          <div className="flex justify-end gap-2">
            <DialogClose asChild><Button variant="secondary">{t("cancel")}</Button></DialogClose>
            <Button variant={variant === "ghost" ? "primary" : variant} loading={busy} disabled={reasonField ? reason.trim().length < 3 : false} onClick={run}>{t("confirm")}</Button>
          </div>
        </div>
      </DialogContent>
    </Dialog>
  );
}
