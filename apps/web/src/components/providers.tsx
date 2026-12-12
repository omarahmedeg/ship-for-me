"use client";

import { createContext, useContext, useState, type ReactNode } from "react";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { Toaster } from "@shipforme/ui";
import type { User } from "@shipforme/api-client";
import { ApiError } from "@shipforme/api-client";

const UserContext = createContext<User | null>(null);

/** The signed-in user, or null for visitors. Resolved on the server so the first paint is already personalised. */
export const useUser = () => useContext(UserContext);

export function Providers({ user, children }: { user: User | null; children: ReactNode }) {
  const [client] = useState(
    () =>
      new QueryClient({
        defaultOptions: {
          queries: {
            staleTime: 15_000,
            refetchOnWindowFocus: false,
            retry: (count, error) => !(error instanceof ApiError && error.status < 500) && count < 2,
          },
        },
      }),
  );
  return (
    <QueryClientProvider client={client}>
      <UserContext.Provider value={user}>{children}</UserContext.Provider>
      <Toaster position="top-center" richColors closeButton />
    </QueryClientProvider>
  );
}
