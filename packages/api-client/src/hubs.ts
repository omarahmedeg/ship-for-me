import { HubConnectionBuilder, HttpTransportType, LogLevel, type HubConnection } from "@microsoft/signalr";

export type HubName = "chat" | "notifications";

/**
 * Connects to a SignalR hub through the gateway. The token comes from the BFF on every (re)connect, so a
 * 15-minute access token never leaves a long-lived socket stuck with an expired credential.
 */
export function createHubConnection(hub: HubName, gatewayPublicUrl: string): HubConnection {
  return new HubConnectionBuilder()
    .withUrl(`${gatewayPublicUrl.replace(/\/$/, "")}/hubs/${hub}`, {
      accessTokenFactory: async () => {
        const res = await fetch("/api/auth/ws-token", { cache: "no-store", credentials: "same-origin" });
        if (!res.ok) return "";
        return ((await res.json()) as { token: string }).token;
      },
      transport: HttpTransportType.WebSockets,
      skipNegotiation: true,
    })
    .withAutomaticReconnect([0, 1000, 3000, 7000, 15000, 30000])
    .configureLogging(process.env.NODE_ENV === "production" ? LogLevel.Warning : LogLevel.Information)
    .build();
}
