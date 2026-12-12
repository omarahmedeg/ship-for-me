"use client";

import { useQuery } from "@tanstack/react-query";
import { FileText } from "lucide-react";
import { apiGet } from "@shipforme/api-client";
import { cn } from "@shipforme/ui";

/** Shows a private file (receipt, evidence) through a short-lived presigned URL. Access is checked server side. */
export function SecureFile({ fileId, alt, className }: { fileId: string; alt: string; className?: string }) {
  const { data, isLoading } = useQuery({
    queryKey: ["file-url", fileId],
    queryFn: () => apiGet<{ url: string }>(`files/${fileId}/download-url`),
    staleTime: 4 * 60_000,
  });
  if (isLoading) return <div className={cn("animate-pulse rounded-xl bg-line/70", className ?? "h-32 w-32")} />;
  if (!data) return null;
  return (
    <a href={data.url} target="_blank" rel="noopener noreferrer" className={cn("block overflow-hidden rounded-xl border border-line bg-canvas", className ?? "h-32 w-32")}>
      {/* eslint-disable-next-line @next/next/no-img-element */}
      <img
        src={data.url}
        alt={alt}
        className="size-full object-cover"
        onError={(e) => {
          e.currentTarget.style.display = "none";
        }}
      />
      <span className="sr-only">{alt}</span>
      <FileText className="hidden" aria-hidden />
    </a>
  );
}
