import { Check } from "lucide-react";
import { useTranslations } from "next-intl";
import { ORDER_STEPS } from "@shipforme/api-client";
import { cn } from "@shipforme/ui";

/** Horizontal progress through the happy path. Interrupted states (disputed, cancelled…) keep the last reached step highlighted. */
export function OrderTracker({ status, reached }: { status: string; reached: string }) {
  const t = useTranslations("status");
  const current = ORDER_STEPS.indexOf((ORDER_STEPS as string[]).includes(status) ? (status as (typeof ORDER_STEPS)[number]) : (reached as (typeof ORDER_STEPS)[number]));
  return (
    <ol className="grid grid-cols-6 gap-1" aria-label="Order progress">
      {ORDER_STEPS.map((step, i) => {
        const done = i < current || status === "Completed";
        const active = i === current && status !== "Completed";
        return (
          <li key={step} className="flex flex-col items-center gap-2 text-center" aria-current={active ? "step" : undefined}>
            <div className="relative flex w-full items-center justify-center">
              {i > 0 && <span className={cn("absolute end-1/2 top-1/2 h-0.5 w-full -translate-y-1/2", i <= current || status === "Completed" ? "bg-brand-600" : "bg-line")} aria-hidden />}
              <span
                className={cn(
                  "relative z-10 flex size-7 items-center justify-center rounded-full border-2 text-xs font-bold",
                  done ? "border-brand-600 bg-brand-600 text-white" : active ? "border-brand-600 bg-surface text-brand-600 ring-4 ring-brand-100" : "border-line bg-surface text-muted",
                )}
              >
                {done ? <Check className="size-4" aria-hidden /> : i + 1}
              </span>
            </div>
            <span className={cn("text-[11px] leading-tight sm:text-xs", active || done ? "font-semibold text-ink" : "text-muted")}>{t(step)}</span>
          </li>
        );
      })}
    </ol>
  );
}

/** The furthest happy-path step an order reached, derived from its timeline. */
export function reachedStep(timeline: { type: string }[]): string {
  const map: Record<string, string> = { created: "AwaitingPayment", funded: "Funded", item_purchased: "ItemPurchased", in_transit: "InTransit", delivered: "Delivered", completed: "Completed" };
  let reached = "AwaitingPayment";
  for (const e of timeline) if (map[e.type]) reached = map[e.type]!;
  return reached;
}
