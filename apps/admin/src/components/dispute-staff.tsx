"use client";

import { useRouter } from "next/navigation";
import { useState } from "react";
import { Button, Dialog, DialogClose, DialogContent, DialogTrigger, Field, Input, Select, Textarea, toast } from "@shipforme/ui";
import { apiPost } from "@shipforme/api-client";
import { useApiError } from "@/lib/use-api-error";

export function StaffReply({ disputeId }: { disputeId: string }) {
  const router = useRouter();
  const apiError = useApiError();
  const [body, setBody] = useState("");
  const [internal, setInternal] = useState(false);
  const [busy, setBusy] = useState(false);

  async function send(e: React.FormEvent) {
    e.preventDefault();
    setBusy(true);
    try {
      await apiPost(`disputes/${disputeId}/messages`, { body: body.trim(), fileIds: [], internal });
      setBody("");
      toast.success(internal ? "Internal note added" : "Message sent to both parties");
      router.refresh();
    } catch (err) {
      apiError(err);
    } finally {
      setBusy(false);
    }
  }

  return (
    <form onSubmit={send} className="space-y-3">
      <Field label={internal ? "Internal note (staff only)" : "Message to both parties"}>{(p) => <Textarea {...p} maxLength={4000} value={body} onChange={(e) => setBody(e.target.value)} />}</Field>
      <div className="flex flex-wrap items-center justify-between gap-3">
        <label className="flex items-center gap-2 text-sm"><input type="checkbox" className="size-4 accent-brand-600" checked={internal} onChange={(e) => setInternal(e.target.checked)} />Internal note, not visible to members</label>
        <Button type="submit" loading={busy} disabled={body.trim().length < 2}>{internal ? "Add note" : "Send"}</Button>
      </div>
    </form>
  );
}

export function ResolveDispute({ disputeId, currency, maxRefundable, travelerId, requesterId }: { disputeId: string; currency: string; maxRefundable: number; travelerId: string; requesterId: string }) {
  const router = useRouter();
  const apiError = useApiError();
  const [open, setOpen] = useState(false);
  const [resolution, setResolution] = useState("ReleaseToTraveler");
  const [refund, setRefund] = useState("");
  const [atFault, setAtFault] = useState("");
  const [note, setNote] = useState("");
  const [busy, setBusy] = useState(false);

  const split = resolution === "Split";
  const amount = Number(refund);
  const valid = note.trim().length >= 10 && (!split || (amount > 0 && amount < maxRefundable));

  async function submit() {
    setBusy(true);
    try {
      await apiPost(`admin/disputes/${disputeId}/resolve`, {
        resolution,
        refundAmount: split ? amount : null,
        atFaultUserId: atFault || null,
        note: note.trim(),
      });
      toast.success("Dispute resolved. Both parties are notified and the funds move now.");
      setOpen(false);
      router.refresh();
    } catch (e) {
      apiError(e);
    } finally {
      setBusy(false);
    }
  }

  return (
    <Dialog open={open} onOpenChange={setOpen}>
      <DialogTrigger asChild><Button>Resolve dispute</Button></DialogTrigger>
      <DialogContent title="Resolve this dispute" description="This moves money and can't be undone. The note is shown to both parties.">
        <div className="space-y-4">
          <Field label="Outcome" required>
            {(p) => (
              <Select {...p} value={resolution} onChange={(e) => setResolution(e.target.value)}>
                <option value="ReleaseToTraveler">Release payment to the traveler</option>
                <option value="RefundRequester">Refund the requester in full</option>
                <option value="Split">Split: partial refund to the requester</option>
              </Select>
            )}
          </Field>
          {split && (
            <Field label={`Refund to requester (max ${maxRefundable.toFixed(2)} ${currency})`} hint="The rest goes to the traveler, less commission." required>
              {(p) => <Input {...p} type="number" min={0.01} max={maxRefundable} step="0.01" inputMode="decimal" value={refund} onChange={(e) => setRefund(e.target.value)} />}
            </Field>
          )}
          <Field label="Who was at fault? (affects trust score)">
            {(p) => (
              <Select {...p} value={atFault} onChange={(e) => setAtFault(e.target.value)}>
                <option value="">Neither / unclear</option>
                <option value={travelerId}>The traveler</option>
                <option value={requesterId}>The requester</option>
              </Select>
            )}
          </Field>
          <Field label="Decision and reasoning" hint="At least 10 characters. Be factual and neutral." required>{(p) => <Textarea {...p} maxLength={2000} value={note} onChange={(e) => setNote(e.target.value)} />}</Field>
          <div className="flex justify-end gap-2">
            <DialogClose asChild><Button variant="secondary">Cancel</Button></DialogClose>
            <Button onClick={submit} loading={busy} disabled={!valid}>Resolve</Button>
          </div>
        </div>
      </DialogContent>
    </Dialog>
  );
}
