"use client";

import Link from "next/link";
import { useRouter } from "next/navigation";
import { useState } from "react";
import { useForm } from "react-hook-form";
import { zodResolver } from "@hookform/resolvers/zod";
import { z } from "zod";
import { useTranslations } from "next-intl";
import { Alert, Button, Card, CardBody, Field, Input, Select, Textarea, toast } from "@shipforme/ui";
import { ApiError, api, type Trip } from "@shipforme/api-client";
import { CountrySelect } from "./country-select";
import { useApiError } from "@/lib/forms";
import { CURRENCIES } from "@/lib/format";

const schema = z
  .object({
    originCountry: z.string().length(2),
    originCity: z.string().trim().min(1).max(100),
    destinationCountry: z.string().length(2),
    destinationCity: z.string().trim().min(1).max(100),
    departureAt: z.string().min(1),
    arrivalAt: z.string().optional(),
    capacityKg: z.coerce.number().min(0.5).max(50),
    pricePerKg: z.coerce.number().min(0.5).max(500),
    currency: z.string().min(3),
    notes: z.string().max(1000).optional(),
    acknowledgeProhibitedItems: z.literal(true),
  })
  .refine((v) => v.originCountry !== v.destinationCountry, { path: ["destinationCountry"], message: "same" })
  .refine((v) => new Date(v.departureAt).getTime() > Date.now() + 3600_000, { path: ["departureAt"], message: "future" })
  .refine((v) => !v.arrivalAt || new Date(v.arrivalAt) > new Date(v.departureAt), { path: ["arrivalAt"], message: "after" });

type FormInput = z.input<typeof schema>;
type FormOutput = z.output<typeof schema>;

const toLocalInput = (iso?: string | null) => (iso ? new Date(new Date(iso).getTime() - new Date(iso).getTimezoneOffset() * 60000).toISOString().slice(0, 16) : "");

export function TripForm({ trip }: { trip?: Trip }) {
  const t = useTranslations("trips");
  const te = useTranslations("errors");
  const tk = useTranslations("kyc");
  const router = useRouter();
  const apiError = useApiError();
  const [gateError, setGateError] = useState<"kyc_required_trip" | "account_setup" | "account_suspended" | null>(null);
  const { register, handleSubmit, setError, formState } = useForm<FormInput, unknown, FormOutput>({
    resolver: zodResolver(schema),
    defaultValues: trip
      ? {
          originCountry: trip.originCountry, originCity: trip.originCity, destinationCountry: trip.destinationCountry, destinationCity: trip.destinationCity,
          departureAt: toLocalInput(trip.departureAt), arrivalAt: toLocalInput(trip.arrivalAt), capacityKg: trip.totalCapacityKg, pricePerKg: trip.pricePerKg,
          currency: trip.currency, notes: trip.notes ?? "", acknowledgeProhibitedItems: true as never,
        }
      : { originCountry: "", originCity: "", destinationCountry: "", destinationCity: "", departureAt: "", arrivalAt: "", capacityKg: "" as never, pricePerKg: "" as never, currency: "USD", notes: "" },
  });
  const { errors } = formState;
  const msg = (e?: { message?: string; type?: string }) => (!e ? undefined : e.type === "server" ? e.message : t(`error_${e.message && ["same", "future", "after"].includes(e.message) ? e.message : "invalid"}`));

  async function onSubmit(v: FormOutput) {
    setGateError(null);
    const body = {
      ...v,
      departureAt: new Date(v.departureAt).toISOString(),
      arrivalAt: v.arrivalAt ? new Date(v.arrivalAt).toISOString() : null,
      notes: v.notes?.trim() || null,
    };
    try {
      const saved = trip ? await api<Trip>("PUT", `trips/${trip.id}`, { body }) : await api<Trip>("POST", "trips", { body });
      toast.success(trip ? t("updated") : t("published"));
      router.push(`/trips/${saved.id}`);
      router.refresh();
    } catch (e) {
      if (e instanceof ApiError && (e.code === "kyc_required_trip" || e.code === "account_setup" || e.code === "account_suspended")) {
        setGateError(e.code);
        return;
      }
      apiError(e, setError);
    }
  }

  return (
    <form onSubmit={handleSubmit(onSubmit)} noValidate className="space-y-6">
      {gateError === "kyc_required_trip" && (
        <Alert tone="warning" title={te("kyc_required_trip")}>
          {tk("nudgeBody")} <Link href="/kyc" className="font-semibold underline">{tk("nudgeAction")}</Link>
        </Alert>
      )}
      {gateError === "account_setup" && <Alert tone="warning">{te("account_setup")}</Alert>}
      {gateError === "account_suspended" && <Alert tone="danger">{te("account_suspended")}</Alert>}
      <Card>
        <CardBody className="grid gap-4 p-6 sm:grid-cols-2">
          <h2 className="text-base font-semibold sm:col-span-2">{t("formRoute")}</h2>
          <Field label={t("fromCountry")} error={msg(errors.originCountry)} required>{(p) => <CountrySelect {...p} {...register("originCountry")} />}</Field>
          <Field label={t("fromCity")} error={msg(errors.originCity)} required>{(p) => <Input {...p} autoComplete="off" {...register("originCity")} />}</Field>
          <Field label={t("toCountry")} error={msg(errors.destinationCountry)} required>{(p) => <CountrySelect {...p} {...register("destinationCountry")} />}</Field>
          <Field label={t("toCity")} error={msg(errors.destinationCity)} required>{(p) => <Input {...p} autoComplete="off" {...register("destinationCity")} />}</Field>
          <Field label={t("departs")} error={msg(errors.departureAt)} required>{(p) => <Input {...p} type="datetime-local" {...register("departureAt")} />}</Field>
          <Field label={t("arrives")} hint={t("optional")} error={msg(errors.arrivalAt)}>{(p) => <Input {...p} type="datetime-local" {...register("arrivalAt")} />}</Field>
        </CardBody>
      </Card>

      <Card>
        <CardBody className="grid gap-4 p-6 sm:grid-cols-3">
          <h2 className="text-base font-semibold sm:col-span-3">{t("formSpace")}</h2>
          <Field label={t("capacity")} hint={t("capacityHint")} error={msg(errors.capacityKg)} required>{(p) => <Input {...p} type="number" step="0.5" min={0.5} max={50} inputMode="decimal" {...register("capacityKg")} />}</Field>
          <Field label={t("pricePerKg")} error={msg(errors.pricePerKg)} required>{(p) => <Input {...p} type="number" step="0.5" min={0.5} max={500} inputMode="decimal" {...register("pricePerKg")} />}</Field>
          <Field label={t("currency")} required>{(p) => <Select {...p} {...register("currency")}>{CURRENCIES.map((c) => <option key={c}>{c}</option>)}</Select>}</Field>
          <Field className="sm:col-span-3" label={t("notes")} hint={t("notesHint")} error={msg(errors.notes)}>{(p) => <Textarea {...p} maxLength={1000} {...register("notes")} />}</Field>
        </CardBody>
      </Card>

      <div>
        <label className="flex items-start gap-2.5 text-sm">
          <input type="checkbox" className="mt-0.5 size-4 accent-brand-600" aria-invalid={!!errors.acknowledgeProhibitedItems} {...register("acknowledgeProhibitedItems")} />
          <span>{t.rich("acknowledge", { link: (c) => <Link href="/prohibited-items" target="_blank" className="text-brand-600 underline">{c}</Link> })}</span>
        </label>
        {errors.acknowledgeProhibitedItems && <p role="alert" className="mt-1.5 text-sm text-danger-600">{t("acknowledgeRequired")}</p>}
      </div>

      <div className="flex justify-end gap-2">
        <Button variant="secondary" onClick={() => router.back()}>{t("cancel")}</Button>
        <Button type="submit" size="lg" loading={formState.isSubmitting}>{trip ? t("saveChanges") : t("publish")}</Button>
      </div>
    </form>
  );
}
