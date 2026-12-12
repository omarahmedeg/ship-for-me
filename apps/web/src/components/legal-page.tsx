import { getTranslations } from "next-intl/server";
import { Alert } from "@shipforme/ui";

type Section = { heading: string; body: string[] };

/** Renders one legal/info page from the `legal` message namespace: `<page>.title`, `<page>.intro`, `<page>.sections[]`. */
export async function LegalPage({ page }: { page: "terms" | "privacy" | "safety" | "prohibited" }) {
  const t = await getTranslations("legal");
  const sections = t.raw(`${page}.sections`) as Section[];
  return (
    <article className="container-page max-w-3xl py-10">
      <h1 className="text-3xl font-bold">{t(`${page}.title`)}</h1>
      <p className="mt-2 text-sm text-muted">{t("updated", { date: t("updatedDate") })}</p>
      <p className="mt-6 text-lg text-ink-soft">{t(`${page}.intro`)}</p>
      <div className="mt-8 space-y-8">
        {sections.map((s, i) => (
          <section key={s.heading} aria-labelledby={`s${i}`}>
            <h2 id={`s${i}`} className="text-xl font-semibold">{s.heading}</h2>
            <div className="mt-2 space-y-3 text-ink-soft">
              {s.body.map((p) => <p key={p} className="leading-relaxed">{p}</p>)}
            </div>
          </section>
        ))}
      </div>
      {(page === "terms" || page === "privacy") && <Alert tone="info" className="mt-10">{t("draftNotice")}</Alert>}
    </article>
  );
}

export async function legalMetadata(page: "terms" | "privacy" | "safety" | "prohibited") {
  const t = await getTranslations("legal");
  return { title: t(`${page}.title`), description: t(`${page}.intro`) };
}
