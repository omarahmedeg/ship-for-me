"use client";

import Link from "next/link";
import { useRouter } from "next/navigation";
import { useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { useLocale, useTranslations } from "next-intl";
import { QRCodeSVG } from "qrcode.react";
import { AlertTriangle, CheckCircle2, MessageSquare, PackageCheck, Plane } from "lucide-react";
import { Alert, Button, Dialog, DialogClose, DialogContent, DialogTrigger, Field, Input, Skeleton, Textarea, buttonClass, toast } from "@shipforme/ui";
import { apiGet, apiPost, FilePurpose, type Order } from "@shipforme/api-client";
import { CheckoutPanel } from "./checkout-panel";
import { ConfirmAction } from "./confirm-action";
import { FileUploader, type UploadedFile } from "./file-uploader";
import { useApiError } from "@/lib/forms";
import { formatDateTime } from "@/lib/format";

export function OrderActions({ order, total }: { order: Order; total: number }) {
  const t = useTranslations("orders");
  const locale = useLocale();
  const isTraveler = order.yourRole === "traveler";
  const status = order.status;

  return (
    <div className="space-y-4">
      {status === "AwaitingPayment" &&
        (isTraveler ? (
          <Alert tone="info">{t("awaitingPaymentTraveler")}</Alert>
        ) : (
          <CheckoutPanel orderId={order.id} total={total} currency={order.currency} deadline={order.paymentDeadline} />
        ))}

      {status === "Funded" && (isTraveler ? <PurchasePanel order={order} /> : <Alert tone="success" title={t("fundedTitle")}>{t("fundedRequester")}</Alert>)}

      {status === "ItemPurchased" && (isTraveler ? <InTransitPanel order={order} /> : <Alert tone="info">{t("purchasedRequester")}</Alert>)}

      {status === "InTransit" && (isTraveler ? <HandoverVerify order={order} /> : <HandoverCode orderId={order.id} />)}

      {status === "Delivered" &&
        (isTraveler ? (
          <Alert tone="success" title={t("deliveredTitle")}>{t("deliveredTraveler", { date: formatDateTime(order.autoConfirmAt, locale) })}</Alert>
        ) : (
          <div className="space-y-3">
            <Alert tone="info" title={t("confirmReceiptTitle")}>{t("confirmReceiptBody", { date: formatDateTime(order.autoConfirmAt, locale) })}</Alert>
            <ConfirmAction label={t("confirmReceipt")} title={t("confirmReceiptTitle")} description={t("confirmReceiptConfirm")} path={`orders/${order.id}/confirm`} variant="primary" size="lg" className="w-full" icon={<CheckCircle2 className="size-4" aria-hidden />} successMessage={t("completedToast")} />
          </div>
        ))}

      {status === "Completed" && <Alert tone="success" title={t("completedTitle")}>{isTraveler ? t("completedTraveler") : t("completedRequester")}</Alert>}
      {status === "Cancelled" && <Alert tone="info" title={t("cancelledTitle")}>{order.cancelReason}</Alert>}
      {status === "Refunded" && <Alert tone="info" title={t("refundedTitle")}>{t("refundedBody")}</Alert>}
      {status === "OnHold" && <Alert tone="warning" title={t("onHoldTitle")}>{t("onHoldBody")}</Alert>}
      {status === "Disputed" && <Alert tone="danger" title={t("disputedTitle")}>{t("disputedBody")}</Alert>}

      <div className="flex flex-wrap gap-2">
        <Link href={`/messages?order=${order.id}`} className={buttonClass({ variant: "secondary", size: "sm" })}><MessageSquare className="size-4" aria-hidden />{t("message")}</Link>
        {["Funded", "ItemPurchased", "InTransit", "Delivered"].includes(status) && (
          <Link href={`/disputes/new?orderId=${order.id}`} className={buttonClass({ variant: "ghost", size: "sm", className: "text-danger-600" })}><AlertTriangle className="size-4" aria-hidden />{t("reportProblem")}</Link>
        )}
        {(status === "AwaitingPayment" || status === "Funded" || (status === "ItemPurchased" && isTraveler)) && (
          <ConfirmAction label={t("cancelOrder")} title={t("cancelOrderTitle")} description={status === "Funded" || status === "ItemPurchased" ? t("cancelOrderRefund") : t("cancelOrderBody")} path={`orders/${order.id}/cancel`} reasonField="reason" variant="ghost" size="sm" className="text-danger-600" successMessage={t("cancelledToast")} />
        )}
      </div>
    </div>
  );
}

/** Traveler: confirm the item was bought, attaching the receipt as proof. */
function PurchasePanel({ order }: { order: Order }) {
  const t = useTranslations("orders");
  const router = useRouter();
  const apiError = useApiError();
  const [open, setOpen] = useState(false);
  const [files, setFiles] = useState<UploadedFile[]>([]);
  const [note, setNote] = useState("");
  const [busy, setBusy] = useState(false);
  const needsReceipt = order.itemPrice > 0;

  async function submit() {
    setBusy(true);
    try {
      const receipt = files[0];
      if (receipt) await apiPost(`files/${receipt.id}/share`, { userIds: [order.requesterId] });
      await apiPost(`orders/${order.id}/purchased`, { receiptFileId: receipt?.id ?? null, note: note.trim() || null });
      toast.success(t("purchasedToast"));
      setOpen(false);
      router.refresh();
    } catch (e) {
      apiError(e);
    } finally {
      setBusy(false);
    }
  }

  return (
    <div className="space-y-3">
      <Alert tone="success" title={t("fundedTitle")}>{t("fundedTraveler")}</Alert>
      <Dialog open={open} onOpenChange={setOpen}>
        <DialogTrigger asChild><Button size="lg" className="w-full"><PackageCheck className="size-4" aria-hidden />{t("markPurchased")}</Button></DialogTrigger>
        <DialogContent title={t("markPurchased")} description={t("markPurchasedHint")}>
          <div className="space-y-4">
            <div>
              <p className="mb-1.5 text-sm font-medium">{t("receipt")}{needsReceipt && <span className="text-danger-600" aria-hidden> *</span>}</p>
              <FileUploader purpose={FilePurpose.DisputeEvidence} value={files} onChange={setFiles} allowPdf label={t("uploadReceipt")} />
            </div>
            <Field label={t("note")}>{(p) => <Textarea {...p} maxLength={300} value={note} onChange={(e) => setNote(e.target.value)} />}</Field>
            <div className="flex justify-end gap-2">
              <DialogClose asChild><Button variant="secondary">{t("cancel")}</Button></DialogClose>
              <Button loading={busy} disabled={needsReceipt && files.length === 0} onClick={submit}>{t("confirm")}</Button>
            </div>
          </div>
        </DialogContent>
      </Dialog>
    </div>
  );
}

function InTransitPanel({ order }: { order: Order }) {
  const t = useTranslations("orders");
  return (
    <div className="space-y-3">
      <Alert tone="info">{t("purchasedTraveler")}</Alert>
      <ConfirmAction label={t("markInTransit")} title={t("markInTransitTitle")} description={t("markInTransitBody")} path={`orders/${order.id}/in-transit`} body={{}} variant="primary" size="lg" className="w-full" icon={<Plane className="size-4" aria-hidden />} successMessage={t("inTransitToast")} />
    </div>
  );
}

/** Requester: shows the one-time code (and QR) the traveler needs to complete the handover. Never put it in chat. */
function HandoverCode({ orderId }: { orderId: string }) {
  const t = useTranslations("orders");
  const { data, isLoading } = useQuery({ queryKey: ["handover", orderId], queryFn: () => apiGet<{ code: string }>(`orders/${orderId}/handover-code`), staleTime: Infinity });
  return (
    <div className="space-y-3 rounded-card border border-brand-200 bg-brand-50 p-5 text-center">
      <p className="font-semibold">{t("handoverTitle")}</p>
      <p className="text-sm text-ink-soft">{t("handoverRequester")}</p>
      {isLoading || !data ? (
        <Skeleton className="mx-auto h-16 w-48" />
      ) : (
        <>
          <p className="tabular font-display text-4xl font-extrabold tracking-[0.3em] text-brand-700" dir="ltr" aria-label={data.code.split("").join(" ")}>{data.code}</p>
          <div className="mx-auto w-fit rounded-xl bg-white p-3"><QRCodeSVG value={data.code} size={120} /></div>
        </>
      )}
      <p className="text-xs text-danger-600">{t("handoverWarning")}</p>
    </div>
  );
}

/** Traveler: enter the code the requester reads out (or shows) when they receive the item. */
function HandoverVerify({ order }: { order: Order }) {
  const t = useTranslations("orders");
  const router = useRouter();
  const apiError = useApiError();
  const [code, setCode] = useState("");
  const [busy, setBusy] = useState(false);

  async function submit(e: React.FormEvent) {
    e.preventDefault();
    setBusy(true);
    try {
      await apiPost(`orders/${order.id}/verify-handover`, { code: code.trim() });
      toast.success(t("deliveredToast"));
      router.refresh();
    } catch (err) {
      apiError(err);
    } finally {
      setBusy(false);
    }
  }

  return (
    <form onSubmit={submit} className="space-y-3 rounded-card border border-brand-200 bg-brand-50 p-5">
      <p className="font-semibold">{t("handoverTitle")}</p>
      <p className="text-sm text-ink-soft">{t("handoverTraveler")}</p>
      <Field label={t("handoverCode")} required>
        {(p) => <Input {...p} dir="ltr" inputMode="numeric" autoComplete="off" maxLength={6} className="tabular text-center text-xl tracking-[0.3em]" value={code} onChange={(e) => setCode(e.target.value.replace(/\D/g, ""))} />}
      </Field>
      <Button type="submit" size="lg" className="w-full" loading={busy} disabled={code.length !== 6}>{t("confirmHandover")}</Button>
    </form>
  );
}
