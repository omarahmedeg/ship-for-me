"use client";

import { useRouter } from "next/navigation";
import { useState } from "react";
import { useTranslations } from "next-intl";
import { Alert, Button, Field, Select, Textarea, toast } from "@shipforme/ui";
import { DISPUTE_REASONS, FilePurpose, apiPost, type Dispute } from "@shipforme/api-client";
import { FileUploader, type UploadedFile } from "./file-uploader";
import { useApiError } from "@/lib/forms";

export function OpenDisputeForm({ orderId }: { orderId: string }) {
  const t = useTranslations("disputes");
  const router = useRouter();
  const apiError = useApiError();
  const [reason, setReason] = useState<string>(DISPUTE_REASONS[0]);
  const [description, setDescription] = useState("");
  const [files, setFiles] = useState<UploadedFile[]>([]);
  const [busy, setBusy] = useState(false);

  async function submit(e: React.FormEvent) {
    e.preventDefault();
    setBusy(true);
    try {
      const d = await apiPost<Dispute>("disputes", { orderId, reason, description: description.trim(), fileIds: files.map((f) => f.id) });
      toast.success(t("opened"));
      router.push(`/disputes/${d.id}`);
    } catch (err) {
      apiError(err);
      setBusy(false);
    }
  }

  return (
    <form onSubmit={submit} className="space-y-5">
      <Alert tone="info">{t("beforeOpening")}</Alert>
      <Field label={t("reason")} required>
        {(p) => <Select {...p} value={reason} onChange={(e) => setReason(e.target.value)}>{DISPUTE_REASONS.map((r) => <option key={r} value={r}>{t(`reasons.${r}`)}</option>)}</Select>}
      </Field>
      <Field label={t("whatHappened")} hint={t("whatHappenedHint")} required>
        {(p) => <Textarea {...p} className="min-h-40" maxLength={4000} value={description} onChange={(e) => setDescription(e.target.value)} />}
      </Field>
      <div>
        <p className="mb-1.5 text-sm font-medium">{t("evidence")}</p>
        <FileUploader purpose={FilePurpose.DisputeEvidence} value={files} onChange={setFiles} multiple max={5} allowPdf />
      </div>
      <Button type="submit" size="lg" loading={busy} disabled={description.trim().length < 20}>{t("openDispute")}</Button>
    </form>
  );
}

export function DisputeReply({ disputeId }: { disputeId: string }) {
  const t = useTranslations("disputes");
  const router = useRouter();
  const apiError = useApiError();
  const [body, setBody] = useState("");
  const [files, setFiles] = useState<UploadedFile[]>([]);
  const [busy, setBusy] = useState(false);

  async function submit(e: React.FormEvent) {
    e.preventDefault();
    setBusy(true);
    try {
      await apiPost(`disputes/${disputeId}/messages`, { body: body.trim(), fileIds: files.map((f) => f.id) });
      setBody("");
      setFiles([]);
      router.refresh();
    } catch (err) {
      apiError(err);
    } finally {
      setBusy(false);
    }
  }

  return (
    <form onSubmit={submit} className="space-y-3">
      <Field label={t("reply")}>{(p) => <Textarea {...p} maxLength={4000} value={body} onChange={(e) => setBody(e.target.value)} />}</Field>
      <FileUploader purpose={FilePurpose.DisputeEvidence} value={files} onChange={setFiles} multiple max={5} allowPdf />
      <Button type="submit" loading={busy} disabled={body.trim().length < 2}>{t("send")}</Button>
    </form>
  );
}
