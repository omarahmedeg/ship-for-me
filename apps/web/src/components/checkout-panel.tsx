"use client";

import { useRouter } from "next/navigation";
import { useEffect, useMemo, useState } from "react";
import { useLocale, useTranslations } from "next-intl";
import { loadStripe } from "@stripe/stripe-js";
import { Elements, PaymentElement, useElements, useStripe } from "@stripe/react-stripe-js";
import { Lock } from "lucide-react";
import { Alert, Button, toast } from "@shipforme/ui";
import { apiPost, type Checkout } from "@shipforme/api-client";
import { useApiError } from "@/lib/forms";
import { formatMoney } from "@/lib/format";

/**
 * Collects the requester's payment. With Stripe the card form is Stripe's own PaymentElement (card data never touches our servers).
 * In development the "fake" provider shows a single button that simulates a successful payment.
 */
export function CheckoutPanel({ orderId, total, currency, deadline }: { orderId: string; total: number; currency: string; deadline: string }) {
  const t = useTranslations("checkout");
  const locale = useLocale();
  const apiError = useApiError();
  const router = useRouter();
  const [checkout, setCheckout] = useState<Checkout | null>(null);
  const [busy, setBusy] = useState(false);

  async function start() {
    setBusy(true);
    try {
      setCheckout(await apiPost<Checkout>(`payments/orders/${orderId}/checkout`));
    } catch (e) {
      apiError(e);
    } finally {
      setBusy(false);
    }
  }

  async function fakePay() {
    setBusy(true);
    try {
      await apiPost(`payments/orders/${orderId}/fake-confirm`);
      toast.success(t("paid"));
      router.refresh();
    } catch (e) {
      apiError(e);
    } finally {
      setBusy(false);
    }
  }

  if (!checkout) {
    return (
      <div className="space-y-3">
        <Alert tone="warning" title={t("payToContinue")}>{t("deadline", { date: new Intl.DateTimeFormat(locale, { dateStyle: "medium", timeStyle: "short" }).format(new Date(deadline)) })}</Alert>
        <Button size="lg" className="w-full" loading={busy} onClick={start}><Lock className="size-4" aria-hidden />{t("payNow", { amount: formatMoney(total, currency, locale) })}</Button>
        <p className="text-center text-xs text-muted">{t("secureNote")}</p>
      </div>
    );
  }

  if (checkout.provider === "fake") {
    return (
      <div className="space-y-3">
        <Alert tone="info" title={t("testModeTitle")}>{t("testModeBody")}</Alert>
        <Button size="lg" className="w-full" loading={busy} onClick={fakePay}>{t("simulatePayment", { amount: formatMoney(checkout.amount, checkout.currency, locale) })}</Button>
      </div>
    );
  }

  return <StripeCheckout checkout={checkout} orderId={orderId} />;
}

function StripeCheckout({ checkout, orderId }: { checkout: Checkout; orderId: string }) {
  const stripePromise = useMemo(() => loadStripe(checkout.publishableKey ?? ""), [checkout.publishableKey]);
  return (
    <Elements stripe={stripePromise} options={{ clientSecret: checkout.clientSecret, appearance: { theme: "stripe", variables: { colorPrimary: "#1f55e0", borderRadius: "12px" } } }}>
      <StripeForm checkout={checkout} orderId={orderId} />
    </Elements>
  );
}

function StripeForm({ checkout, orderId }: { checkout: Checkout; orderId: string }) {
  const t = useTranslations("checkout");
  const locale = useLocale();
  const stripe = useStripe();
  const elements = useElements();
  const router = useRouter();
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [submitted, setSubmitted] = useState(false);

  // The order becomes Funded when Stripe's webhook reaches our Payments service, which can be a moment after the browser succeeds.
  useEffect(() => {
    if (!submitted) return;
    const timer = setInterval(() => router.refresh(), 2000);
    return () => clearInterval(timer);
  }, [submitted, router]);

  async function pay(e: React.FormEvent) {
    e.preventDefault();
    if (!stripe || !elements) return;
    setBusy(true);
    setError(null);
    const { error: err } = await stripe.confirmPayment({
      elements,
      confirmParams: { return_url: `${window.location.origin}/orders/${orderId}?paid=1` },
      redirect: "if_required",
    });
    if (err) {
      setError(err.message ?? t("failed"));
      setBusy(false);
      return;
    }
    setSubmitted(true);
    toast.success(t("processing"));
  }

  if (submitted) return <Alert tone="info">{t("processing")}</Alert>;

  return (
    <form onSubmit={pay} className="space-y-4">
      <PaymentElement />
      {error && <Alert tone="danger">{error}</Alert>}
      <Button type="submit" size="lg" className="w-full" loading={busy} disabled={!stripe}><Lock className="size-4" aria-hidden />{t("payNow", { amount: formatMoney(checkout.amount, checkout.currency, locale) })}</Button>
    </form>
  );
}
