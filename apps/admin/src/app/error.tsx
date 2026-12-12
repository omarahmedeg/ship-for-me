"use client";

import { Button } from "@shipforme/ui";

export default function ErrorPage({ error, reset }: { error: Error & { digest?: string }; reset: () => void }) {
  return (
    <main className="grid min-h-[60vh] place-items-center p-8 text-center">
      <div>
        <h1 className="text-2xl font-bold">Something went wrong</h1>
        <p className="mt-2 text-muted">The request failed. {error.digest ? <>Reference <code className="rounded bg-canvas px-1.5 py-0.5">{error.digest}</code> is in the server log.</> : null}</p>
        <Button className="mt-5" onClick={reset}>Try again</Button>
      </div>
    </main>
  );
}
