import type { Metadata } from "next";
import Link from "next/link";
import { ArrowDownLeft, ArrowUpRight, Wallet as WalletIcon } from "lucide-react";
import { getLocale, getTranslations } from "next-intl/server";
import { Card, CardBody, CardHeader, CardTitle, EmptyState, PageHeader } from "@shipforme/ui";
import type { Paged, Payout, Wallet, WalletTransaction } from "@shipforme/api-client";
import { ConfirmAction } from "@/components/confirm-action";
import { ListPager, first, pageOf } from "@/components/list-pager";
import { PayoutDialog } from "@/components/payout-dialog";
import { StatusBadge } from "@/components/status-badge";
import { formatDateTime, formatMoney } from "@/lib/format";
import { sGet } from "@/lib/server-api";

export async function generateMetadata(): Promise<Metadata> {
  return { title: (await getTranslations("wallet"))("title"), robots: { index: false } };
}

export default async function WalletPage({ searchParams }: { searchParams: Promise<Record<string, string | string[] | undefined>> }) {
  const sp = await searchParams;
  const page = pageOf(first(sp.page));
  const [wallet, txs, payouts, t, locale] = await Promise.all([
    sGet<Wallet>("wallet"),
    sGet<Paged<WalletTransaction>>("wallet/transactions", { page, pageSize: 15 }),
    sGet<Paged<Payout>>("payouts/mine", { pageSize: 10 }),
    getTranslations("wallet"),
    getLocale(),
  ]);

  return (
    <div className="container-page py-8">
      <PageHeader title={t("title")} description={t("subtitle")} actions={<PayoutDialog balances={wallet.balances} />} />

      {wallet.balances.length === 0 ? (
        <EmptyState icon={<WalletIcon className="size-6" />} title={t("emptyTitle")} description={t("emptyHint")} />
      ) : (
        <div className="grid gap-4 sm:grid-cols-2 lg:grid-cols-3">
          {wallet.balances.map((b) => (
            <Card key={b.currency}>
              <CardBody className="space-y-3 p-6">
                <p className="text-sm text-muted">{t("available")} · {b.currency}</p>
                <p className="tabular font-display text-3xl font-extrabold">{formatMoney(b.available, b.currency, locale)}</p>
                <dl className="grid grid-cols-2 gap-2 border-t border-line pt-3 text-sm">
                  <div><dt className="text-muted">{t("pending")}</dt><dd className="tabular font-semibold">{formatMoney(b.pending, b.currency, locale)}</dd></div>
                  <div><dt className="text-muted">{t("inPayout")}</dt><dd className="tabular font-semibold">{formatMoney(b.inPayout, b.currency, locale)}</dd></div>
                </dl>
              </CardBody>
            </Card>
          ))}
        </div>
      )}
      <p className="mt-3 text-xs text-muted">{t("pendingExplained")}</p>

      <div className="mt-8 grid gap-6 lg:grid-cols-2">
        <Card>
          <CardHeader><CardTitle>{t("transactions")}</CardTitle></CardHeader>
          <CardBody className="p-0">
            {txs.items.length === 0 ? (
              <p className="p-6 text-center text-sm text-muted">{t("noTransactions")}</p>
            ) : (
              <ul className="divide-y divide-line">
                {txs.items.map((x) => {
                  const credit = x.amount >= 0;
                  const Icon = credit ? ArrowDownLeft : ArrowUpRight;
                  return (
                    <li key={x.id} className="flex items-center gap-3 px-5 py-3.5">
                      <span className={`flex size-9 items-center justify-center rounded-full ${credit ? "bg-success-50 text-success-600" : "bg-canvas text-ink-soft"}`}><Icon className="size-4" aria-hidden /></span>
                      <div className="min-w-0 flex-1">
                        <p className="truncate text-sm font-semibold">{t.has(`tx.${x.type}`) ? t(`tx.${x.type}`) : x.type}</p>
                        <p className="text-xs text-muted">{formatDateTime(x.at, locale)}{x.orderId && <> · <Link href={`/orders/${x.orderId}`} className="text-brand-600 hover:underline">{t("order")}</Link></>}</p>
                      </div>
                      <p className={`tabular text-sm font-bold ${credit ? "text-success-600" : ""}`}>{credit ? "+" : ""}{formatMoney(x.amount, x.currency, locale)}</p>
                    </li>
                  );
                })}
              </ul>
            )}
            <div className="px-5 pb-4"><ListPager basePath="/wallet" params={sp} page={txs.page} totalPages={txs.totalPages ?? Math.ceil(txs.total / txs.pageSize)} /></div>
          </CardBody>
        </Card>

        <Card>
          <CardHeader><CardTitle>{t("payouts")}</CardTitle></CardHeader>
          <CardBody className="p-0">
            {payouts.items.length === 0 ? (
              <p className="p-6 text-center text-sm text-muted">{t("noPayouts")}</p>
            ) : (
              <ul className="divide-y divide-line">
                {payouts.items.map((p) => (
                  <li key={p.id} className="flex items-center justify-between gap-3 px-5 py-3.5">
                    <div className="min-w-0">
                      <p className="tabular text-sm font-bold">{formatMoney(p.amount, p.currency, locale)}</p>
                      <p className="truncate text-xs text-muted">{t(`methods.${p.method}`)} · {formatDateTime(p.createdAt, locale)}</p>
                      {p.note && <p className="mt-0.5 text-xs text-danger-600">{p.note}</p>}
                    </div>
                    <div className="flex items-center gap-2">
                      <StatusBadge status={p.status} />
                      {(p.status === "Requested" || p.status === "ReviewRequired") && (
                        <ConfirmAction label={t("cancel")} title={t("cancelPayoutTitle")} description={t("cancelPayoutBody")} path={`payouts/${p.id}/cancel`} variant="ghost" size="sm" successMessage={t("payoutCancelled")} />
                      )}
                    </div>
                  </li>
                ))}
              </ul>
            )}
          </CardBody>
        </Card>
      </div>
    </div>
  );
}
