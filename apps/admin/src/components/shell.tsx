import Link from "next/link";
import { Activity, Banknote, FileSearch, Flag, Gavel, LayoutDashboard, Package, ShieldAlert, ShieldCheck, Users, Wallet, Waypoints } from "lucide-react";
import { Avatar } from "@shipforme/ui";
import { SignOutButton } from "./sign-out";
import { NavLink } from "./nav-link";

const NAV: { heading: string; items: { href: string; label: string; icon: React.ComponentType<{ className?: string }>; adminOnly?: boolean }[] }[] = [
  { heading: "Overview", items: [{ href: "/", label: "Dashboard", icon: LayoutDashboard }] },
  {
    heading: "Trust & safety",
    items: [
      { href: "/kyc", label: "Verification", icon: ShieldCheck },
      { href: "/disputes", label: "Disputes", icon: Gavel },
      { href: "/fraud", label: "Fraud & risk", icon: ShieldAlert },
      { href: "/moderation", label: "Moderation", icon: Flag },
    ],
  },
  {
    heading: "Marketplace",
    items: [
      { href: "/orders", label: "Orders", icon: Package },
      { href: "/listings", label: "Trips & requests", icon: Waypoints },
      { href: "/users", label: "Users", icon: Users },
    ],
  },
  {
    heading: "Finance",
    items: [
      { href: "/payouts", label: "Payouts", icon: Banknote, adminOnly: true },
      { href: "/finance", label: "Ledger & revenue", icon: Wallet, adminOnly: true },
    ],
  },
  {
    heading: "System",
    items: [
      { href: "/system", label: "Health & flags", icon: Activity },
      { href: "/audit", label: "Audit log", icon: FileSearch, adminOnly: true },
    ],
  },
];

export function Shell({ name, email, roles, children }: { name: string; email: string; roles: string[]; children: React.ReactNode }) {
  const isAdmin = roles.includes("admin");
  return (
    <div className="grid min-h-dvh lg:grid-cols-[15rem_1fr]">
      <aside className="hidden flex-col border-e border-line bg-surface lg:flex">
        <div className="px-5 py-5">
          <Link href="/" className="font-display text-lg font-extrabold tracking-tight">Ship<span className="text-accent-500">For</span>Me</Link>
          <p className="text-xs font-semibold uppercase tracking-wider text-muted">Console</p>
        </div>
        <nav className="flex-1 space-y-5 overflow-y-auto px-3 pb-4" aria-label="Console">
          {NAV.map((g) => {
            const items = g.items.filter((i) => isAdmin || !i.adminOnly);
            if (items.length === 0) return null;
            return (
              <div key={g.heading}>
                <p className="px-2 pb-1 text-[11px] font-semibold uppercase tracking-wider text-muted">{g.heading}</p>
                <ul className="space-y-0.5">
                  {items.map((i) => <li key={i.href}><NavLink href={i.href}><i.icon className="size-4" />{i.label}</NavLink></li>)}
                </ul>
              </div>
            );
          })}
        </nav>
        <div className="border-t border-line p-3">
          <div className="flex items-center gap-2.5 px-1 pb-2">
            <Avatar name={name} size={32} />
            <div className="min-w-0 leading-tight">
              <p className="truncate text-sm font-semibold">{name}</p>
              <p className="truncate text-xs text-muted">{roles.filter((r) => r !== "user").join(", ") || email}</p>
            </div>
          </div>
          <SignOutButton />
        </div>
      </aside>

      <div className="min-w-0">
        <header className="flex items-center justify-between border-b border-line bg-surface px-4 py-3 lg:hidden">
          <Link href="/" className="font-display font-extrabold">Ship<span className="text-accent-500">For</span>Me <span className="text-xs font-semibold uppercase text-muted">Console</span></Link>
          <SignOutButton />
        </header>
        <nav className="flex gap-1 overflow-x-auto border-b border-line bg-surface px-2 py-2 lg:hidden" aria-label="Console">
          {NAV.flatMap((g) => g.items).filter((i) => isAdmin || !i.adminOnly).map((i) => <NavLink key={i.href} href={i.href} compact>{i.label}</NavLink>)}
        </nav>
        <main id="main" className="mx-auto max-w-7xl p-4 sm:p-6 lg:p-8">{children}</main>
      </div>
    </div>
  );
}
