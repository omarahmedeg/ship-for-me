import { Skeleton } from "@shipforme/ui";

export default function Loading() {
  return (
    <div className="container-page space-y-4 py-8" aria-busy="true" aria-live="polite">
      <Skeleton className="h-9 w-64" />
      <Skeleton className="h-5 w-96 max-w-full" />
      <div className="grid gap-4 pt-4 md:grid-cols-3">
        <Skeleton className="h-44" /><Skeleton className="h-44" /><Skeleton className="h-44" />
      </div>
    </div>
  );
}
