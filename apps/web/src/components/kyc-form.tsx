"use client";

import { useRouter } from "next/navigation";
import { useState } from "react";
import { useTranslations } from "next-intl";
import { Button, Field, Input, Select, toast } from "@shipforme/ui";
import { DOCUMENT_TYPES, FilePurpose, apiPost } from "@shipforme/api-client";
import { CountrySelect } from "./country-select";
import { FileUploader, type UploadedFile } from "./file-uploader";
import { useApiError } from "@/lib/forms";

export function KycForm() {
  const t = useTranslations("kyc");
  const router = useRouter();
  const apiError = useApiError();
  const [documentType, setDocumentType] = useState<string>("Passport");
  const [country, setCountry] = useState("");
  const [number, setNumber] = useState("");
  const [front, setFront] = useState<UploadedFile[]>([]);
  const [back, setBack] = useState<UploadedFile[]>([]);
  const [selfie, setSelfie] = useState<UploadedFile[]>([]);
  const [busy, setBusy] = useState(false);

  const needsBack = documentType !== "Passport";
  const ready = country && number.trim().length >= 4 && front.length === 1 && selfie.length === 1 && (!needsBack || back.length === 1);

  async function submit(e: React.FormEvent) {
    e.preventDefault();
    setBusy(true);
    try {
      await apiPost("kyc", {
        documentType,
        countryOfIssue: country,
        documentNumber: number.trim(),
        frontFileId: front[0]!.id,
        backFileId: needsBack ? back[0]!.id : null,
        selfieFileId: selfie[0]!.id,
      });
      toast.success(t("submitted"));
      router.refresh();
    } catch (err) {
      apiError(err);
    } finally {
      setBusy(false);
    }
  }

  return (
    <form onSubmit={submit} className="space-y-6">
      <div className="grid gap-4 sm:grid-cols-2">
        <Field label={t("documentType")} required>
          {(p) => <Select {...p} value={documentType} onChange={(e) => setDocumentType(e.target.value)}>{DOCUMENT_TYPES.map((d) => <option key={d} value={d}>{t(`docTypes.${d}`)}</option>)}</Select>}
        </Field>
        <Field label={t("countryOfIssue")} required>{(p) => <CountrySelect {...p} value={country} onChange={(e) => setCountry(e.target.value)} />}</Field>
        <Field className="sm:col-span-2" label={t("documentNumber")} hint={t("documentNumberHint")} required>
          {(p) => <Input {...p} dir="ltr" autoComplete="off" maxLength={40} value={number} onChange={(e) => setNumber(e.target.value)} />}
        </Field>
      </div>

      <div className="grid gap-6 sm:grid-cols-3">
        <div>
          <p className="mb-1.5 text-sm font-medium">{t("front")} <span className="text-danger-600" aria-hidden>*</span></p>
          <FileUploader purpose={FilePurpose.KycDocument} value={front} onChange={setFront} allowPdf />
        </div>
        {needsBack && (
          <div>
            <p className="mb-1.5 text-sm font-medium">{t("back")} <span className="text-danger-600" aria-hidden>*</span></p>
            <FileUploader purpose={FilePurpose.KycDocument} value={back} onChange={setBack} allowPdf />
          </div>
        )}
        <div>
          <p className="mb-1.5 text-sm font-medium">{t("selfie")} <span className="text-danger-600" aria-hidden>*</span></p>
          <FileUploader purpose={FilePurpose.KycSelfie} value={selfie} onChange={setSelfie} />
          <p className="mt-1.5 text-xs text-muted">{t("selfieHint")}</p>
        </div>
      </div>

      <p className="text-xs text-muted">{t("privacyNote")}</p>
      <Button type="submit" size="lg" loading={busy} disabled={!ready}>{t("submit")}</Button>
    </form>
  );
}
