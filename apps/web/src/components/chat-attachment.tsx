"use client";

import { useQuery } from "@tanstack/react-query";
import { FileText } from "lucide-react";
import { apiGet, type StoredFile } from "@shipforme/api-client";
import { cn } from "@shipforme/ui";

/** One attachment inside a chat bubble: an image thumbnail, or a file chip for PDFs. Access is checked by the Media service. */
export function ChatAttachment({ fileId, mine }: { fileId: string; mine: boolean }) {
  const meta = useQuery({ queryKey: ["file", fileId], queryFn: () => apiGet<StoredFile>(`files/${fileId}`), staleTime: 10 * 60_000 });
  const url = useQuery({
    queryKey: ["file-url", fileId],
    queryFn: () => apiGet<{ url: string }>(`files/${fileId}/download-url`),
    staleTime: 4 * 60_000,
    enabled: meta.isSuccess,
  });

  if (meta.isLoading || url.isLoading) return <div className="h-24 w-32 animate-pulse rounded-xl bg-black/10" />;
  if (!meta.data || !url.data) return <p className="text-xs opacity-70">Attachment unavailable</p>;

  const isImage = meta.data.contentType.startsWith("image/");
  return (
    <a
      href={url.data.url}
      target="_blank"
      rel="noopener noreferrer"
      className={cn("mb-1 block overflow-hidden rounded-xl", isImage ? "max-w-56" : "flex items-center gap-2 px-3 py-2", !isImage && (mine ? "bg-white/15" : "bg-surface"))}
    >
      {isImage ? (
        // eslint-disable-next-line @next/next/no-img-element
        <img src={url.data.url} alt={meta.data.fileName} className="max-h-56 w-full object-cover" />
      ) : (
        <>
          <FileText className="size-5 shrink-0" aria-hidden />
          <span className="min-w-0 truncate text-xs font-semibold">{meta.data.fileName}</span>
        </>
      )}
    </a>
  );
}
