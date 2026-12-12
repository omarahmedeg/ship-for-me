import { LegalPage, legalMetadata } from "@/components/legal-page";

export const generateMetadata = () => legalMetadata("prohibited");

export default function Page() {
  return <LegalPage page="prohibited" />;
}
