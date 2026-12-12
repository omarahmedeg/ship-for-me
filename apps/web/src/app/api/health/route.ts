export const dynamic = "force-dynamic";

/** Liveness/readiness for the container platform. Deliberately does not touch the gateway so a backend blip doesn't restart the web tier. */
export function GET() {
  return Response.json({ status: "ok" }, { headers: { "cache-control": "no-store" } });
}
