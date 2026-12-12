"use client";

import { useRef, useState } from "react";
import { FileText, ImagePlus, Loader2, X } from "lucide-react";
import { useTranslations } from "next-intl";
import { Button, cn, toast } from "@shipforme/ui";
import { apiPost } from "@shipforme/api-client";
import type { UploadUrl } from "@shipforme/api-client";
import { useApiError } from "@/lib/forms";

export interface UploadedFile {
  id: string;
  name: string;
  contentType: string;
  previewUrl?: string;
}

const IMAGE_TYPES = ["image/jpeg", "image/png", "image/webp"];

/**
 * Direct-to-storage upload: ask the Media service for a presigned URL, PUT the bytes straight to object storage,
 * then tell the service to verify and scan the file. File bytes never pass through the web app.
 */
export function FileUploader({
  purpose,
  value,
  onChange,
  multiple = false,
  max = 1,
  allowPdf = false,
  maxMb = 10,
  label,
  disabled,
}: {
  purpose: string;
  value: UploadedFile[];
  onChange: (files: UploadedFile[]) => void;
  multiple?: boolean;
  max?: number;
  allowPdf?: boolean;
  maxMb?: number;
  label?: string;
  disabled?: boolean;
}) {
  const t = useTranslations("common");
  const tu = useTranslations("kyc");
  const apiError = useApiError();
  const input = useRef<HTMLInputElement>(null);
  const [busy, setBusy] = useState(false);
  const accepted = allowPdf ? [...IMAGE_TYPES, "application/pdf"] : IMAGE_TYPES;

  async function upload(file: File) {
    if (!accepted.includes(file.type)) {
      toast.error(tu("fileTypeInvalid"));
      return null;
    }
    if (file.size > maxMb * 1024 * 1024) {
      toast.error(tu("fileTooLarge", { mb: maxMb }));
      return null;
    }
    const target = await apiPost<UploadUrl>("files/upload-url", { purpose, fileName: file.name, contentType: file.type, sizeBytes: file.size });
    const put = await fetch(target.uploadUrl, { method: "PUT", headers: target.headers, body: file });
    if (!put.ok) throw new Error("upload_failed");
    await apiPost(`files/${target.fileId}/complete`);
    return { id: target.fileId, name: file.name, contentType: file.type, previewUrl: file.type.startsWith("image/") ? URL.createObjectURL(file) : undefined } satisfies UploadedFile;
  }

  async function onPick(list: FileList | null) {
    if (!list?.length) return;
    setBusy(true);
    try {
      const next = [...value];
      for (const file of Array.from(list).slice(0, Math.max(0, max - value.length))) {
        const done = await upload(file);
        if (done) next.push(done);
      }
      onChange(multiple ? next : next.slice(-1));
    } catch (e) {
      apiError(e);
    } finally {
      setBusy(false);
      if (input.current) input.current.value = "";
    }
  }

  const full = multiple ? value.length >= max : false;

  return (
    <div className="space-y-2">
      <div className="flex flex-wrap gap-3">
        {value.map((f) => (
          <div key={f.id} className="group relative size-24 overflow-hidden rounded-xl border border-line bg-canvas">
            {f.previewUrl ? (
              // eslint-disable-next-line @next/next/no-img-element
              <img src={f.previewUrl} alt={f.name} className="size-full object-cover" />
            ) : (
              <div className="flex size-full flex-col items-center justify-center gap-1 p-2 text-center text-[11px] text-muted">
                <FileText className="size-6" aria-hidden />
                <span className="line-clamp-2 break-all">{f.name}</span>
              </div>
            )}
            <button
              type="button"
              onClick={() => onChange(value.filter((x) => x.id !== f.id))}
              className="absolute end-1 top-1 rounded-full bg-ink/70 p-1 text-white opacity-0 transition focus-visible:opacity-100 group-hover:opacity-100"
              aria-label={t("delete")}
            >
              <X className="size-3" aria-hidden />
            </button>
          </div>
        ))}
        {!full && (multiple || value.length === 0) && (
          <button
            type="button"
            disabled={busy || disabled}
            onClick={() => input.current?.click()}
            className={cn("flex size-24 flex-col items-center justify-center gap-1 rounded-xl border-2 border-dashed border-line text-xs text-muted transition hover:border-brand-500 hover:text-brand-600 disabled:opacity-60")}
          >
            {busy ? <Loader2 className="size-5 animate-spin" aria-hidden /> : <ImagePlus className="size-5" aria-hidden />}
            {label ?? tu("upload")}
          </button>
        )}
      </div>
      <input
        ref={input}
        type="file"
        hidden
        multiple={multiple}
        accept={accepted.join(",")}
        onChange={(e) => onPick(e.target.files)}
      />
      {multiple && max > 1 && <p className="text-xs text-muted">{tu("fileLimits", { max, mb: maxMb })}</p>}
      {value.length > 0 && !multiple && (
        <Button variant="link" size="sm" onClick={() => onChange([])}>{t("clear")}</Button>
      )}
    </div>
  );
}
