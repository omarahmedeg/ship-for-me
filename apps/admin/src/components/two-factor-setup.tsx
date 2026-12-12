"use client";

import { useState } from "react";
import { Copy, ShieldCheck } from "lucide-react";
import { QRCodeSVG } from "qrcode.react";
import { Alert, Badge, Button, Card, CardBody, CardHeader, CardTitle, Field, Input, toast } from "@shipforme/ui";
import { apiPost, type RecoveryCodes, type TwoFactorSetup as Setup } from "@shipforme/api-client";
import { useApiError } from "@/lib/use-api-error";

export function TwoFactorSetup({ enabled }: { enabled: boolean }) {
  const apiError = useApiError();
  const [setup, setSetup] = useState<Setup | null>(null);
  const [code, setCode] = useState("");
  const [recovery, setRecovery] = useState<string[] | null>(null);
  const [busy, setBusy] = useState(false);

  async function begin() {
    setBusy(true);
    try {
      setSetup(await apiPost<Setup>("account/2fa/setup"));
    } catch (e) {
      apiError(e);
    } finally {
      setBusy(false);
    }
  }

  async function enable() {
    setBusy(true);
    try {
      const res = await apiPost<RecoveryCodes>("account/2fa/enable", { code: code.trim() });
      setRecovery(res.recoveryCodes);
      setSetup(null);
      setCode("");
    } catch (e) {
      apiError(e);
    } finally {
      setBusy(false);
    }
  }

  /** The access token carries the two-factor claim, so get a fresh one before heading back to the console. */
  async function finish() {
    setBusy(true);
    const res = await fetch("/api/auth/reauth", { method: "POST" });
    if (res.ok) window.location.assign("/");
    else {
      setBusy(false);
      toast.error("Please sign in again to finish.");
      window.location.assign("/login");
    }
  }

  return (
    <Card>
      <CardHeader>
        <CardTitle className="flex items-center gap-2">
          <ShieldCheck className="size-4" aria-hidden />Two-factor authentication{enabled && <Badge tone="success">Enabled</Badge>}
        </CardTitle>
      </CardHeader>
      <CardBody className="space-y-4">
        {recovery && (
          <Alert tone="warning" title="Save your recovery codes">
            <p>Each code works once if you lose your authenticator. They will not be shown again.</p>
            <ul className="mt-3 grid grid-cols-2 gap-2 font-mono text-sm" dir="ltr">
              {recovery.map((c) => <li key={c} className="rounded bg-surface px-2 py-1">{c}</li>)}
            </ul>
            <div className="mt-3 flex gap-2">
              <Button variant="secondary" size="sm" onClick={() => { navigator.clipboard.writeText(recovery.join("\n")); toast.success("Copied"); }}>
                <Copy className="size-4" aria-hidden />Copy
              </Button>
              <Button size="sm" loading={busy} onClick={finish}>I saved them, continue</Button>
            </div>
          </Alert>
        )}

        {!enabled && !setup && !recovery && <Button loading={busy} onClick={begin}>Set up two-factor authentication</Button>}

        {enabled && !recovery && <Button loading={busy} onClick={finish}>Continue to the console</Button>}

        {setup && (
          <div className="space-y-4">
            <ol className="list-decimal space-y-1 ps-5 text-sm text-ink-soft">
              <li>Scan the code with an authenticator app (Google Authenticator, 1Password, Authy).</li>
              <li>Enter the 6-digit code it shows.</li>
            </ol>
            <div className="flex flex-wrap items-center gap-5">
              <div className="rounded-xl bg-white p-3"><QRCodeSVG value={setup.otpAuthUri} size={148} /></div>
              <div className="text-sm">
                <p className="text-muted">Or enter this key manually</p>
                <p className="mt-1 break-all font-mono font-semibold" dir="ltr">{setup.sharedKey}</p>
              </div>
            </div>
            <Field label="6-digit code" required>
              {(p) => <Input {...p} dir="ltr" inputMode="numeric" maxLength={6} className="max-w-48 text-center tracking-widest" value={code} onChange={(e) => setCode(e.target.value.replace(/\D/g, ""))} />}
            </Field>
            <div className="flex gap-2">
              <Button loading={busy} disabled={code.length !== 6} onClick={enable}>Verify and enable</Button>
              <Button variant="secondary" onClick={() => setSetup(null)}>Cancel</Button>
            </div>
          </div>
        )}
      </CardBody>
    </Card>
  );
}
