"use client";

import Link from "next/link";
import { useRouter, useSearchParams } from "next/navigation";
import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useLocale, useTranslations } from "next-intl";
import type { HubConnection } from "@microsoft/signalr";
import { ArrowLeft, FileText, Lock, MessageSquare, Paperclip, Send, ShieldAlert, X } from "lucide-react";
import { Alert, Avatar, Badge, Button, EmptyState, Skeleton, cn } from "@shipforme/ui";
import { apiGet, apiPost, createHubConnection, type ChatMessage, type Conversation, type UploadUrl } from "@shipforme/api-client";
import { ChatAttachment } from "./chat-attachment";
import { useUser } from "./providers";
import { formatDateTime, formatRelative } from "@/lib/format";

const GATEWAY = process.env.NEXT_PUBLIC_GATEWAY_URL || "http://localhost:5100";
const MAX_LENGTH = 2000;
const MAX_ATTACHMENTS = 5;
const ATTACHMENT_TYPES = ["image/jpeg", "image/png", "image/webp", "application/pdf"];

export function ChatApp() {
  const t = useTranslations("chat");
  const te = useTranslations("errors");
  const locale = useLocale();
  const user = useUser()!;
  const router = useRouter();
  const params = useSearchParams();
  const qc = useQueryClient();
  const hubRef = useRef<HubConnection | null>(null);
  const [connected, setConnected] = useState(false);
  const [typingIn, setTypingIn] = useState<string | null>(null);
  const typingTimer = useRef<ReturnType<typeof setTimeout> | null>(null);

  const convs = useQuery({ queryKey: ["chat", "conversations"], queryFn: () => apiGet<Conversation[]>("chat/conversations"), refetchInterval: 60_000 });

  const selectedId = useMemo(() => {
    const c = params.get("c");
    if (c) return c;
    const order = params.get("order");
    if (order) return convs.data?.find((x) => x.orderId === order)?.id ?? null;
    const offer = params.get("offer");
    if (offer) return convs.data?.find((x) => x.offerId === offer)?.id ?? null;
    return null;
  }, [params, convs.data]);
  const selected = convs.data?.find((c) => c.id === selectedId) ?? null;
  const selectedRef = useRef(selectedId);
  selectedRef.current = selectedId;

  // One socket for the whole page. Incoming messages go straight into the query cache.
  useEffect(() => {
    const hub = createHubConnection("chat", GATEWAY);
    hubRef.current = hub;
    hub.on("message", (m: ChatMessage) => {
      qc.setQueryData<ChatMessage[]>(["chat", "messages", m.conversationId], (old) => (old && !old.some((x) => x.id === m.id) ? [...old, m] : old));
      qc.invalidateQueries({ queryKey: ["chat", "conversations"] });
      qc.invalidateQueries({ queryKey: ["chat", "unread"] });
      if (m.conversationId === selectedRef.current && m.senderId !== user.id) hub.invoke("MarkRead", m.conversationId).catch(() => undefined);
    });
    hub.on("typing", (e: { conversationId: string }) => {
      setTypingIn(e.conversationId);
      if (typingTimer.current) clearTimeout(typingTimer.current);
      typingTimer.current = setTimeout(() => setTypingIn(null), 3000);
    });
    hub.on("read", () => qc.invalidateQueries({ queryKey: ["chat", "conversations"] }));
    hub.onreconnected(() => {
      setConnected(true);
      qc.invalidateQueries({ queryKey: ["chat"] });
    });
    hub.onreconnecting(() => setConnected(false));
    hub.onclose(() => setConnected(false));
    hub.start().then(() => setConnected(true)).catch(() => setConnected(false));
    const ping = setInterval(() => hub.state === "Connected" && hub.invoke("Ping").catch(() => undefined), 60_000);
    return () => {
      clearInterval(ping);
      if (typingTimer.current) clearTimeout(typingTimer.current);
      hub.stop().catch(() => undefined);
    };
  }, [qc, user.id]);

  const select = useCallback((id: string | null) => router.replace(id ? `/messages?c=${id}` : "/messages", { scroll: false }), [router]);

  return (
    <div className="container-page py-4 md:py-6">
      <div className="grid h-[calc(100dvh-9rem)] min-h-[28rem] overflow-hidden rounded-card border border-line bg-surface shadow-card md:grid-cols-[20rem_1fr]">
        <aside className={cn("flex min-h-0 flex-col border-line md:border-e", selectedId && "hidden md:flex")} aria-label={t("conversations")}>
          <h1 className="border-b border-line px-4 py-3 font-display text-lg font-bold">{t("title")}</h1>
          <div className="min-h-0 flex-1 overflow-y-auto">
            {convs.isLoading ? (
              <div className="space-y-3 p-4">{[0, 1, 2].map((i) => <Skeleton key={i} className="h-14 w-full" />)}</div>
            ) : !convs.data?.length ? (
              <p className="p-6 text-center text-sm text-muted">{t("noConversations")}</p>
            ) : (
              <ul>
                {convs.data.map((c) => (
                  <li key={c.id}>
                    <button
                      type="button"
                      onClick={() => select(c.id)}
                      aria-current={c.id === selectedId ? "true" : undefined}
                      className={cn("flex w-full items-center gap-3 border-b border-line px-4 py-3 text-start hover:bg-canvas", c.id === selectedId && "bg-brand-50")}
                    >
                      <span className="relative">
                        <Avatar name={c.peerName} size={40} />
                        {c.peerOnline && <span className="absolute -bottom-0.5 -end-0.5 size-3 rounded-full border-2 border-surface bg-success-600" aria-label={t("online")} />}
                      </span>
                      <span className="min-w-0 flex-1">
                        <span className="flex items-center justify-between gap-2">
                          <span className="truncate text-sm font-semibold">{c.peerName}</span>
                          <span className="shrink-0 text-[11px] text-muted">{formatRelative(c.lastMessageAt, locale)}</span>
                        </span>
                        <span className="flex items-center justify-between gap-2">
                          <span className="truncate text-xs text-muted">{c.lastMessagePreview ?? t("noMessagesYet")}</span>
                          {c.unread > 0 && <Badge tone="accent" className="shrink-0">{c.unread}</Badge>}
                        </span>
                      </span>
                    </button>
                  </li>
                ))}
              </ul>
            )}
          </div>
        </aside>

        <section className={cn("flex min-h-0 flex-col", !selectedId && "hidden md:flex")} aria-label={t("thread")}>
          {selected ? (
            <Thread conv={selected} hub={hubRef} connected={connected} typing={typingIn === selected.id} onBack={() => select(null)} te={te} />
          ) : (
            <div className="flex flex-1 items-center justify-center p-6">
              <EmptyState icon={<MessageSquare className="size-6" />} title={t("selectConversation")} description={t("selectHint")} />
            </div>
          )}
        </section>
      </div>
    </div>
  );
}

function Thread({
  conv, hub, connected, typing, onBack, te,
}: {
  conv: Conversation;
  hub: React.RefObject<HubConnection | null>;
  connected: boolean;
  typing: boolean;
  onBack: () => void;
  te: ReturnType<typeof useTranslations>;
}) {
  const t = useTranslations("chat");
  const locale = useLocale();
  const user = useUser()!;
  const qc = useQueryClient();
  const [body, setBody] = useState("");
  const [sending, setSending] = useState(false);
  const [uploading, setUploading] = useState(false);
  const [attachments, setAttachments] = useState<{ id: string; name: string }[]>([]);
  const fileInput = useRef<HTMLInputElement>(null);
  const [error, setError] = useState<string | null>(null);
  const [hasMore, setHasMore] = useState(true);
  const [loadingMore, setLoadingMore] = useState(false);
  const bottom = useRef<HTMLDivElement>(null);
  const lastTyping = useRef(0);
  const key = useMemo(() => ["chat", "messages", conv.id], [conv.id]);

  const messages = useQuery({
    queryKey: key,
    queryFn: async () => {
      const page = await apiGet<ChatMessage[]>(`chat/conversations/${conv.id}/messages`, { limit: 50 });
      setHasMore(page.length >= 50);
      return page;
    },
    staleTime: Infinity,
  });

  // Mark as read whenever the thread is opened or new unread messages arrive.
  useEffect(() => {
    if (conv.unread > 0) {
      const h = hub.current;
      (h?.state === "Connected" ? h.invoke("MarkRead", conv.id) : apiPost(`chat/conversations/${conv.id}/read`)).then(() => qc.invalidateQueries({ queryKey: ["chat"] })).catch(() => undefined);
    }
  }, [conv.id, conv.unread, hub, qc]);

  useEffect(() => {
    bottom.current?.scrollIntoView({ block: "end" });
  }, [messages.data?.length, conv.id]);

  async function loadEarlier() {
    const first = messages.data?.[0];
    if (!first) return;
    setLoadingMore(true);
    try {
      const older = await apiGet<ChatMessage[]>(`chat/conversations/${conv.id}/messages`, { limit: 50, before: first.sentAt });
      setHasMore(older.length >= 50);
      qc.setQueryData<ChatMessage[]>(key, (cur) => [...older, ...(cur ?? [])]);
    } finally {
      setLoadingMore(false);
    }
  }

  function describe(e: unknown): string {
    // Hub errors arrive as "code: message"; REST errors are ApiError with a code.
    const raw = e instanceof Error ? e.message : "";
    const code = (e as { code?: string })?.code ?? /(?:HubException:\s*)?([a-z_]+):/.exec(raw)?.[1] ?? "";
    return te.has(code) ? te(code) : raw.replace(/^.*HubException:\s*[a-z_]+:\s*/, "") || te("generic");
  }

  /** Uploads straight to storage, then lets the other person open the file (chat attachments are private to the two of you). */
  async function attach(list: FileList | null) {
    if (!list?.length) return;
    setUploading(true);
    setError(null);
    try {
      for (const file of Array.from(list).slice(0, Math.max(0, MAX_ATTACHMENTS - attachments.length))) {
        if (!ATTACHMENT_TYPES.includes(file.type)) { setError(t("attachTypeInvalid")); continue; }
        if (file.size > 10 * 1024 * 1024) { setError(t("attachTooLarge")); continue; }
        const target = await apiPost<UploadUrl>("files/upload-url", { purpose: "chat-attachment", fileName: file.name, contentType: file.type, sizeBytes: file.size });
        const put = await fetch(target.uploadUrl, { method: "PUT", headers: target.headers, body: file });
        if (!put.ok) throw new Error("upload_failed");
        await apiPost(`files/${target.fileId}/complete`);
        await apiPost(`files/${target.fileId}/share`, { userIds: [conv.peerId] });
        setAttachments((cur) => [...cur, { id: target.fileId, name: file.name }]);
      }
    } catch (err) {
      setError(describe(err));
    } finally {
      setUploading(false);
      if (fileInput.current) fileInput.current.value = "";
    }
  }

  async function send(e: React.FormEvent) {
    e.preventDefault();
    const text = body.trim();
    if ((!text && attachments.length === 0) || sending || uploading) return;
    setSending(true);
    setError(null);
    try {
      const h = hub.current;
      const fileIds = attachments.map((a) => a.id);
      const sent = h?.state === "Connected" ? await h.invoke<ChatMessage>("Send", conv.id, text, fileIds.length ? fileIds : null) : await apiPost<ChatMessage>(`chat/conversations/${conv.id}/messages`, { body: text, fileIds });
      qc.setQueryData<ChatMessage[]>(key, (cur) => (cur && !cur.some((m) => m.id === sent.id) ? [...cur, sent] : cur));
      qc.invalidateQueries({ queryKey: ["chat", "conversations"] });
      setBody("");
      setAttachments([]);
    } catch (err) {
      setError(describe(err));
    } finally {
      setSending(false);
    }
  }

  function onType(value: string) {
    setBody(value);
    const now = Date.now();
    if (now - lastTyping.current > 2500 && hub.current?.state === "Connected") {
      lastTyping.current = now;
      hub.current.invoke("Typing", conv.id).catch(() => undefined);
    }
  }

  return (
    <>
      <header className="flex items-center gap-3 border-b border-line px-4 py-3">
        <Button variant="ghost" size="icon" className="md:hidden" onClick={onBack} aria-label={t("back")}><ArrowLeft className="size-4 rtl:rotate-180" aria-hidden /></Button>
        <Avatar name={conv.peerName} size={36} />
        <div className="min-w-0 flex-1">
          <p className="truncate font-semibold">{conv.peerName}</p>
          <p className="text-xs text-muted">{typing ? t("typing") : conv.peerOnline ? t("online") : t("offline")}</p>
        </div>
        {conv.orderId && <Link href={`/orders/${conv.orderId}`} className="text-sm font-semibold text-brand-600 hover:underline">{t("viewOrder")}</Link>}
        {!conv.orderId && conv.offerId && <Link href={`/offers/${conv.offerId}`} className="text-sm font-semibold text-brand-600 hover:underline">{t("viewOffer")}</Link>}
      </header>

      {!conv.paymentSecured && (
        <div className="flex items-start gap-2 border-b border-amber-200 bg-warning-50 px-4 py-2 text-xs text-warning-600">
          <ShieldAlert className="mt-0.5 size-4 shrink-0" aria-hidden />
          <p>{t("safetyBanner")}</p>
        </div>
      )}

      <div className="min-h-0 flex-1 space-y-2 overflow-y-auto px-4 py-4" role="log" aria-live="polite" aria-label={t("thread")}>
        {messages.isLoading ? (
          <div className="space-y-3">{[0, 1, 2].map((i) => <Skeleton key={i} className={cn("h-10 w-2/3", i % 2 && "ms-auto")} />)}</div>
        ) : (
          <>
            {hasMore && (messages.data?.length ?? 0) > 0 && (
              <div className="text-center"><Button variant="ghost" size="sm" loading={loadingMore} onClick={loadEarlier}>{t("loadEarlier")}</Button></div>
            )}
            {(messages.data ?? []).map((m, i, all) => {
              const mine = m.senderId === user.id;
              const newDay = i === 0 || new Date(all[i - 1]!.sentAt).toDateString() !== new Date(m.sentAt).toDateString();
              return (
                <div key={m.id}>
                  {newDay && <p className="my-3 text-center text-xs text-muted">{new Intl.DateTimeFormat(locale, { dateStyle: "medium" }).format(new Date(m.sentAt))}</p>}
                  <div className={cn("flex", mine ? "justify-end" : "justify-start")}>
                    <div className={cn("max-w-[80%] whitespace-pre-wrap break-words rounded-2xl px-3.5 py-2 text-sm", mine ? "rounded-ee-md bg-brand-600 text-white" : "rounded-es-md bg-canvas text-ink")}>
                      {(m.fileIds ?? []).map((id) => <ChatAttachment key={id} fileId={id} mine={mine} />)}
                      {m.body}
                      <time className={cn("mt-1 block text-[10px]", mine ? "text-white/70" : "text-muted")} dateTime={m.sentAt} title={formatDateTime(m.sentAt, locale)}>
                        {new Intl.DateTimeFormat(locale, { timeStyle: "short" }).format(new Date(m.sentAt))}
                      </time>
                    </div>
                  </div>
                </div>
              );
            })}
            {messages.data?.length === 0 && <p className="py-10 text-center text-sm text-muted">{t("startConversation")}</p>}
          </>
        )}
        <div ref={bottom} />
      </div>

      {conv.readOnly ? (
        <div className="flex items-center gap-2 border-t border-line bg-canvas px-4 py-3 text-sm text-muted"><Lock className="size-4" aria-hidden />{t("readOnly")}</div>
      ) : (
        <form onSubmit={send} className="border-t border-line p-3">
          {error && <Alert tone="danger" className="mb-2">{error}</Alert>}
          {!connected && <p className="mb-2 text-xs text-muted">{t("reconnecting")}</p>}
          {attachments.length > 0 && (
            <ul className="mb-2 flex flex-wrap gap-2">
              {attachments.map((a) => (
                <li key={a.id} className="inline-flex max-w-48 items-center gap-1 rounded-full bg-canvas px-2.5 py-1 text-xs">
                  <FileText className="size-3.5 shrink-0" aria-hidden />
                  <span className="truncate">{a.name}</span>
                  <button type="button" onClick={() => setAttachments((cur) => cur.filter((x) => x.id !== a.id))} aria-label={t("removeAttachment")} className="rounded-full p-0.5 hover:bg-line"><X className="size-3" aria-hidden /></button>
                </li>
              ))}
            </ul>
          )}
          <div className="flex items-end gap-2">
            <input ref={fileInput} type="file" hidden multiple accept={ATTACHMENT_TYPES.join(",")} onChange={(e) => attach(e.target.files)} />
            <Button type="button" variant="ghost" size="icon" loading={uploading} disabled={attachments.length >= MAX_ATTACHMENTS} onClick={() => fileInput.current?.click()} aria-label={t("attach")}>
              <Paperclip className="size-4" aria-hidden />
            </Button>
            <textarea
              value={body}
              onChange={(e) => onType(e.target.value)}
              onKeyDown={(e) => {
                if (e.key === "Enter" && !e.shiftKey) {
                  e.preventDefault();
                  e.currentTarget.form?.requestSubmit();
                }
              }}
              rows={1}
              maxLength={MAX_LENGTH}
              placeholder={t("placeholder")}
              aria-label={t("placeholder")}
              className="max-h-32 min-h-10 flex-1 resize-none rounded-xl border border-line bg-surface px-3 py-2 text-sm focus-visible:border-brand-500 focus-visible:outline-2 focus-visible:outline-brand-500/30"
            />
            <Button type="submit" size="icon" loading={sending} disabled={(!body.trim() && attachments.length === 0) || uploading} aria-label={t("send")}><Send className="size-4 rtl:-scale-x-100" aria-hidden /></Button>
          </div>
        </form>
      )}
    </>
  );
}
