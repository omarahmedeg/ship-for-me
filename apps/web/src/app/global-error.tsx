"use client";

/** Last-resort boundary when the root layout itself fails, so it can't rely on providers, i18n or the design system. */
export default function GlobalError({ error, reset }: { error: Error & { digest?: string }; reset: () => void }) {
  return (
    <html lang="en">
      <body style={{ fontFamily: "system-ui, sans-serif", display: "grid", minHeight: "100vh", placeItems: "center", margin: 0, textAlign: "center" }}>
        <div>
          <h1>Something went wrong</h1>
          <p>Please try again. If it keeps happening, contact support{error.digest ? ` with reference ${error.digest}` : ""}.</p>
          <button onClick={reset} style={{ padding: "10px 18px", fontSize: 16, cursor: "pointer" }}>Try again</button>
        </div>
      </body>
    </html>
  );
}
