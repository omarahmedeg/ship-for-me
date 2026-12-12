import Link from "next/link";
import { buttonClass } from "@shipforme/ui";

export default function NotFound() {
  return (
    <main className="grid min-h-[60vh] place-items-center p-8 text-center">
      <div>
        <p className="font-display text-6xl font-extrabold text-brand-600">404</p>
        <p className="mt-3 text-muted">That record or page doesn&apos;t exist.</p>
        <Link href="/" className={buttonClass({ className: "mt-5" })}>Back to dashboard</Link>
      </div>
    </main>
  );
}
