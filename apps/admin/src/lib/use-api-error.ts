"use client";

import { useCallback } from "react";
import { toast } from "@shipforme/ui";
import { ApiError } from "@shipforme/api-client";

/** Staff see the server's own message: it's specific (e.g. "Order is not in a state that can be refunded") and the console is English-only. */
export function useApiError() {
  return useCallback((error: unknown): string => {
    const message = error instanceof ApiError ? error.message || `Request failed (${error.status})` : "Something went wrong. Please try again.";
    toast.error(message);
    return message;
  }, []);
}
