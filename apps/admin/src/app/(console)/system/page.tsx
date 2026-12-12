import type { Metadata } from "next";
import { Alert, Card, CardBody, CardHeader, CardTitle, PageHeader, Table, TD, TH, THead, TR } from "@shipforme/ui";
import type { DeadLetterQueue, FeatureFlag, ServiceHealth } from "@shipforme/api-client";
import { ConfirmAction } from "@/components/confirm-action";
import { FlagRow } from "@/components/flag-row";
import { StatusBadge } from "@/components/status-badge";
import { sTry } from "@/lib/server-api";
import { currentRoles } from "@/lib/session-server";

export const metadata: Metadata = { title: "Health & flags" };

export default async function SystemPage() {
  const isAdmin = (await currentRoles()).includes("admin");
  const [health, flags, queues] = await Promise.all([
    sTry<ServiceHealth[]>("admin/health"),
    sTry<FeatureFlag[]>("admin/flags"),
    isAdmin ? sTry<DeadLetterQueue[]>("admin/dead-letters") : Promise.resolve(null),
  ]);
  const stuck = (queues ?? []).filter((q) => Number(q.messages) > 0);

  return (
    <>
      <PageHeader title="Health & flags" description="Service status, runtime switches and failed messages." />

      <Card className="mb-8">
        <CardHeader><CardTitle>Services</CardTitle></CardHeader>
        <CardBody>
          {health ? (
            <Table>
              <THead><TR><TH>Service</TH><TH>Status</TH><TH className="text-end">Latency</TH><TH>Error</TH></TR></THead>
              <tbody>
                {health.map((h) => (
                  <TR key={h.service}>
                    <TD className="font-semibold">{h.service}</TD>
                    <TD><StatusBadge status={h.status} /></TD>
                    <TD className="tabular text-end text-muted">{Number(h.latencyMs)} ms</TD>
                    <TD className="text-danger-600">{h.error}</TD>
                  </TR>
                ))}
              </tbody>
            </Table>
          ) : <p className="text-sm text-muted">Health data is unavailable.</p>}
        </CardBody>
      </Card>

      <Card className="mb-8">
        <CardHeader><CardTitle>Feature flags</CardTitle></CardHeader>
        <CardBody>
          {!isAdmin && <Alert tone="info" className="mb-3">Only admins can change flags.</Alert>}
          <ul className="divide-y divide-line">{(flags ?? []).map((f) => <FlagRow key={f.key} flag={f} canEdit={isAdmin} />)}</ul>
        </CardBody>
      </Card>

      {isAdmin && (
        <Card>
          <CardHeader><CardTitle>Dead-letter queues</CardTitle></CardHeader>
          <CardBody className="space-y-3">
            <p className="text-sm text-muted">Messages that failed all retries. Fix the cause first, then requeue; purging deletes them permanently.</p>
            {stuck.length > 0 && <Alert tone="warning" title={`${stuck.length} queue${stuck.length === 1 ? " has" : "s have"} failed messages`}>Check the service logs for the error before requeueing.</Alert>}
            <Table>
              <THead><TR><TH>Queue</TH><TH>Source</TH><TH className="text-end">Messages</TH><TH /></TR></THead>
              <tbody>
                {(queues ?? []).map((q) => (
                  <TR key={q.name}>
                    <TD className="font-mono text-xs">{q.name}</TD>
                    <TD>{q.source}</TD>
                    <TD className="tabular text-end font-semibold">{Number(q.messages)}</TD>
                    <TD>
                      {Number(q.messages) > 0 && (
                        <div className="flex justify-end gap-1.5">
                          <ConfirmAction label="Requeue" variant="secondary" title="Requeue these messages?" description="They'll be processed again by their consumer. Up to 100 are moved per click." path={`admin/dead-letters/${encodeURIComponent(q.name)}/requeue?count=100`} successMessage="Requeued" />
                          <ConfirmAction label="Purge" method="DELETE" title="Permanently delete these messages?" description="This cannot be undone. Only purge messages you've confirmed are safe to drop." path={`admin/dead-letters/${encodeURIComponent(q.name)}`} successMessage="Purged" />
                        </div>
                      )}
                    </TD>
                  </TR>
                ))}
                {(queues ?? []).length === 0 && <TR><TD colSpan={4} className="py-6 text-center text-muted">No dead-letter queues.</TD></TR>}
              </tbody>
            </Table>
          </CardBody>
        </Card>
      )}
    </>
  );
}
