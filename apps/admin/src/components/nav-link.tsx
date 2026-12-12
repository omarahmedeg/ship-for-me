"use client";

import Link from "next/link";
import { usePathname } from "next/navigation";
import { cn } from "@shipforme/ui";

export function NavLink({ href, children, compact }: { href: string; children: React.ReactNode; compact?: boolean }) {
  const path = usePathname();
  const active = href === "/" ? path === "/" : path === href || path.startsWith(`${href}/`);
  return (
    <Link
      href={href}
      aria-current={active ? "page" : undefined}
      className={cn(
        "flex items-center gap-2.5 rounded-lg px-2.5 py-2 text-sm font-medium",
        compact && "shrink-0 whitespace-nowrap",
        active ? "bg-brand-50 text-brand-700" : "text-ink-soft hover:bg-canvas",
      )}
    >
      {children}
    </Link>
  );
}
