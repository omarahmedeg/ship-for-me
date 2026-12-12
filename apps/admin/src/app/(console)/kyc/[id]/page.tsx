import type { Metadata } from "next";
import Link from "next/link";
import { notFound } from "next/navigation";
import { Alert, Card, CardBody, CardHeader, CardTitle, PageHeader } from "@shipforme/ui";
import type { KycSubmission } from "@shipforme/api-client";
import { ConfirmAction } from "@/components/confirm-action";
import { SecureFile } from "@/components/secure-file";
import { StatusBadge } from "@/components/status-badge";
import { formatDateTime } from "@/lib/format";
import { sGetOrNull } from "@/lib/server-api";

export const metadata: Metadata = { title: "Verification review" };

export default async function KycReview({ params }: { params: Promise<{ id: string }> }) {
  const { id } = await params;
  const k = await sGetOrNull<KycSubmission>(`admin/kyc/${id}`);
  if (!k) notFound();
  const pending = k.status === "Pending";

  return (
    <>
      <PageHeader
        title={k.fullName}
        description={k.email}
        actions={pending ? (
          <>
            <ConfirmAction label="Reject" title="Reject this submission?" description="The member is told why and can submit again." path={`admin/kyc/${id}/reject`} reasonField="reason" successMessage="Submission rejected" redirectTo="/kyc" />
            <ConfirmAction label="Approve" variant="primary" title="Approve this identity?" description="Confirm the document is genuine, readable, not expired, and matches the selfie and the account name." path={`admin/kyc/${id}/approve`} successMessage="Approved" redirectTo="/kyc" />
          </>
        ) : undefined}
      />

      {!pending && (
        <Alert tone={k.status === "Approved" ? "success" : "danger"} className="mb-6" title={`${k.status} ${formatDateTime(k.reviewedAt)}`}>
          {k.rejectionReason ?? undefined}
        </Alert>
      )}

      <div className="grid gap-6 lg:grid-cols-[18rem_1fr]">
        <Card className="self-start">
          <CardHeader><CardTitle>Details</CardTitle></CardHeader>
          <CardBody>
            <dl className="space-y-3 text-sm">
              <div><dt className="text-muted">Status</dt><dd><StatusBadge status={k.status} /></dd></div>
              <div><dt className="text-muted">Document</dt><dd>{k.documentType}</dd></div>
              <div><dt className="text-muted">Country of issue</dt><dd>{k.countryOfIssue}</dd></div>
              <div><dt className="text-muted">Number (last 4)</dt><dd className="font-mono">…{k.documentNumberLast4}</dd></div>
              <div><dt className="text-muted">Submitted</dt><dd>{formatDateTime(k.submittedAt)}</dd></div>
              <div><dt className="text-muted">Member</dt><dd><Link href={`/users/${k.userId}`} className="text-brand-600 hover:underline">View account</Link></dd></div>
            </dl>
          </CardBody>
        </Card>

        <div className="grid gap-4 sm:grid-cols-2">
          <SecureFile fileId={k.frontFileId} label="Document, front" />
          {k.backFileId ? <SecureFile fileId={k.backFileId} label="Document, back" /> : null}
          <SecureFile fileId={k.selfieFileId} label="Selfie" />
        </div>
      </div>
    </>
  );
}
