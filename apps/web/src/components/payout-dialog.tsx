"use client";

import { useRouter } from "next/navigation";
import { useState } from "react";
import { useLocale, useTranslations } from "next-intl";
import { Banknote } from "lucide-react";
import { Alert, Button, Dialog, DialogClose, DialogContent, DialogTrigger, Field, Input, Select, toast } from "@shipforme/ui";
import { PAYOUT_METHODS, apiPost, type Wallet } from "@shipforme/api-client";
import { useApiError } from "@/lib/forms";
import { formatMoney } from "@/lib/format";

export function PayoutDialog({ balances }: { balances: Wallet["balances"] }) {
  const t = useTranslations("wallet");
  const locale = useLocale();
  const router = useRouter();
  const apiError = useApiError();
  const withFunds = balances.filter((b) => b.available > 0);
  const [open, setOpen] = useState(false);
  const [currency, setCurrency] = useState(withFunds[0]?.currency ?? "");
  const [amount, setAmount] = useState("");
  const [method, setMethod] = useState<string>(PAYOUT_METHODS[0]);
  const [destination, setDestination] = useState("");
  const [busy, setBusy] = useState(false);
  const balance = withFunds.find((b) => b.currency === currency);

  async function submit() {
    setBusy(true);
    try {
      await apiPost("payouts", { amount: Number(amount), currency, method, destination: destination.trim() });
      toast.success(t("payoutRequested"));
      setOpen(false);
      setAmount("");
      router.refresh();
    } catch (e) {
      apiError(e);
    } finally {
      setBusy(false);
    }
  }

  return (
    <Dialog open={open} onOpenChange={setOpen}>
      <DialogTrigger asChild>
        <Button disabled={withFunds.length === 0}><Banknote className="size-4" aria-hidden />{t("withdraw")}</Button>
      </DialogTrigger>
      <DialogContent title={t("withdraw")} description={t("withdrawHint")}>
        <div className="space-y-4">
          {withFunds.length > 1 && (
            <Field label={t("currency")}>
              {(p) => <Select {...p} value={currency} onChange={(e) => setCurrency(e.target.value)}>{withFunds.map((b) => <option key={b.currency}>{b.currency}</option>)}</Select>}
            </Field>
          )}
          <Field label={t("amount")} hint={balance ? t("availableHint", { amount: formatMoney(balance.available, balance.currency, locale) }) : undefined} required>
            {(p) => <Input {...p} type="number" min={1} max={balance?.available} step="0.01" inputMode="decimal" value={amount} onChange={(e) => setAmount(e.target.value)} />}
          </Field>
          <Field label={t("method")} required>
            {(p) => <Select {...p} value={method} onChange={(e) => setMethod(e.target.value)}>{PAYOUT_METHODS.map((m) => <option key={m} value={m}>{t(`methods.${m}`)}</option>)}</Select>}
          </Field>
          <Field label={t("destination")} hint={t(`destinationHint.${method}`)} required>
            {(p) => <Input {...p} dir="ltr" autoComplete="off" maxLength={120} value={destination} onChange={(e) => setDestination(e.target.value)} />}
          </Field>
          <Alert tone="info">{t("payoutReview")}</Alert>
          <div className="flex justify-end gap-2">
            <DialogClose asChild><Button variant="secondary">{t("cancel")}</Button></DialogClose>
            <Button loading={busy} disabled={!Number(amount) || destination.trim().length < 4} onClick={submit}>{t("requestPayout")}</Button>
          </div>
        </div>
      </DialogContent>
    </Dialog>
  );
}
