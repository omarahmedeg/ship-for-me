import Link from "next/link";

export function Logo({ className = "" }: { className?: string }) {
  return (
    <Link href="/" className={`inline-flex items-center gap-2 font-display text-lg font-extrabold tracking-tight ${className}`} aria-label="Ship For Me">
      <span className="flex size-8 items-center justify-center rounded-xl bg-brand-600 text-white" aria-hidden>
        <svg viewBox="0 0 24 24" className="size-5" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round">
          <path d="M3 8.5 12 4l9 4.5v7L12 20l-9-4.5v-7Z" />
          <path d="M3 8.5 12 13l9-4.5M12 13v7" />
        </svg>
      </span>
      <span>
        Ship<span className="text-accent-500">For</span>Me
      </span>
    </Link>
  );
}
