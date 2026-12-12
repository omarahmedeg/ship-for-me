"use client";

import { useRouter } from "next/navigation";
import { useState } from "react";
import { ShieldCheck } from "lucide-react";
import { Alert, Button, Card, CardBody, Field, Input } from "@shipforme/ui";

export function LoginForm({ next }: { next: string }) {
  const router = useRouter();
  const [email, setEmail] = useState("");
  const [password, setPassword] = useState("");
  const [code, setCode] = useState("");
  const [recovery, setRecovery] = useState(false);
  const [needsCode, setNeedsCode] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function submit(e: React.FormEvent) {
    e.preventDefault();
    setBusy(true);
    setError(null);
    try {
      const res = await fetch("/api/auth/login", {
        method: "POST",
        headers: { "content-type": "application/json" },
        body: JSON.stringify({ email, password, twoFactorCode: needsCode && !recovery ? code : undefined, recoveryCode: needsCode && recovery ? code : undefined }),
      });
      const data = await res.json().catch(() => ({}));
      if (!res.ok) {
        setError(res.status === 403 ? "This account doesn't have access to the console." : res.status === 429 ? "Too many attempts. Wait a few minutes and try again." : data.detail ?? data.title ?? "Sign-in failed.");
        return;
      }
      if (data.requiresTwoFactor) {
        setNeedsCode(true);
        return;
      }
      router.replace(next);
      router.refresh();
    } finally {
      setBusy(false);
    }
  }

  return (
    <Card className="w-full max-w-sm">
      <CardBody className="space-y-5 p-7">
        <div>
          <p className="font-display text-sm font-bold uppercase tracking-wider text-brand-600">Ship For Me</p>
          <h1 className="mt-1 text-2xl font-extrabold">Staff console</h1>
          <p className="mt-1 text-sm text-muted">{needsCode ? (recovery ? "Enter one of your recovery codes." : "Enter the 6-digit code from your authenticator app.") : "Sign in with your staff account."}</p>
        </div>
        {error && <Alert tone="danger">{error}</Alert>}
        <form onSubmit={submit} className="space-y-4">
          {!needsCode ? (
            <>
              <Field label="Email" required>{(p) => <Input {...p} type="email" autoComplete="username" value={email} onChange={(e) => setEmail(e.target.value)} />}</Field>
              <Field label="Password" required>{(p) => <Input {...p} type="password" autoComplete="current-password" value={password} onChange={(e) => setPassword(e.target.value)} />}</Field>
            </>
          ) : (
            <>
              <Field label={recovery ? "Recovery code" : "Authentication code"} required>
                {(p) => <Input {...p} autoFocus autoComplete="one-time-code" inputMode={recovery ? "text" : "numeric"} maxLength={recovery ? 20 : 6} className="tabular text-center text-lg tracking-widest" value={code} onChange={(e) => setCode(e.target.value)} />}
              </Field>
              <Button type="button" variant="link" onClick={() => setRecovery((v) => !v)}>{recovery ? "Use authenticator app" : "Use a recovery code"}</Button>
            </>
          )}
          <Button type="submit" size="lg" className="w-full" loading={busy}>{needsCode && <ShieldCheck className="size-4" aria-hidden />}{needsCode ? "Verify" : "Sign in"}</Button>
        </form>
      </CardBody>
    </Card>
  );
}
