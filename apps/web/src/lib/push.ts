import { apiGet, apiPost } from "@shipforme/api-client";

export type PushResult = "enabled" | "unsupported" | "denied" | "not_configured";

export function pushSupported(): boolean {
  return typeof window !== "undefined" && "serviceWorker" in navigator && "PushManager" in window && "Notification" in window;
}

function urlBase64ToUint8Array(base64: string): Uint8Array<ArrayBuffer> {
  const padded = (base64 + "=".repeat((4 - (base64.length % 4)) % 4)).replace(/-/g, "+").replace(/_/g, "/");
  const raw = atob(padded);
  const out = new Uint8Array(new ArrayBuffer(raw.length));
  for (let i = 0; i < raw.length; i++) out[i] = raw.charCodeAt(i);
  return out;
}

/** Asks for permission, subscribes this browser and registers it with the Notifications service. */
export async function enablePush(): Promise<PushResult> {
  if (!pushSupported()) return "unsupported";
  const { publicKey } = await apiGet<{ publicKey: string }>("notifications/push/config");
  if (!publicKey) return "not_configured";

  const permission = Notification.permission === "default" ? await Notification.requestPermission() : Notification.permission;
  if (permission !== "granted") return "denied";

  const registration = await navigator.serviceWorker.register("/sw.js", { scope: "/" });
  await navigator.serviceWorker.ready;
  const subscription =
    (await registration.pushManager.getSubscription()) ??
    (await registration.pushManager.subscribe({ userVisibleOnly: true, applicationServerKey: urlBase64ToUint8Array(publicKey) }));

  const json = subscription.toJSON();
  await apiPost("notifications/devices", { token: JSON.stringify({ endpoint: json.endpoint, keys: json.keys }), platform: "web" });
  return "enabled";
}

/** Stops delivery to this browser. The push service answers 410 afterwards, so the server forgets the device on its own. */
export async function disablePush(): Promise<void> {
  if (!pushSupported()) return;
  const registration = await navigator.serviceWorker.getRegistration("/");
  await (await registration?.pushManager.getSubscription())?.unsubscribe();
}
