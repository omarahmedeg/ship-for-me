"use client";

import { useQuery } from "@tanstack/react-query";
import { FileText } from "lucide-react";
import { apiGet } from "@shipforme/api-client";
import { cn } from "@shipforme/ui";

/** Shows a private file (ID document, selfie, receipt, evidence) through a short-lived presigned URL; staff access is audited server side. */
export function SecureFile({ fileId, label, className }: { fileId: string; label: string; className?: string }) {
  const { data, isLoading, isError } = useQuery({
    queryKey: ["file-url", fileId],
    queryFn: () => apiGet<{ url: string }>(`files/${fileId}/download-url`),
    staleTime: 4 * 60_000,
  });
  const box = cn("flex items-center justify-center overflow-hidden rounded-xl border border-line bg-canvas", className ?? "h-56 w-full");
  if (isLoading) return <div className={cn(box, "animate-pulse")} />;
  if (isError || !data) return <div className={cn(box, "text-sm text-danger-600")}>Couldn&apos;t load {label}</div>;
  return (
    <figure>
      <a href={data.url} target="_blank" rel="noopener noreferrer" className={box}>
        {/* eslint-disable-next-line @next/next/no-img-element */}
        <img src={data.url} alt={label} className="size-full object-contain" onError={(e) => { e.currentTarget.style.display = "none"; }} />
        <FileText className="absolute size-6 text-muted" aria-hidden />
      </a>
      <figcaption className="mt-1 text-xs text-muted">{label}</figcaption>
    </figure>
  );
}
