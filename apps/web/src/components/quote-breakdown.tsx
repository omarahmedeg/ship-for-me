"use client";

import { useLocale, useTranslations } from "next-intl";
import { useQuery } from "@tanstack/react-query";
import { Skeleton } from "@shipforme/ui";
import { apiGet, type Quote } from "@shipforme/api-client";
import { formatMoney } from "@/lib/format";

/** Live price breakdown from the Payments service, so the UI never re-implements fee rules. */
export function QuoteBreakdown({ itemPrice, reward, currency, role }: { itemPrice: number; reward: number; currency: string; role: "requester" | "traveler" | "both" }) {
  const t = useTranslations("checkout");
  const locale = useLocale();
  const valid = reward > 0 && itemPrice >= 0;
  const { data, isLoading } = useQuery({
    queryKey: ["quote", itemPrice, reward, currency],
    queryFn: () => apiGet<Quote>("payments/quote", { itemPrice, reward, currency }),
    enabled: valid,
    staleTime: 60_000,
  });
  if (!valid) return null;
  if (isLoading || !data) return <Skeleton className="h-28 w-full" />;

  const row = (label: string, value: number, strong = false) => (
    <div className={`flex items-center justify-between ${strong ? "border-t border-line pt-2 font-semibold" : ""}`}>
      <dt className={strong ? "" : "text-muted"}>{label}</dt>
      <dd className="tabular">{formatMoney(value, data.currency, locale)}</dd>
    </div>
  );

  return (
    <dl className="space-y-1.5 rounded-xl bg-canvas p-4 text-sm">
      {role !== "traveler" && (
        <>
          {data.itemPrice > 0 && row(t("itemPrice"), data.itemPrice)}
          {row(t("reward"), data.reward)}
          {row(t("serviceFee"), data.serviceFee)}
          {row(t("total"), data.total, true)}
        </>
      )}
      {role !== "requester" && (
        <>
          {role === "both" && <div className="pt-2" />}
          {role === "traveler" && (
            <>
              {data.itemPrice > 0 && row(t("itemReimbursed"), data.itemPrice)}
              {row(t("reward"), data.reward)}
            </>
          )}
          {row(t("commission"), -data.travelerCommission)}
          {row(t("travelerReceives"), data.travelerReceives, true)}
        </>
      )}
    </dl>
  );
}
