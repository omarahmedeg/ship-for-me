import type { MetricPoint } from "@shipforme/api-client";

/** A dependency-free bar chart: accessible (it carries a text summary) and cheap to render on the server. */
export function Bars({ points, label, field = "count" }: { points: MetricPoint[]; label: string; field?: "count" | "amount" }) {
  const values = points.map((p) => Number(p[field] ?? 0));
  const max = Math.max(1, ...values);
  const total = values.reduce((a, b) => a + b, 0);
  return (
    <figure>
      <div role="img" aria-label={`${label}: ${total.toLocaleString("en-GB")} over ${points.length} days`} className="flex h-24 items-end gap-[2px]">
        {points.map((p, i) => (
          <div key={p.day} title={`${p.day}: ${values[i]!.toLocaleString("en-GB")}`} className="flex-1 rounded-t-sm bg-brand-500/80" style={{ height: `${Math.max(2, (values[i]! / max) * 100)}%` }} />
        ))}
      </div>
      <figcaption className="mt-2 flex justify-between text-xs text-muted"><span>{points[0]?.day}</span><span>{points.at(-1)?.day}</span></figcaption>
    </figure>
  );
}
