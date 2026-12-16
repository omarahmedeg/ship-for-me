"use client";

import Link from "next/link";
import { useRouter } from "next/navigation";
import { useState } from "react";
import { useForm, useWatch } from "react-hook-form";
import { zodResolver } from "@hookform/resolvers/zod";
import { z } from "zod";
import { useTranslations } from "next-intl";
import { Alert, Button, Card, CardBody, Field, Input, Select, Textarea, toast } from "@shipforme/ui";
import { ApiError, ITEM_CATEGORIES, api, FilePurpose, type DeliveryRequest } from "@shipforme/api-client";
import { CountrySelect } from "./country-select";
import { FileUploader, type UploadedFile } from "./file-uploader";
import { QuoteBreakdown } from "./quote-breakdown";
import { useApiError } from "@/lib/forms";
import { CURRENCIES, toNumber } from "@/lib/format";

const schema = z
  .object({
    title: z.string().trim().min(5).max(150),
    description: z.string().max(2000).optional(),
    category: z.string().min(1),
    originCountry: z.string().length(2),
    originCity: z.string().trim().min(1).max(100),
    destinationCountry: z.string().length(2),
    destinationCity: z.string().trim().min(1).max(100),
    itemUrl: z.string().trim().url().refine((u) => /^https?:/i.test(u)).optional().or(z.literal("")),
    itemPrice: z.coerce.number().min(0).max(10_000),
    weightKg: z.coerce.number().min(0.05).max(30),
    offeredReward: z.coerce.number().min(1).max(5000),
    currency: z.string().min(3),
    neededBy: z.string().optional(),
  })
  .refine((v) => v.originCountry !== v.destinationCountry, { path: ["destinationCountry"], message: "same" })
  .refine((v) => !v.neededBy || new Date(v.neededBy).getTime() > Date.now() + 86_400_000, { path: ["neededBy"], message: "future" });

type FormInput = z.input<typeof schema>;
type FormOutput = z.output<typeof schema>;

export function RequestForm({ request }: { request?: DeliveryRequest }) {
  const t = useTranslations("requests");
  const te = useTranslations("errors");
  const tk = useTranslations("kyc");
  const c = useTranslations("categories");
  const router = useRouter();
  const apiError = useApiError();
  const [gateError, setGateError] = useState<"kyc_required_request" | "account_setup" | "account_suspended" | null>(null);
  const [files, setFiles] = useState<UploadedFile[]>((request?.imageFileIds ?? []).map((id) => ({ id, name: id, contentType: "image/*" })));
  const { register, handleSubmit, control, setError, formState } = useForm<FormInput, unknown, FormOutput>({
    resolver: zodResolver(schema),
    defaultValues: request
      ? {
          title: request.title, description: request.description ?? "", category: request.category, originCountry: request.originCountry, originCity: request.originCity,
          destinationCountry: request.destinationCountry, destinationCity: request.destinationCity, itemUrl: request.itemUrl ?? "", itemPrice: request.itemPrice,
          weightKg: request.weightKg, offeredReward: request.offeredReward, currency: request.currency, neededBy: request.neededBy?.slice(0, 10) ?? "",
        }
      : { title: "", description: "", category: "", originCountry: "", originCity: "", destinationCountry: "", destinationCity: "", itemUrl: "", itemPrice: "" as never, weightKg: "" as never, offeredReward: "" as never, currency: "USD", neededBy: "" },
  });
  const { errors } = formState;
  const [price, reward, currency] = useWatch({ control, name: ["itemPrice", "offeredReward", "currency"] });
  const msg = (e?: { message?: string; type?: string }) => (!e ? undefined : e.type === "server" ? e.message : t(`error_${e.message && ["same", "future"].includes(e.message) ? e.message : "invalid"}`));

  async function onSubmit(v: FormOutput) {
    setGateError(null);
    const body = {
      ...v,
      description: v.description?.trim() || null,
      itemUrl: v.itemUrl || null,
      neededBy: v.neededBy ? new Date(v.neededBy).toISOString() : null,
      imageFileIds: files.map((f) => f.id),
    };
    try {
      const saved = request ? await api<DeliveryRequest>("PUT", `requests/${request.id}`, { body }) : await api<DeliveryRequest>("POST", "requests", { body });
      toast.success(request ? t("updated") : t("published"));
      router.push(`/requests/${saved.id}`);
      router.refresh();
    } catch (e) {
      if (e instanceof ApiError && (e.code === "kyc_required_request" || e.code === "account_setup" || e.code === "account_suspended")) {
        setGateError(e.code);
        return;
      }
      apiError(e, setError);
    }
  }

  return (
    <form onSubmit={handleSubmit(onSubmit)} noValidate className="space-y-6">
      {gateError === "kyc_required_request" && (
        <Alert tone="warning" title={te("kyc_required_request")}>
          {tk("nudgeBody")} <Link href="/kyc" className="font-semibold underline">{tk("nudgeAction")}</Link>
        </Alert>
      )}
      {gateError === "account_setup" && <Alert tone="warning">{te("account_setup")}</Alert>}
      {gateError === "account_suspended" && <Alert tone="danger">{te("account_suspended")}</Alert>}
      <Card>
        <CardBody className="grid gap-4 p-6 sm:grid-cols-2">
          <h2 className="text-base font-semibold sm:col-span-2">{t("formItem")}</h2>
          <Field className="sm:col-span-2" label={t("itemTitle")} error={msg(errors.title)} required>{(p) => <Input {...p} placeholder={t("itemTitlePlaceholder")} {...register("title")} />}</Field>
          <Field label={t("category")} error={msg(errors.category)} required>
            {(p) => <Select {...p} {...register("category")}><option value="">—</option>{ITEM_CATEGORIES.map((k) => <option key={k} value={k}>{c(k)}</option>)}</Select>}
          </Field>
          <Field label={t("weight")} hint={t("weightHint")} error={msg(errors.weightKg)} required>{(p) => <Input {...p} type="number" step="0.05" min={0.05} max={30} inputMode="decimal" {...register("weightKg")} />}</Field>
          <Field className="sm:col-span-2" label={t("itemLink")} hint={t("itemLinkHint")} error={msg(errors.itemUrl)}>{(p) => <Input {...p} type="url" dir="ltr" placeholder="https://" {...register("itemUrl")} />}</Field>
          <Field className="sm:col-span-2" label={t("description")} error={msg(errors.description)}>{(p) => <Textarea {...p} maxLength={2000} placeholder={t("descriptionPlaceholder")} {...register("description")} />}</Field>
          <div className="sm:col-span-2">
            <p className="mb-1.5 text-sm font-medium">{t("photos")}</p>
            <FileUploader purpose={FilePurpose.ItemImage} value={files} onChange={setFiles} multiple max={5} />
          </div>
        </CardBody>
      </Card>

      <Card>
        <CardBody className="grid gap-4 p-6 sm:grid-cols-2">
          <h2 className="text-base font-semibold sm:col-span-2">{t("formRoute")}</h2>
          <Field label={t("fromCountry")} error={msg(errors.originCountry)} required>{(p) => <CountrySelect {...p} {...register("originCountry")} />}</Field>
          <Field label={t("fromCity")} error={msg(errors.originCity)} required>{(p) => <Input {...p} {...register("originCity")} />}</Field>
          <Field label={t("toCountry")} error={msg(errors.destinationCountry)} required>{(p) => <CountrySelect {...p} {...register("destinationCountry")} />}</Field>
          <Field label={t("toCity")} error={msg(errors.destinationCity)} required>{(p) => <Input {...p} {...register("destinationCity")} />}</Field>
          <Field label={t("neededBy")} hint={t("neededByHint")} error={msg(errors.neededBy)}>{(p) => <Input {...p} type="date" {...register("neededBy")} />}</Field>
        </CardBody>
      </Card>

      <Card>
        <CardBody className="grid gap-4 p-6 sm:grid-cols-3">
          <h2 className="text-base font-semibold sm:col-span-3">{t("formPrice")}</h2>
          <Field label={t("itemPrice")} hint={t("itemPriceHint")} error={msg(errors.itemPrice)} required>{(p) => <Input {...p} type="number" step="0.01" min={0} inputMode="decimal" {...register("itemPrice")} />}</Field>
          <Field label={t("reward")} hint={t("rewardHint")} error={msg(errors.offeredReward)} required>{(p) => <Input {...p} type="number" step="0.5" min={1} inputMode="decimal" {...register("offeredReward")} />}</Field>
          <Field label={t("currency")} required>{(p) => <Select {...p} {...register("currency")}>{CURRENCIES.map((x) => <option key={x}>{x}</option>)}</Select>}</Field>
          <div className="sm:col-span-3">
            <QuoteBreakdown itemPrice={toNumber(price as string | number)} reward={toNumber(reward as string | number)} currency={String(currency || "USD")} role="requester" />
          </div>
        </CardBody>
      </Card>

      <Alert tone="info">
        {t.rich("prohibitedNote", { link: (x) => <Link href="/prohibited-items" target="_blank" className="font-semibold underline">{x}</Link> })}
      </Alert>

      <div className="flex justify-end gap-2">
        <Button variant="secondary" onClick={() => router.back()}>{t("cancel")}</Button>
        <Button type="submit" size="lg" loading={formState.isSubmitting}>{request ? t("saveChanges") : t("publish")}</Button>
      </div>
    </form>
  );
}
