"use client";

import { useQuery } from "@tanstack/react-query";
import { apiGet } from "@shipforme/api-client";
import { Avatar } from "@shipforme/ui";

/** Avatar that shows the uploaded picture when there is one and falls back to initials. */
export function UserAvatar({ name, fileId, size = 40, className }: { name: string; fileId?: string | null; size?: number; className?: string }) {
  const { data } = useQuery({
    queryKey: ["file-url", fileId],
    queryFn: () => apiGet<{ url: string }>(`files/${fileId}/download-url`),
    enabled: !!fileId,
    staleTime: 4 * 60_000,
    retry: false,
  });
  return <Avatar name={name} size={size} className={className} src={data?.url} />;
}
