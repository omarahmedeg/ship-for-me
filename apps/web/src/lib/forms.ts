"use client";

import { useCallback } from "react";
import { useTranslations } from "next-intl";
import type { FieldValues, Path, UseFormSetError } from "react-hook-form";
import { toast } from "@shipforme/ui";
import { ApiError } from "@shipforme/api-client";

/**
 * Shows a failed API call to the user. Field-level validation errors are attached to the matching inputs;
 * everything else becomes a toast. Known error codes are shown in the user's language, otherwise the server's message is used.
 * Returns the message so callers can also render it inline.
 */
export function useApiError() {
  const t = useTranslations("errors");
  return useCallback(
    <T extends FieldValues>(error: unknown, setError?: UseFormSetError<T>, options: { toast?: boolean } = {}): string => {
      const show = options.toast ?? true;
      if (error instanceof ApiError) {
        if (error.errors && setError) {
          for (const [field, messages] of Object.entries(error.errors)) {
            const name = (field.charAt(0).toLowerCase() + field.slice(1)) as Path<T>;
            setError(name, { type: "server", message: messages[0] });
          }
          return error.message;
        }
        const message = t.has(error.code) ? t(error.code) : error.status >= 500 ? t("server_error") : error.message || t("generic");
        if (show) toast.error(message);
        return message;
      }
      const message = t("generic");
      if (show) toast.error(message);
      return message;
    },
    [t],
  );
}
